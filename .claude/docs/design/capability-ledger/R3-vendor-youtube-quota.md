# R3b: YouTube Data API quota cost per method

Checked 2026-11-28. Source: https://developers.google.com/youtube/v3/determine_quota_cost, first through WebFetch (a model summary), then checked against the raw page text (curl, tags stripped). The two agree on every row.

## Costs by group (as the fetch reported them)
| cost | methods |
|---|---|
| 1 | every `list` read (activities, channels, channelSections, comments, commentThreads, playlists, playlistItems, subscriptions, videos, members, membershipsLevels, i18n*, videoCategories, videoAbuseReportReasons, superChatEvents, guideCategories, liveBroadcasts, liveStreams); `videos.getRating`; all `liveBroadcasts.*` and `liveStreams.*` writes |
| 5 | `liveChatMessages.list`, `liveChatMessages.streamList` |
| 20 | `liveChatMessages.insert`, `delete`, `transition` |
| 50 | most writes: playlists, playlistItems, subscriptions, comments, commentThreads, channelSections, channels.update, channelBanners.insert, thumbnails.set, videos.update, rate, delete, reportAbuse, watermarks, captions.list and delete; `liveChatModerators.list` |
| 200 | `liveChatBans.insert`, `delete`; `liveChatModerators.insert`, `delete` |
| 400, 450 | `captions.insert`, `captions.update` |

Default daily quota reported: 10,000 units, reset at midnight Pacific time.

## Settled against the raw page (curl of the same URL, this turn)
- The raw page says: a project has a default allocation of 100 `search.list` calls, 100 `videos.insert` calls, and 10,000 units a day combined for all other endpoints. So `search.list` and `videos.insert` are separate daily call buckets of 100, not unit costs. The summary was right.
- The line "search.list = 100 units" in `R3-vendor-youtube-data-api.md` is the old model and is wrong. Fix that file when next touched.
- I read the whole table out of the raw page text (page "Last updated 2026-11-12 UTC") and compared it row by row with the groups above. All rows match: reads 1, `liveChatMessages.list` and `streamList` 5, live chat writes 20, `liveChatModerators.list` 50, bans and moderator writes 200, captions 50/400/450/50, other writes 50. Raw wording for the two buckets: `search.list` "100 quota per day. Each call costs 1 quota", `videos.insert` the same.
- Not matched: the table groups in the first section list "most writes: ..." by group, so a single method I did not name could hide a different cost. The raw rows show none.
- Consequence: 100 searches a day for the whole project. A music search feature on YouTube (`YouTubeMusicProvider.cs:45` calls `search.list`) hits that cap quickly with many channels.

## Why it matters for the plan
- Our implemented set (R3b diff) includes `liveChatMessages.list` polling. At 5 units a call, a 10,000 unit day allows about 2,000 polls. `YouTubeLiveChatPollWorker.cs:39` polls at the vendor's `pollingIntervalMillis` with a 5-second floor. At the floor that is 720 polls an hour, so one channel streaming 3 hours would use about 10,800 units on polling alone. The vendor interval is often longer than 5 s, so this is the worst case, not a measurement. Not checked: the real interval values, and whether the quota is per project (it is, in Google's model) or per channel. This is the first thing R6 must size (project rule: rate limits sized to the provider).
- The 200-unit moderation writes (ban, moderator add) are the costly ones. A mass action on YouTube would drain the day quickly.
- Quota is per project. Every NomNomzBot channel shares it unless Google grants an extension. A multi-tenant deployment needs a per-channel budget in the capability catalogue (field: `quotaCost`), not only a rate limit.

## Not done
Real polling interval values. Per-method scopes.
