# Operations reference

> Merged on 2026-12-13 from 4 files. Environment variables, common tasks, local URLs and the setup wizard in one place. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `d9585a876`.

Sources:

- `reference/environment-variables.md` (2026-10-30)
- `reference/common-tasks.md` (2026-10-21)
- `reference/local-dev-urls.md` (2026-10-21)
- `reference/setup-wizard.md` (2026-09-29)

<!-- merged-from: reference/environment-variables.md | last change 2026-10-30 -->

# Environment Variables

### Backend — `nomnomzbot/.env`

| Variable | Required | Default | Description |
|----------|----------|---------|-------------|
| `POSTGRES_USER` | no | `nomnomzbot` | PostgreSQL username |
| `POSTGRES_PASSWORD` | prod: yes | `nomnomzbot_dev` | PostgreSQL password |
| `JWT_SECRET` | prod: yes | `dev-secret-key-at-least-32-characters-long!!` | JWT signing key (≥32 chars). Generate: `openssl rand -base64 32` |
| `JWT_ISSUER` | no | `nomnomzbot` | JWT issuer claim |
| `JWT_AUDIENCE` | no | `nomnomzbot` | JWT audience claim |
| `ENCRYPTION_KEY` | prod: yes | `ZGV2...` (base64) | AES key for OAuth token storage. Generate: `openssl rand -base64 32`. **Changing this invalidates all stored tokens.** |
| `TWITCH_CLIENT_ID` | recommended | — | From Twitch Developer Console (may be blank: wizard collects it; shared public client works for device-code login; BYOC encouraged) |
| `TWITCH_CLIENT_SECRET` | recommended | — | From Twitch Developer Console |
| `TWITCH_BOT_USERNAME` | no | `NomNomzBot` | Twitch username of the account the bot posts chat as |
| `TWITCH_BOT_USER_ID` | no | — | Numeric Twitch user id of the bot. Pins the one account auto-granted moderator on onboarded channels; wins over `TWITCH_BOT_USERNAME` and survives a Twitch rename |
| `POSTGRES_DB` | no | `nomnomzbot` | PostgreSQL database name |
| `REDIS_PASSWORD` | no | — | Optional Redis password; when set the API appends it to the connection string automatically |
| `API_BASE_URL` | no | `http://localhost:5080` | Public URL the API is reachable at; OAuth redirect URIs derive from it (`App__BaseUrl`) |
| `INITIAL_ADMIN_TWITCH_ID` | no | — | Numeric Twitch user id promoted to platform admin on next login; blank once an admin exists |
| `TRUSTED_PROXY_NETWORKS` | no | `172.16.0.0/12` | CIDR of the proxy allowed to set `X-Forwarded-For` (`ForwardedHeaders__KnownNetworks__0` in docker-compose; the docker private-bridge range Caddy reaches the API over); loopback trusted by default |
| `DEPLOYMENT_MODE` | no | `self_host_full` (compose) | `self_host_lite` (SQLite, in-memory cache; the desktop/dev default), `self_host_full` (single-tenant Postgres+Redis) or `saas` (multi-tenant — **RESTRICTED**: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs). Compose maps it to `Deployment__Mode`; the app also reads `App__DeploymentMode`. Unset, the app auto-detects whether Postgres and Redis are reachable |
| `API_IMAGE` | no | `nomnomzbot-api:local` | Container image; set `ghcr.io/nomercylabs/nomnomzbot:latest` to pull the CI image instead of building |
| `SPOTIFY_CLIENT_ID` | no | — | Enables Spotify music integration |
| `SPOTIFY_CLIENT_SECRET` | no | — | Enables Spotify music integration |
| `DISCORD_CLIENT_ID` | no | — | Enables Discord integration |
| `DISCORD_CLIENT_SECRET` | no | — | Enables Discord integration |
| `DISCORD_PUBLIC_KEY` | no | — | Ed25519 public key for the Discord interactions webhook (opt-in buttons); without it the endpoint answers 503 |
| `DISCORD_BOT_TOKEN` | required once Discord is connected | — | The bot's own static token (Developer Portal → Bot tab), sent as `Authorization: Bot <token>` for every guild REST call (notification channels, live role). NOT produced by the guild-connect OAuth flow — that exchange returns a per-user, 7-day-expiring `access_token` that Discord's guild endpoints reject as a Bot token no matter how often it's reauthorized (S-PL4) |
| `YOUTUBE_CLIENT_ID` | no | — | Enables YouTube music provider + YouTube sign-in (device-code) |
| `YOUTUBE_CLIENT_SECRET` | no | — | Enables YouTube music provider + YouTube sign-in |
| `YOUTUBE_API_KEY` | no | — | Enables YouTube search for song requests (app-level, separate from OAuth) |
| `KICK_CLIENT_ID` | no | — | Kick platform connection + sign-in (OAuth 2.1 auth-code + PKCE; callback `/api/v1/auth/kick/callback`) |
| `KICK_CLIENT_SECRET` | no | — | Kick platform connection + sign-in |
| `TWITTER_CLIENT_ID` | no | — | X platform connection + sign-in (OAuth 2.0 auth-code + PKCE; callback `/api/v1/auth/twitter/callback`) |
| `TWITTER_CLIENT_SECRET` | no | — | X platform connection + sign-in |
| `PATREON_CLIENT_ID` | no | — | Supporter events — Patreon membership ingest (callback `/api/v1/integrations/patreon/callback`) |
| `PATREON_CLIENT_SECRET` | no | — | Supporter events — Patreon |
| `SHOPIFY_CLIENT_ID` | no | — | Supporter events — Shopify merch order ingest (callback `/api/v1/integrations/shopify/callback`) |
| `SHOPIFY_CLIENT_SECRET` | no | — | Supporter events — Shopify |
| `TREATSTREAM_CLIENT_ID` | no | — | Supporter events — TreatStream realtime treat ingest (callback `/api/v1/integrations/treatstream/callback`) |
| `TREATSTREAM_CLIENT_SECRET` | no | — | Supporter events — TreatStream |
| `AZURE_TTS_API_KEY` | no | — | Azure Cognitive Services key for TTS |
| `AZURE_TTS_REGION` | no | `westeurope` | Azure region for TTS service |
| `ELEVENLABS_API_KEY` | no | — | ElevenLabs key for TTS |
| `EDGE_TTS_CHROMIUM_VERSION` | no | shipped value (`EdgeTtsOptions.DefaultChromiumVersion`) | `Tts:Edge:ChromiumVersion`. The Chromium version the free Edge voice reports; Microsoft refuses old ones with a 403. Four dotted numbers; a malformed value is logged and ignored. Change it and restart the container |
| `EDGE_TTS_TRUSTED_CLIENT_TOKEN` | no | shipped value (`EdgeTtsOptions.DefaultTrustedClientToken`) | `Tts:Edge:TrustedClientToken`. The Edge read-aloud client token, 32 hex characters; rarely changes |
| `BILLING_DEFAULT_TIER_KEY` | no | `base` | `Billing:DefaultTierKey`. The plan of a channel with no subscription and no live gift. `hosted_free` puts those channels on the Free plan (no code scripts, 200 characters per TTS line, 25 000 TTS characters per month, 25 MB sound clips, 25 MB assets). A key that names no live tier falls back to `base` and logs a warning once |
| `BILLING_SIGNUP_TRIAL_DAYS` | no | `0` | `Billing:SignUpTrialDays`. The days of Base a new sign-up gets as a gift, then the channel falls to the default plan. `0` gives no trial. A sign-up that redeems an invite gets the invite's gift and no trial |
| `API_HTTP_PORT` | no | `5080` | Host port of the Caddy ingress (`api-blue`/`api-green` publish no port) |
| `API_EXPOSE_DOCS` | no | `false` | Serves `/scalar` outside Development (`Api__ExposeDocs`); off by default in docker |
| `NOMNOMZ_DATA_DIR` | no | per-user data dir (`/app/data` in docker) | Overrides the directory for SQLite, uploaded assets, sound clips and key files |
| `POSTGRES_PORT` | no | `5432` | Host port for Postgres |
| `REDIS_PORT` | no | `6379` | Host port for Redis |
| `ADMINER_PORT` | no | `8082` | Host port for Adminer |

