# Reference

Stable reference facts, read when a task touches the area. One section per topic.

## repository-layout

```
nomnomzbot/
├── server/                  # Backend — .NET 10; SQLite (self_host_lite) or PostgreSQL + Redis (full/saas)
│   ├── src/
│   │   ├── NomNomzBot.Domain/          # Entities, domain events, value objects, interfaces
│   │   ├── NomNomzBot.Application/     # Use cases, services, pipeline engine, IEventBus
│   │   ├── NomNomzBot.Infrastructure/  # EF Core, Twitch services, EventSub
│   │   │   └── Platform/Persistence/Migrations/  # PostgreSQL migration set
│   │   ├── NomNomzBot.Migrations.Sqlite/ # SQLite migration set (self_host_lite) — always kept in step with Postgres
│   │   └── NomNomzBot.Api/             # ASP.NET Core host, controllers, middleware
│   │       └── Hubs/                   #   SignalR hubs
│   ├── tests/
│   │   ├── NomNomzBot.Domain.Tests/
│   │   ├── NomNomzBot.Application.Tests/
│   │   ├── NomNomzBot.Infrastructure.Tests/
│   │   ├── NomNomzBot.Api.Tests/
│   │   └── NomNomzBot.E2E.Tests/       # Playwright.NET end-to-end tests
│   ├── i18n/                # Backend i18n key manifest (schema-i18n-keys.manifest.json)
│   ├── openapi/             # Committed OpenAPI snapshot v1.json (contract drift guard)
│   ├── Dockerfile           # NOT the shipped image — the root Dockerfile is; this one builds the API alone by hand
│   └── docker-compose.yml, docker-compose.dev.yml   # server-local compose files (not the deployed stack)
├── dashboard/               # Frontend — Vue 3 + Vite + TypeScript│   └── src/                 #   api/ (typed client), views/<area>/ (pages, each with i18n/en.json + nl.json),
│                            #   components/, composables/, lib/, router/, stores/, realtime/
│                            # Public surfaces (OBS overlays, song-request) = compiled widgets served by the
│                            # bot + CDN-cached for SaaS (widgets-overlays); there is no static web/ folder.
├── docs-site/               # Published documentation — Astro site at docs.nomnomz.bot (Yarn 4, own lock file)
├── docs/                    # Notes for people who work on or host the bot
├── scripts/                 # Repo scripts — index below
├── tools/                   # Developer tooling
│   └── streamdeck/          #   Stream Deck plugin
├── devbox/                  # Containerised work environment (browser VS Code / Dev Containers / Remote-SSH)
├── .devcontainer/           # VS Code Dev Containers entry point for devbox
├── .githooks/               # commit-msg hook (rejects Co-Authored-By); enable with core.hooksPath
├── .github/                 # CI workflows (ci.yml, Stream Deck release workflows)
├── .claude/                 # Specs, reference docs, skills, agent config
├── handoff/                 # Cross-track work orders — unused during the remediation campaign (D7)
├── dist/                    # Build/distribution output — gitignored
├── .scratch/                # Throwaway artifacts — gitignored
├── docker-compose.yml       # Root compose — caddy + api-blue/api-green, built from the ROOT Dockerfile
├── Dockerfile               # The shipped image (CI builds it; the deployed stack runs it)
├── Caddyfile                # Caddy front for the blue/green pair
├── start.sh                 # Run API + dashboard from source in Development (SQLite, hot reload)
├── README.md
├── FEATURES.md              # Feature inventory
├── FEATURES-BY-SIDEBAR.md   # Feature inventory grouped by dashboard sidebar entry
├── DEPLOY.md                # Deployment chooser — desktop / docker / saas (the dashboard is bundled in each)
├── deploy.sh                # One deploy script per OS: <scenario>
├── deploy.ps1
└── .env.example
```

The HTML mockups / research docs live in the `nomnomzbot-design` repo — an external archived repo,
not in this tree.

### scripts/

