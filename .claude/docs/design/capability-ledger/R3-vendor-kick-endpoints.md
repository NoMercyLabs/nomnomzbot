# R3b: Kick endpoints against code

Fetched 2026-11-28 from https://docs.kick.com (index `llms.txt`, one page per resource). Code: `IKickApiClient` (`Application/Contracts/Kick/IKickApiClient.cs`), 10 methods:
SendMessage, DeleteMessage, TimeoutUser, BanUser, UnbanUser, ListEventSubscriptions, Subscribe, Unsubscribe, GetChannel, UpdateChannel.

## Vendor endpoints read (28)
| Group | Endpoint | Scope | Code |
|---|---|---|---|
| Users | GET `/public/v1/users` | `user:read` or app token | gap |
| Users | POST `/public/v1/token/introspect` (deprecated) | any token | gap (deprecated: check whether we need it) |
| Channels | GET `/public/v1/channels` | `channel:read` | covered (`GetChannel`) |
| Channels | PATCH `/public/v1/channels` | `channel:write` | covered (`UpdateChannel`) |
| Categories | GET `/public/v2/categories`, v1 list and by id (deprecated) | none | gap (3) |
| Livestreams | GET `/public/v2/livestreams`, v1 (deprecated), GET `/public/v1/users/livestreams`, GET `/public/v1/livestreams/stats` | none | gap (4) |
| Channel rewards | GET, POST `/channels/rewards`, PATCH and DELETE `/channels/rewards/{id}`, GET `/channels/rewards/redemptions`, POST `.../redemptions/accept`, POST `.../redemptions/reject` | `channel:rewards:read`, `:write` | gap (7) |
| Chat | POST `/public/v1/chat`, DELETE `/public/v1/chat/{message_id}` | `chat:write`, `moderation:chat_message:manage` | covered |
| Moderation | POST and DELETE `/public/v1/moderation/bans` | `moderation:ban` | covered (ban, timeout, unban) |
| KICKs | GET `/public/v1/kicks/leaderboard` | `kicks:read` | gap (1) |
| Ads | POST `/ads/ad-break`, GET `/ads/ad-break-status`, POST `/ads/enroll` | `ads:write`, `ads:read` | gap (3) |
| Drops | GET and PATCH `/public/v1/drops/claims` | app token of an organization-tied OAuth app | gap (2), restricted access |
| Organizations | no API endpoints (email registration, UI member management) | | not possible: vendor offers no such API |

Events (webhooks): all 10 covered (earlier pass, `R3-vendor-kick.md`). `ListEventSubscriptions`, `Subscribe`, `Unsubscribe` cover the subscribe endpoints.

## Result
- Covered: 6 of the 28 endpoints (channels 2, chat 2, bans 2). They are reached by 7 client methods: send, delete, timeout, ban, unban, get channel, update channel. The 3 event-subscription methods use the events API, which is not in the 28.
- Confirmed gaps: 20 endpoints (users 2, categories 3, livestreams 4, rewards 7, KICKs 1, ads 3) plus drops 2 (restricted).
- The 7 reward endpoints are the biggest: Kick channel rewards have an owner service shape in `IRewardService` for Twitch. R2 must decide that `reward.*` rows carry a Kick platform cell, not a second domain.
- Deprecated endpoints (v1 livestreams, v1 categories, token introspect) stay out of scope unless the vendor v2 does not replace them. Reason code for the row: "vendor deprecated".
- Platform note for R6: Kick has `channel:rewards:*`, `moderation:ban`, `chat:write` scopes. The scopes the user grants must be an input to the capability's `needs` field.