`API_HTTPS_PORT` (default `5081`) is used only by `server/docker-compose.yml`. The root `docker-compose.yml` drops it (see the comment near its line 36): TLS belongs to the operator's own reverse proxy.

### Config-only switches

Not mapped in `.env` or the compose file. Set them as environment variables or in `appsettings`.

| Key | Env var | Default | Description |
|-----|---------|---------|-------------|
| `EventSub:Conduits:Enabled` | `EventSub__Conduits__Enabled` (compose: `EVENTSUB_CONDUITS_ENABLED`) | `false` | Opt-in EventSub conduit mode. Off by default: the 2026-09-29 conduit deploy made the bot deaf |

For local `dotnet run` dev (not Docker): put Twitch credentials in `appsettings.Development.json` instead. All other settings fall back to `appsettings.json` defaults.

### Frontend

The Vue dashboard is **profile-agnostic** — it needs no configuration of its own. It talks to the
origin that served it (no picker). In development only, `NNZ_API` points the Vite proxy at another bot
(default `http://localhost:5080`). `VITE_SIGN_IN_OPEN=true` at build time keeps sign-in open (the Docker
image and the single-file publish set it).

### `appsettings.json` structure (config hierarchy — abridged; see `appsettings.json` for the full list)

```json
{
  "ConnectionStrings": { "DefaultConnection": "...", "Redis": "..." },
  "Deployment": { "Mode": "self_host_full" },
  "Jwt": { "Secret": "", "Issuer": "nomnomzbot", "Audience": "nomnomzbot", "ExpiryMinutes": 60 },
  "Encryption": { "Key": "" },
  "Twitch": { "ClientId": "", "ClientSecret": "", "BotUsername": "" },
  "Kick": { "ClientId": "", "ClientSecret": "" },
  "Twitter": { "ClientId": "", "ClientSecret": "" },
  "Spotify": { "ClientId": "", "ClientSecret": "" },
  "Discord": { "ClientId": "", "ClientSecret": "", "PublicKey": "" },
  "YouTube": { "ClientId": "", "ClientSecret": "", "ApiKey": "" },
  "Azure": { "Tts": { "ApiKey": "", "Region": "westeurope" } },
  "ElevenLabs": { "ApiKey": "" },
  "Cors": { "Origins": ["https://bot-dev.nomercy.tv"] }
}
```