| Script | Purpose |
|--------|---------|
| `close-slice.ps1` | Delete a shipped slice's bullet from the execution plan and commit the deletion |
| `dev-api.ps1` | Start / stop / status of the local dev API (waits for `/health`) |
| `free-disk-and-recover.ps1` | Disk-full Postgres crash-loop recovery: prune dangling images, verify recovery |
| `guard-single-color.sh` | Runs on the deploy host via cron; keeps only the healthy blue/green colour up |
| `stack-watchdog.sh` | Runs on the deploy host via cron, every minute; restarts a container that Docker lists as running while its process or its published port is gone (test: `stack-watchdog.test.sh`) |
| `land-worktree.ps1` | Merge a finished worktree-agent branch, sanity-check `v1.json`, push and watch |
| `migration-check.ps1` | Prove a migration works on an upgrade (database that already holds rows) |
| `mint-jwt.py` | Mint an HS256 access JWT to drive a deployed instance as an authenticated user |
| `spam-enforcement-mutation-check.ps1` | Spam-enforcement mutation harness: delete one guard in SpamEnforcementExecutor, run its tests, record which tests notice, restore |
| `proxmox-triage.ps1` | Read-only "what is wrong with the deployed bot" triage |
| `push-and-watch.ps1` | Push to origin/master and block on the CI verdict |
| `refresh-openapi.ps1` | Regenerate `server/openapi/v1.json` from a running API |
| `ship.ps1` | Post-push pipeline: watch CI, deploy on green, verify health and image freshness |
| `slice-check.ps1` | Per-slice gate: build, scoped tests, csharpier, style cleanup, ReSharper inspection |
| `switchover.ps1` | Zero-downtime blue/green deploy step |
| `verify-tree.ps1` | Full-tree, all-suites check that HEAD is green |

## tech-stack

| Layer | Technology |
|-------|-----------|
| Backend runtime | .NET 10, C# 14 |
| Backend framework | ASP.NET Core with Asp.Versioning.Mvc |
| ORM | EF Core 10 + Npgsql (PostgreSQL 16) |
| Embedded DB | SQLite (EF Core Sqlite) — `self_host_lite`, the default dev/desktop runtime |
| Cache / pub-sub | Redis 7 |
| Real-time | ASP.NET SignalR (WebSocket) |
| Auth | JWT · provider-generic sign-in (D2): device code or auth code + PKCE per platform · OAuth code flow for integrations · web refresh token in an HttpOnly cookie |
| Logging | Serilog |
| Frontend (dashboard) | Vue 3 + Vite + TypeScript + shadcn-vue + Tailwind (`dashboard/`), served by the bot; PWA |
| Public surfaces | Widget system (OBS overlays, song-request, OAuth landing) — compiled from source, served by the bot, CDN-cached for SaaS |
| Widgets | Vue SFC compiled by a pooled Jint + @vue/compiler-sfc (`JintVueSfcCompiler`), bundled by the esbuild binary, served by `OverlayVueRuntimeController` |
| Backend comms (FE) | Typed API client over REST (v1 API, types generated from the OpenAPI snapshot) + SignalR (realtime) |
| Payments | Stripe.net (present in `Directory.Packages.props`) |
| Scripting | Jint runs the script; on save the esbuild binary (`EsbuildScriptBundler`) strips TypeScript and bundles relative imports. esbuild is in the Docker image and CI; for local tests set `Widgets__EsbuildPath` to a downloaded `@esbuild/<platform>` binary |
| WASM runtime | Wasmtime (present in `Directory.Packages.props`) |
| Validation | FluentValidation (present in `Directory.Packages.props`) |
| Mapping | Mapster (present in `Directory.Packages.props`) |
| JSON | Newtonsoft.Json (present in `Directory.Packages.props`) — the serializer and dead-reference policy is an open owner question |
| IDs | Ulid (present in `Directory.Packages.props`) |

## backend-architecture

#### Clean Architecture Layers

Dependencies flow **inward only**. Domain knows nothing about the outside world.

```
NomNomzBot.Api             → Controllers, Hubs, Middleware, JWT, SignalR
NomNomzBot.Infrastructure  → EF Core, Twitch/Spotify/Discord/TTS services, pipeline engine (Platform/Pipeline), event bus (Platform/Eventing/EventBus.cs), EventSub
NomNomzBot.Application     → Use cases, service interfaces, pipeline and event-bus interfaces (IPipelineEngine, ICommandAction, IEventBus)
NomNomzBot.Domain          → Entities, domain events, value objects, no external deps
```

#### Key Design Decisions

- **No MediatR** — services are injected via typed interfaces (`IAuthService`, `ITwitchApiService`, etc.) and called directly. This keeps the call stack shallow and obvious.
- **`Result<T>` pattern** — operations that can fail return `Result<T>` instead of throwing. Never return null; always return a result with a `Success` flag and optional error.
- **Soft deletes** — entities use `IsDeleted` + EF Core global query filters. Never `DELETE` from the database.
- **Multi-tenancy** — `TenantResolutionMiddleware` resolves the tenant per request from an explicit channel target (route `{channelId}` → `X-Channel-Id` header → `channelId` query), falling back to the caller's own channel (JWT `sub`) only when none is given — so an operator can act on any channel they moderate, not just their own. Gate-1 entry (`CanResolveTenantAsync`) admits any authenticated caller to any existing channel; per-action `[RequireAction]` (Gate-2) enforces their role there. A global EF query filter scopes every read to the resolved tenant.
- **Nullable reference types** — enabled everywhere (`<Nullable>enable</Nullable>`).
- **Implicit usings** — src projects use `<ImplicitUsings>enable</ImplicitUsings>` (`Directory.Build.props`).
- **Async all the way** — never `.Result` or `.Wait()`.
- **Repository + IUnitOfWork** — no raw `DbContext` in controllers.

