# R3 first pass: Kick

Fetched 2026-11-28. Index: https://docs.kick.com/llms.txt (each page is `.md`).
Base URL `https://api.kick.com`. Pages read: channels, moderation, channel-rewards, event-types. Pages not read in detail yet: categories, users, chat, livestreams, public-key, kicks, ads, organizations, drops.

## Webhook events
Vendor lists 10: `chat.message.sent`, `channel.followed`, `channel.subscription.renewal`, `channel.subscription.gifts`, `channel.subscription.new`,
`channel.reward.redemption.updated`, `livestream.status.updated`, `livestream.metadata.updated`, `moderation.banned`, `kicks.gifted`.
Code: all 10 names found in `server/src` (3 to 5 files each). 10 of 10 covered by name. R1 must confirm each has a translator.

## REST
Code surface: `IKickApiClient` has 10 methods: send message, delete message, timeout, ban, unban, list/add/remove event subscription, get channel, update channel.
Vendor endpoints read:
- Channels: `GET`/`PATCH /public/v1/channels` (covered by get/update channel).
- Moderation: `POST`/`DELETE /public/v1/moderation/bans` (covered by ban, timeout, unban).
- Channel rewards, 7 endpoints, 0 in the client: `GET`/`POST /public/v1/channels/rewards`, `PATCH`/`DELETE .../rewards/{id}`,
  `GET .../rewards/redemptions`, `POST .../redemptions/accept`, `POST .../redemptions/reject`.
  Search terms: `channels/rewards`, `redemptions/accept`, `redemptions/reject` in `server/src` (0 hits). Positive control: `moderation/bans` (4 files).
- Probable gaps, route strings absent and the client has no matching method: livestreams, categories, users, KICKs leaderboard, ads, organizations, drops public API.
  Read each page in R3b to list the methods.
- Graceful degradation applies: Kick has no Twitch-style equivalent for some of these, so mark `not possible` only with a vendor-page reason.