---

<!-- merged-from: reference/common-tasks.md | last change 2026-10-21 -->

# Common Tasks

### Adding a New API Endpoint

1. Define the service interface in `NomNomzBot.Application/<Module>/Services/`
2. Implement it in `NomNomzBot.Infrastructure/<Module>/`
3. Register it in `NomNomzBot.Infrastructure/DependencyInjection.cs`
4. Create controller in `NomNomzBot.Api/Controllers/V1/` with `[ApiVersion("1.0")]` and `[Route("api/v{version:apiVersion}/...")]`
5. Return `StatusResponseDto<T>` or `PaginatedResponse<T>`

### Adding a New Dashboard Page

1. **Load the `sleak` skill first** — before a line of UI is written, not as a review pass
   afterwards. Hierarchy decisions (which action is primary, what the eye lands on) are made while
   the screen is being laid out; retrofitting them means rewriting it.
2. View under `dashboard/src/views/dashboard/<area>/` (with its own `i18n/`); router entry and page
   placement per `frontend-ia.md` (the definitive page inventory).
3. Fetch/mutate exclusively through the **typed API client** (`dashboard/src/api`, REST + SignalR) —
   never call the API ad hoc. Refresh `server/openapi/v1.json` on any contract change, then run
   `npm run gen:api` in `dashboard/` and commit `src/api/schema.d.ts`.