#### Key Services

| Service | Location | Purpose |
|---------|----------|---------|
| `AuthService` | Infrastructure | JWT creation, Twitch token exchange (device code + refresh) |
| `ITwitchHelixClient` | Application contract, Infrastructure impl | Typed Helix client — 26 sub-clients covering the full Helix surface |
| `TwitchEventSubHostedService` | Infrastructure (`Platform/Eventing`) | EventSub lifecycle over `WebSocketEventSubTransport`; 74 event translators |
| `IChatProvider` = `ChatPlatformRouter` | Infrastructure | Dispatches to per-platform `IChatPlatform` implementations (`HelixChatProvider` for Twitch, `KickChatPlatform`, YouTube live chat); also implements `IInboundOriginChatSender` (replies go to the message's origin platform) |
| `MusicService` + `SpotifyMusicProvider` | Infrastructure (`Music/`) | Now playing, queue, playback control (provider-backed) |
| `DiscordGuildService` / `DiscordNotificationConfigService` / `DiscordGuildDirectoryService` / `DiscordNotificationRoleService` | Infrastructure (`Discord/`) | Guild sync, notification config, guild directory, role buttons |
| `TtsService` | Infrastructure | Azure Cognitive Services + ElevenLabs provider |
| `PipelineEngine` | Infrastructure | Executes pipeline action chains |

#### Controllers (all under `/api/v1/`, source in `NomNomzBot.Api/Controllers/V1/`)

**About 110 controllers (`Controllers/V1` plus host/relay controllers); do not rely on a count — read the folder.** Browse them at
`http://localhost:5080/scalar` or in `Controllers/V1/`. Each domain spec's **§5 table** is the
authoritative contract (routes + Gate-2 action keys). Major groups: auth/channels/users,
commands/builtins/pipelines/event-responses/timers/quotes, chat/moderation, rewards/live-ops/stream,
economy (currency, catalog, games, savings jars, leaderboards) , music + public song-request, TTS,
community/analytics/dashboard, integrations + OAuth (Spotify/Discord/YouTube), webhooks (in/out),
widgets, sound clips, code scripts (sandbox), roles/permissions/permits, event store, federation,
billing, platform admin (IAM, feature flags, tenant ops).

#### API Conventions

- All routes: `[Route("api/v{version:apiVersion}/...")]` with `[ApiVersion("1.0")]`
- All responses: `StatusResponseDto<T>` or `PaginatedResponse<T>`
- Pagination: `?page=1&pageSize=25`
- Errors use the `StatusResponseDto` error envelope `{status:"error", message, code, args}`; `GlobalExceptionMiddleware` writes the same envelope for 500s; only the tenant-suspended 403 in `TenantResolutionMiddleware` is RFC 7807 `problem+json`.
- Interactive API docs: `http://localhost:5080/scalar`

#### SignalR Hubs

| Hub | Path | Purpose |
|-----|------|---------|
| `DashboardHub` | `/hubs/dashboard` | Real-time dashboard updates (chat feed, stats, alerts) |
| `OverlayHub` | `/hubs/overlay` | Browser-source overlays (alerts, now-playing widgets) |
| `OBSRelayHub` | `/hubs/obs` | OBS WebSocket relay |
| `AdminHub` | `/hubs/admin` | Platform admin operations |

For the full event list, see `Api/Hubs/Clients/IDashboardClient.cs`.

The dashboard connects through its SignalR client (`dashboard/src/realtime`). Auth token passed as `?access_token=<jwt>`.

#### Authentication Flow

1. **Login is provider-generic (D2):** `auth/{provider}/device[/poll]` via `ILoginProviderRegistry`, and
   `auth/{provider}/authorize` + `/callback` for code-flow providers. Twitch device code (secret-free,
   approve on twitch.tv/activate) is the `provider=twitch` case. The per-channel bot login is
   `auth/twitch/channels/{channelId}/bot/device` (+ poll). Shared public client by default, BYOC encouraged.
2. The authorization-code callback (`/api/v1/auth/twitch/callback`, GET + POST) remains for redirect-based
   flows and integration OAuth.
3. Tokens are AES-encrypted at rest. JWT sent as `Authorization: Bearer <token>`; refresh via
   `POST /api/v1/auth/refresh`. Native clients keep tokens in the OS keychain; the **web build keeps the
   refresh token in an HttpOnly+Secure cookie — never localStorage**.
4. **Progressive scopes** — enabling a feature that needs new scopes triggers the action-required flow
   (chat + dashboard prompt → one-click additive re-grant). Never force a logout for a scope change.

**Impersonation (act-as)** is a full identity swap.
- The web build holds the act-as token in the httpOnly `nnz_act_as` cookie; native clients send `actAsToken`.
- `POST /auth/refresh` re-mints the impersonated user for the life of the support session.
- `POST /auth/impersonation/exit` ends it and returns the operator session.

#### Running the Backend

Commands are identical on every OS (run from the repo root):

```bash
# Optional — only for the full profile; plain `dotnet run` is self_host_lite on SQLite
docker compose up -d postgres redis adminer

# Run API locally (auto-migrates, auto-seeds on first start)
cd server/src/NomNomzBot.Api
dotnet run
```

On first start the API:
1. Resolves the deployment profile; Development with no Postgres/Redis reachable → `SelfHostLite` on SQLite (the appsettings Postgres connection is unused in that mode)
2. Runs all EF Core migrations
3. Seeds reference data (TTS voices, permission presets)
4. Starts Twitch EventSub WebSocket

Local dev URLs — the API always runs on its committed, documented default (`5080`), whether or not
the dashboard dev server is also running:
- `http://localhost:5080` — API
- `http://localhost:5080/scalar` — Interactive docs
- `http://localhost:5080/health` — Health check (JSON)
- `http://localhost:5080/health/version` — running build/commit
- `http://localhost:8082` — Adminer (DB browser)

The dashboard dev server (`npm run dev` in `dashboard/`) listens on its own port, `5090`
(`vite.config.ts`), so it never collides with the API's `5080`; its dev-only Vite proxy targets
`http://localhost:5080` (override with `NNZ_API` to point at another bot). The two documented commands
(`dotnet run` + `npm run dev`) run together with **zero flags and zero env vars** on a fresh clone. See *Running the Frontend* below.

**OAuth redirect URI for local dev — always `http://localhost:5080/api/v1/auth/twitch/callback`.**
`ResolvePublicOrigin` picks the public origin by this precedence: (1) an explicit non-loopback
`App:BaseUrl` wins outright; (2) `X-Forwarded-Host`/`X-Forwarded-Proto`; (3) the loopback default.
The local two-port result falls out of rule 2: the dev proxy forwards no headers, so the API reports its
own origin (`5080`), not the dashboard dev-server port (`5090`). The redirect must byte-match what is
registered in the Twitch Developer Console, and the owner registers `5080`. Real reverse-proxy
deployments (Cloudflare Tunnel, Proxmox) set `App:BaseUrl` or forward the headers, so the forwarded
origin is the one used there.

#### Deploy Topology

Caddy owns host port `5080`; `api-blue` / `api-green` publish nothing. `scripts/switchover.ps1` is the
zero-downtime path.

#### Migrations (two sets)

Postgres migrations live in `Infrastructure/Platform/Persistence/Migrations`; SQLite migrations live in
`NomNomzBot.Migrations.Sqlite`. A schema change needs both. Prove it with `scripts/migration-check.ps1`.

#### Docs Exposure

`/scalar` is served only in Development or when `Api:ExposeDocs=true`; the docker default is `false`.

#### Running Tests

```bash
cd server
dotnet test                                    # all projects
dotnet test tests/NomNomzBot.Domain.Tests      # one project
```

## frontend-architecture

> **Locked stack.** The frontend is the **Vue 3 dashboard** in `dashboard/` (Vite, TypeScript,
> shadcn-vue components, Tailwind). It is **built and live**: the dashboard pages run against the real
> API, and the bot serves the build from its own origin. The Kotlin Multiplatform + Compose app that
> came before it was removed on 2026-10-21 (Stoney: "get Vue ported over to dev and take down kmp
> fully"); do not recreate `app/`.
> Authoritative specs in `.claude/docs/design/spec/`: `frontend-vue-foundation.md` (stack, decisions, entry gate), `frontend-vue-components.md`, `frontend-ia.md`
> (navigation/IA, three-plane shell, role gating), `frontend-design-system.md` + `.catalogue.md` (shadcn port).

#### What's established

- **Dashboard = the Vue app in `dashboard/`**, a web client. It is installable as a PWA.
- **Profile-agnostic, direct-connect** — the dashboard talks REST + SignalR straight to the backend that
  served it; there is **no central broker/orchestrator**, so a self-host bot needs **zero NoMercy
  infrastructure or oversight**:
  - Self-host → the bot serves the dashboard at `localhost` / LAN, or the operator's own exposed URL.
  - SaaS → the SaaS API serves it (NoMercy Labs only, see `DEPLOY.md`).
  - The dashboard only talks to the origin that served it. To use a different bot's dashboard, open
    that bot's URL.
- **The bot serves two web surfaces:** (1) the **Vue dashboard**, and (2) the **public surfaces** that
  viewers/OBS hit without any app:
  - Song-request page (viewers)
  - Overlays / widgets (OBS browser source — the widget system)
  - OAuth callback landing

  These public surfaces are **compiled widgets** — built from source at build time, served by the bot, and
  CDN-cached for SaaS; **not** static files (there is no `web/` folder). Widget source is compiled on the
  server and served by the bot from the compiled-widget cache — see `spec/code-execution.md` (widget-sdk) and
  `spec/widgets-chat.md` (section widgets-overlays).

#### Layout of `dashboard/src`

`api/` (typed client and the generated `schema.d.ts`), `realtime/` (SignalR), `router/`, `stores/`,
`composables/`, `components/` (shared and layout components), `lib/` (helpers, one file per kind),
`i18n/` (shared messages), `layouts/`, `views/` (one folder per page area, each with its own `i18n/`).

#### Backend comms

- A **typed API client** (`dashboard/src/api`) is the single integration point with the backend:
  - **REST** against the v1 API; types come from `server/openapi/v1.json` (`npm run gen:api`).
  - **SignalR** for realtime (dashboard / overlay hubs).
- Auth token is passed to hubs as `?access_token=<jwt>` (see SignalR Hubs above).

#### i18n

- Supported languages: English (`en`), Dutch (`nl`). Never hardcode user-facing strings.
- Strings live in the `i18n/en.json` and `i18n/nl.json` files next to each view (shared ones in
  `dashboard/src/i18n`). Every new string gets both languages.

#### Running the Frontend

From `dashboard/`:

```bash
npm ci
npm run dev          # Vite dev server (hot reload), http://localhost:5090
npm run build-only   # production bundle in dashboard/dist
```

The dev server listens on `5090`; run it alongside a plain `dotnet run` API (its committed
default, `5080` — see *Running the Backend*) with **no flags or env vars needed** — the Vite proxy
forwards `/api` + `/hubs` to `http://localhost:5080` by default (`vite.config.ts`, override with
`NNZ_API` to point at a different backend). OAuth redirects (`ResolvePublicOrigin`) resolve to the
API's own origin — register `http://localhost:5080/api/v1/auth/twitch/callback` in the Twitch
Developer Console for local dev. `start.sh` runs both together this way. The production bundle is built
by the root `Dockerfile` (a Node stage) and, for the single-file publish, by `-p:BundleDashboard=true`;
that build serves everything from one origin — no proxy, no port split.

#### Verify before commit

The same commands the CI dashboard job runs, from `dashboard/`:

- `npm run gen:api` then `git diff --exit-code -- src/api/schema.d.ts` — the generated types match the snapshot.
- `npm run type-check`
- `npm run lint` (oxlint, ESLint, spelling, duplicate-code)
- `npx vitest run`
- `npm run build-only`
- `scripts/refresh-openapi.ps1` + `npm run gen:api` on any contract change.

## twitch-integration

#### OAuth Flow

1. Backend redirects user to `https://id.twitch.tv/oauth2/authorize` with required scopes
2. Twitch calls back to `/api/v1/auth/twitch/callback`
3. API exchanges the code, routes the result by `state` (`user`, `bot`, or `channel_bot`), stores encrypted tokens (`ENCRYPTION_KEY`), and returns JWTs or success redirects

**Redirect URIs are computed at runtime from `App:BaseUrl`** — do not set them in config or env vars. All Twitch OAuth flows now share one callback path:
- `{App:BaseUrl}/api/v1/auth/twitch/callback`

Register only that single callback URL in the Twitch Developer Console using your actual API base URL. For the deployed-dev, local-tunnel and production domains, see the Domain table in `.claude/docs/design/PRODUCT-ALIGNMENT.md`.

**Progressive scopes** — don't request everything up front. Request scopes when the user enables the relevant feature (e.g., `channel:manage:raids` when they enable raid responses).

#### Streamer Account Scopes

A fresh login requests only `TwitchLoginScopes` (`user:read:chat`, `user:write:chat`, `user:read:moderated_channels`); every other scope is requested on demand (progressive, additive re-grant). `TwitchScopeRegistry.FullCatalogue` is what the missing-scope sweep and re-grant check against.

#### Bot Account Scopes

All six `AuthService.BotScopes`:

```
user:read:chat       # read chat via EventSub channel.chat.message
user:write:chat      # send chat via Helix Send Chat Message
user:bot             # chatbot badge on an app-token send
chat:read            # legacy IRC scope, still requested
chat:edit            # legacy IRC scope, still requested
user:read:whispers   # the bot's own whisper inbox (user.whisper.message)
```

IRC is retired for transport.

#### EventSub (WebSocket — not webhooks)

The bot uses `wss://eventsub.wss.twitch.tv/ws` — **no public HTTPS URL required** during local dev.

Default transport: per-owner EventSub WebSocket sessions. Conduit mode (WebSocket shards, blue/green handover) is OFF by default; enable it with `EventSub:Conduits:Enabled=true` (env `EventSub__Conduits__Enabled`).

- `TwitchEventSubHostedService` runs as `IHostedService`
- Manages WebSocket lifecycle automatically
- Reconnects with exponential backoff on disconnect
- Re-registers all subscriptions after an unplanned disconnect (a Twitch `session_reconnect` is different, see below)
- Twitch sends a `reconnect` message every ~5 minutes (normal behavior, not a bug). `session_reconnect` is a handoff: subscriptions migrate to the new session and nothing is re-created.
- When conduit mode is enabled and a Twitch app secret is configured, subscriptions live on an EventSub **conduit** (2 WebSocket
  shards, one per running instance) so a blue/green deploy hands over without losing an event — see
  `.claude/docs/design/spec/twitch-platform.md` (twitch-eventsub) §10

**EventSub topics (sample — 74 topics subscribed):**
- `stream.online` / `stream.offline`
- `channel.follow`
- `channel.subscribe` / `channel.subscription.gift`
- `channel.cheer`
- `channel.raid`
- `channel.channel_points_custom_reward_redemption.add`
- `channel.poll.begin` / `channel.poll.end`
- `channel.prediction.begin` / `channel.prediction.end`
- `channel.chat.message` (requires bot `user:read:chat` scope)

#### Twitch chat

- Chat **send** via `IChatProvider` = `ChatPlatformRouter` → `HelixChatProvider` for Twitch: **Helix Send Chat Message** (`POST /helix/chat/messages`, `user:write:chat`) on **every** profile — stateless, no per-channel socket, no sharding. Whispers via `POST /helix/whispers`.
- Chat **read** via EventSub `channel.chat.message` (bot `user:read:chat` scope) on every profile (`spec/scaling-qos.md` §6).
- IRC is **fully retired** — there is no `TwitchIrcService` and no TLS IRC socket; no chat flows over IRC on any profile (decision: Helix everywhere). The bot **types** via Helix Send Chat Message on its own token (`user:write:chat`) and **reads** via EventSub (`user:read:chat`); no IRC scopes are requested.
- **Note:** If `ENCRYPTION_KEY` changes, the stored bot token becomes unreadable — the bot needs to re-auth.

#### Kick / YouTube chat

- Kick: send via `KickChatPlatform`; read via Kick webhook ingest (`KickWebhookController` / `IKickWebhookIngest`).
- YouTube: send via the YouTube `IChatPlatform`; read via `YouTubeLiveChatPollWorker`.
- X: not built (S031).

#### Cloudflare Tunnel (for OAuth redirects)

Twitch requires HTTPS redirect URIs. For local dev:

```bash
cloudflared tunnel --url http://localhost:5080
```

`appsettings.Development.json` is gitignored and absent from a clone, so create your own. `App:BaseUrl` is set via `API_BASE_URL` → `App__BaseUrl` (`docker-compose.yml`); set it to the tunnel URL and add that URL to your Twitch app's redirect URIs. For the `ResolvePublicOrigin` precedence, see `backend-architecture.md`.

The owner's local-dev tunnel `bot-dev-api.nomercy.tv` is a dev convenience only (set in the owner's own `appsettings.Development.json`); self-host needs no NoMercy domain. See the Domain table in `PRODUCT-ALIGNMENT.md` for the deployed and planned domains.

## environment-variables

#### Backend — `nomnomzbot/.env`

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

#### Config-only switches

Not mapped in `.env` or the compose file. Set them as environment variables or in `appsettings`.

| Key | Env var | Default | Description |
|-----|---------|---------|-------------|
| `EventSub:Conduits:Enabled` | `EventSub__Conduits__Enabled` (compose: `EVENTSUB_CONDUITS_ENABLED`) | `false` | Opt-in EventSub conduit mode. Off by default: the 2026-09-29 conduit deploy made the bot deaf |

For local `dotnet run` dev (not Docker): put Twitch credentials in `appsettings.Development.json` instead. All other settings fall back to `appsettings.json` defaults.

#### Frontend

The Vue dashboard is **profile-agnostic** — it needs no configuration of its own. It talks to the
origin that served it (no picker). In development only, `NNZ_API` points the Vite proxy at another bot
(default `http://localhost:5080`). `VITE_SIGN_IN_OPEN=true` at build time keeps sign-in open (the Docker
image and the single-file publish set it).

#### `appsettings.json` structure (config hierarchy — abridged; see `appsettings.json` for the full list)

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

## common-tasks

#### Adding a New API Endpoint

1. Define the service interface in `NomNomzBot.Application/<Module>/Services/`
2. Implement it in `NomNomzBot.Infrastructure/<Module>/`
3. Register it in `NomNomzBot.Infrastructure/DependencyInjection.cs`
4. Create controller in `NomNomzBot.Api/Controllers/V1/` with `[ApiVersion("1.0")]` and `[Route("api/v{version:apiVersion}/...")]`
5. Return `StatusResponseDto<T>` or `PaginatedResponse<T>`

#### Adding a New Dashboard Page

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

#### Adding a New Twitch EventSub Subscription

Per the `twitch-eventsub.md` spec: drop a translator class (auto-discovered via
`AddImplementationsOf<IEventSubEventTranslator>`) beside the existing ones in
`NomNomzBot.Infrastructure/Platform/Eventing/Translators/` — one translator class per topic in the
Translators folder — and add the topic's condition/version/token-owner to `EventSubConditionBuilder`.
`TwitchEventSubHostedService` re-registers the full set on every (re)connect, and the translator
turns the wire payload into a domain event on the bus.

#### Adding a New Integration (OAuth pattern)

1. Add the provider constant (`AuthEnums.IntegrationProvider`) and an `OAuthProviderRegistry` entry
2. Add the `{Provider}:ClientId/ClientSecret` config keys to `appsettings.json`, `.env.example` and `docker-compose.yml`
3. Add the Integrations screen row (`feature/integrations`); gate the feature in the frontend on the integration's connection state (placement per `frontend-ia.md`).

Connect, disconnect and callback are served by the generic `IntegrationOAuthController` — no per-provider controller.

#### Adding a New Pipeline Action

1. Create the action implementing `ICommandAction` in `NomNomzBot.Infrastructure/Platform/Pipeline/CoreActions/` (core) or `NomNomzBot.Infrastructure/<Module>/PipelineActions/` (side-effecting)
2. Set the `ActionType` property (not `Type`) to a unique snake_case string — registration is automatic via the `ICommandAction` assembly scan (`AddImplementationsOf<ICommandAction>`); no DI edit
3. Add the contract/DTO to `NomNomzBot.Application/Abstractions/Pipeline/`
4. Surface the action in the dashboard's pipeline builder block palette (`feature/pipelines`).

## pipeline-engine

Commands and event responses run a visual pipeline. A pipeline is a **tree** of steps, not a flat list.

### Tree model

Each `PipelineStep` (`NomNomzBot.Domain/Commands/Entities/PipelineStep.cs`) carries:

- `ParentStepId` — the owning block; null for a top-level step.
- `Branch` — the lane inside the parent (for example `then` / `else`).
- `BlockKind` — null for a leaf action step; a value below for a block step.
- `BlockConfigJson` — block-specific settings (condition, switch value, loop mode, case weight).
- `ActionType` — the snake_case action key (leaf steps).
- `ConfigJson` — the action's own settings.

**Control-flow block kinds:**

- `if` (with else-if / else lanes)
- `switch` / `switch_case`
- `loop`
- `random_branch` / `random_case`
- `try`
- `detached_step`

**Control-flow actions:** `break`, `continue`, `return_value`, `run_pipeline`, `wait_for_event`.

### Actions

`ActionType` strings are snake_case (`send_message`, `timeout`, ...). Unknown types are rejected at save time.
About 110 types exist. The families:

- **Chat and messaging:** `send_message`, `send_reply`, `announce`, `shoutout`, `send_webhook`, `send_discord_notification`.
- **Moderation:** `ban`, `timeout`, `delete_message`, `permit`, `unpermit`, `start_raid`.
- **State:** `set_variable`, counters (`set_counter`, `adjust_counter`), viewer data (`set_viewer_data`, ...), `set_pronoun`, `pick_from_list`, `post_quote`.
- **Flow and timing:** `wait`, `wait_for_event`, `wait_until_raid_fires`, `comparison`, `stop`, `run_pipeline`, `schedule_pipeline`.
- **Economy and games:** currency (`grant_currency`, `deduct_currency`, `check_balance`), giveaways, live games, jar, redemptions.
- **Music and song requests:** `music_*` and `song_*` actions.
- **Audio and TTS:** `play_sound`, `stop_sound`, `play_tts`, `tts_synthesize`.
- **Overlays and OBS:** `widget_event`, `obs_*`.
- **VTube Studio:** `vts_*`.
- **Custom code:** `run_code`.

The live catalogue is `GET /api/v1/channels/{channelId}/pipelines/actions` (`PipelinesController`). Use it, not this list, as the source of truth.

Actions implement `ICommandAction` and register by assembly scan. See *Adding a New Pipeline Action* in `common-tasks.md`.

### Conditions

Conditions are blocks (`if`, `switch`) and comparison actions. They test the user's role (broadcaster / mod / sub / vip / everyone), random chance, and variable comparisons.

### Template variables

Templates use single braces: `{user}`, `{channel.title}`, `{args.1}`, and so on. `TemplateResolver` (`NomNomzBot.Infrastructure/Platform/Templating/`) resolves them.
The double-brace form (`{{user.name}}`) is **not** implemented.
The template grammar is an open owner question. Do not spec or build a new form until the owner answers.

### Declared inputs

A pipeline can declare named `text`, `number`, `boolean`, `list`, or `object` inputs. Each declaration has a required flag, an optional default, and a description. The dashboard editor saves them with the pipeline and asks for their values in a test-run dialog. When testing an unsaved graph with changed declarations, the dashboard sends `inputDefinitions` with the draft graph and `inputs` values so validation uses the draft. Automation clients send an `inputs` object to `POST /automation/v1/invoke` and discover declarations in `GET /automation/v1/pipelines`.

Missing required values and values of the wrong JSON type fail before any step runs. A default fills an omitted optional input. Steps read a bound input with the same single-brace syntax as other variables, for example `{blocks}`. A list or object stays JSON when bound as a whole to an action field; `play_tts` accepts `{blocks}` in its `segments` field. `run_pipeline` passes named values through `named_args`. Pipelines with no declarations keep their previous invocation behavior.

### Scripting

`run_code` executes sandboxed user scripts (Jint on self-host) via `IScriptExecutor`. All other actions are compiled C# classes.

## design-system

- **Source of truth:** shadcn/ui (new-york), ported 1:1 to the Vue dashboard (shadcn-vue) — full spec in `.claude/docs/design/spec/frontend-design-system.md`.
- **Tokens:** shadcn's closed **OKLCH** contract (Tailwind v4), **neutral base**; the accent is **dynamic — derived at runtime from the signed-in user's Twitch chat color** (subtle, light + dark).
- **Components:** a closed catalogue, variants-as-data, built on the shadcn-vue primitives in `dashboard/src/components`. **Icons:** the designer's pack (Line style), imported as `~icons/nnz/<name>`.
- **Enforcement (as-built, 2026-10-21):** the CI dashboard job runs `npm run lint` (oxlint, ESLint with the project rules in `dashboard/eslint-rules`, cspell spelling, and jscpd duplicate-code) and `npx vitest run`, which includes the design guard specs (`dashboard/src/__tests__/structure.spec.ts` and the per-area guard lists). They fail on a hard-coded color or size, an off-catalogue component, and a hand-written formatter.
- The old Figma (`MkKBuW2Ee6T5jC8fCtZsM0`) is discarded; the HTML mockups (`nomnomzbot-design` — external archived repo, not in this tree) are a loose historical reference only.

## local-dev-urls

| URL | Description |
|-----|-------------|
| `http://localhost:5090` | Dashboard dev server (Vite, proxies `/api` + `/hubs` to 5080) |
| `http://localhost:5080/scalar` | Interactive API docs (Scalar UI) — Development only, or `Api:ExposeDocs=true` |
| `http://localhost:5080/health` | Full health status (JSON) |
| `http://localhost:5080/health/live` | Liveness probe |
| `http://localhost:5080/health/ready` | Readiness probe |
| `http://localhost:5080/health/version` | Running build version |
| `http://localhost:8082` | Adminer — Postgres browser (Docker stack only; absent in the default SQLite dev runtime) |

## setup-wizard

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
