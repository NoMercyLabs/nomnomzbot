# R3b: X and Discord index pages

Fetched 2026-11-28.

## X (https://docs.x.com/llms.txt)
- Sections: X API v2 (370+ pages: Posts, Users, DMs, Lists, Spaces, Streams, Compliance, Webhooks, Media), Enterprise (Account Activity, X Activity, Chat, Communities, DMs, News, Trends, Webhooks), Ads API, SDKs.
- No live video, broadcast or live-stream chat API is named. Spaces, Streams and Chat exist but the index does not say they are live-stream surfaces.
- Result: plan row "X Live" stays `unconfirmed`. Read the Spaces and Streams pages before marking `not possible`. Reason code if confirmed: "vendor offers no such API".

## Discord (https://docs.discord.com/llms.txt)
- 23 REST resource pages: application identity profile, role connection metadata, application, audit log, auto moderation, channel, emoji, entitlement, guild, guild scheduled event, guild template, invite, lobby, message, poll, SKU, soundboard, stage instance, sticker, subscription, user, voice, webhook. Plus Gateway events and Webhook events.
- Code probe (`auto-moderation`, `AutoModeration`, `scheduled-events`, `ScheduledEvent`, `stage-instances`, `soundboard`, `/polls` in `server/src`): every hit is Twitch or in-house (ModerationController, SoundClips, Twitch polls). No Discord-specific hit.
- Candidate Discord gaps (not yet confirmed against the 31 `discord` routes): auto moderation, scheduled events, stage instances, soundboard, polls, stickers, emoji, invites, templates, audit log, entitlements and SKUs.
- Next: compare these with the 31 Discord REST routes and 4 Discord events in R4. Mark each resource `covered`, `gap` or `not wanted` (a reason is needed for the last).