4. Design-system components only (`frontend-design-system.md` + catalogue) — no raw hex/`dp`.
5. i18n keys for both `en` and `nl`; never hardcode user-facing strings.
6. Role-gate per `frontend-ia.md` §7 — hide pages below the read floor; **disable** (don't hide)
   actions below the manage floor, with a reason tooltip.
7. Re-run the Sleak checklist on the **rendered** screen before calling it done — one primary action
   per group, concentric radius, accent spent once. Source alone does not show hierarchy.

### Adding a New Twitch EventSub Subscription

Per the `twitch-eventsub.md` spec: drop a translator class (auto-discovered via
`AddImplementationsOf<IEventSubEventTranslator>`) beside the existing ones in
`NomNomzBot.Infrastructure/Platform/Eventing/Translators/` — one translator class per topic in the
Translators folder — and add the topic's condition/version/token-owner to `EventSubConditionBuilder`.
`TwitchEventSubHostedService` re-registers the full set on every (re)connect, and the translator
turns the wire payload into a domain event on the bus.

### Adding a New Integration (OAuth pattern)

1. Add the provider constant (`AuthEnums.IntegrationProvider`) and an `OAuthProviderRegistry` entry
2. Add the `{Provider}:ClientId/ClientSecret` config keys to `appsettings.json`, `.env.example` and `docker-compose.yml`
3. Add the Integrations screen row (`feature/integrations`); gate the feature in the frontend on the integration's connection state (placement per `frontend-ia.md`).

Connect, disconnect and callback are served by the generic `IntegrationOAuthController` — no per-provider controller.

### Adding a New Pipeline Action

1. Create the action implementing `ICommandAction` in `NomNomzBot.Infrastructure/Platform/Pipeline/CoreActions/` (core) or `NomNomzBot.Infrastructure/<Module>/PipelineActions/` (side-effecting)
2. Set the `ActionType` property (not `Type`) to a unique snake_case string — registration is automatic via the `ICommandAction` assembly scan (`AddImplementationsOf<ICommandAction>`); no DI edit
3. Add the contract/DTO to `NomNomzBot.Application/Abstractions/Pipeline/`
4. Surface the action in the dashboard's pipeline builder block palette (`feature/pipelines`).

---

<!-- merged-from: reference/local-dev-urls.md | last change 2026-10-21 -->

# Useful Local Dev URLs

| URL | Description |
|-----|-------------|
| `http://localhost:5090` | Dashboard dev server (Vite, proxies `/api` + `/hubs` to 5080) |
| `http://localhost:5080/scalar` | Interactive API docs (Scalar UI) — Development only, or `Api:ExposeDocs=true` |
| `http://localhost:5080/health` | Full health status (JSON) |
| `http://localhost:5080/health/live` | Liveness probe |
| `http://localhost:5080/health/ready` | Readiness probe |
| `http://localhost:5080/health/version` | Running build version |
| `http://localhost:8082` | Adminer — Postgres browser (Docker stack only; absent in the default SQLite dev runtime) |

---

<!-- merged-from: reference/setup-wizard.md | last change 2026-09-29 -->

# First-Time Setup Wizard

The app detects when no streamer account is configured and routes to the setup wizard. The wizard:

1. **Connect your first platform** — any of Twitch / Kick / YouTube / X (device code where the
   platform has it); this creates the channel. Further platforms attach as connections (D2).
2. **Connect bot account** — optional separate account the bot types from; until then the bot types
   as the streamer's own account with a user-defined line prefix (D5)
3. **Configure basics** — bot prefix, default language, timezone
4. **Enable integrations** — Spotify, Discord, etc. (can skip and do later from Settings)

After completion, lands on the dashboard home. The wizard is implemented in the dashboard
(device-code onboarding); returning users get quick login or a remembered-session restore —
never a repeat of the device-code dance.

---
