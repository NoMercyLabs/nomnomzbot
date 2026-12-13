# Architecture reference

> Merged on 2026-12-13 from 5 files. Backend, repository, stack, pipeline and Twitch facts in one place. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `d9585a876`.

Sources:

- `reference/repository-layout.md` (2026-11-21)
- `reference/tech-stack.md` (2026-10-21)
- `reference/backend-architecture.md` (2026-10-21)
- `reference/pipeline-engine.md` (2026-11-13)
- `reference/twitch-integration.md` (2026-10-16)

<!-- merged-from: reference/repository-layout.md | last change 2026-11-21 -->

# Repository Layout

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
├── dashboard/               # Frontend — Vue 3 + Vite + TypeScript (the KMP app/ was removed 2026-10-21)
│   └── src/                 #   api/ (typed client), views/<area>/ (pages, each with i18n/en.json + nl.json),
│                            #   components/, composables/, lib/, router/, stores/, realtime/
│                            # Public surfaces (OBS overlays, song-request) = compiled widgets served by the
│                            # bot + CDN-cached for SaaS (widgets-overlays); there is no static web/ folder.
├── docs/                    # Published documentation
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

## scripts/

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

---

<!-- merged-from: reference/tech-stack.md | last change 2026-10-21 -->

# Tech Stack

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

---

<!-- merged-from: reference/backend-architecture.md | last change 2026-10-21 -->

# Backend Architecture

### Clean Architecture Layers

Dependencies flow **inward only**. Domain knows nothing about the outside world.

```
NomNomzBot.Api             → Controllers, Hubs, Middleware, JWT, SignalR
NomNomzBot.Infrastructure  → EF Core, Twitch/Spotify/Discord/TTS services, pipeline engine (Platform/Pipeline), event bus (Platform/Eventing/EventBus.cs), EventSub
NomNomzBot.Application     → Use cases, service interfaces, pipeline and event-bus interfaces (IPipelineEngine, ICommandAction, IEventBus)
NomNomzBot.Domain          → Entities, domain events, value objects, no external deps
```

### Key Design Decisions

- **No MediatR** — services are injected via typed interfaces (`IAuthService`, `ITwitchApiService`, etc.) and called directly. This keeps the call stack shallow and obvious.
- **`Result<T>` pattern** — operations that can fail return `Result<T>` instead of throwing. Never return null; always return a result with a `Success` flag and optional error.
- **Soft deletes** — entities use `IsDeleted` + EF Core global query filters. Never `DELETE` from the database.
- **Multi-tenancy** — `TenantResolutionMiddleware` resolves the tenant per request from an explicit channel target (route `{channelId}` → `X-Channel-Id` header → `channelId` query), falling back to the caller's own channel (JWT `sub`) only when none is given — so an operator can act on any channel they moderate, not just their own. Gate-1 entry (`CanResolveTenantAsync`) admits any authenticated caller to any existing channel; per-action `[RequireAction]` (Gate-2) enforces their role there. A global EF query filter scopes every read to the resolved tenant.
- **Nullable reference types** — enabled everywhere (`<Nullable>enable</Nullable>`).
- **Implicit usings** — src projects use `<ImplicitUsings>enable</ImplicitUsings>` (`Directory.Build.props`).
- **Async all the way** — never `.Result` or `.Wait()`.
- **Repository + IUnitOfWork** — no raw `DbContext` in controllers.

### Key Services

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

### Controllers (all under `/api/v1/`, source in `NomNomzBot.Api/Controllers/V1/`)

**About 110 controllers (`Controllers/V1` plus host/relay controllers); do not rely on a count — read the folder.** Browse them at
`http://localhost:5080/scalar` or in `Controllers/V1/`. Each domain spec's **§5 table** is the
authoritative contract (routes + Gate-2 action keys). Major groups: auth/channels/users,
commands/builtins/pipelines/event-responses/timers/quotes, chat/moderation, rewards/live-ops/stream,
economy (currency, catalog, games, savings jars, leaderboards) , music + public song-request, TTS,
community/analytics/dashboard, integrations + OAuth (Spotify/Discord/YouTube), webhooks (in/out),
widgets, sound clips, code scripts (sandbox), roles/permissions/permits, event store, federation,
billing, platform admin (IAM, feature flags, tenant ops).

### API Conventions

- All routes: `[Route("api/v{version:apiVersion}/...")]` with `[ApiVersion("1.0")]`
- All responses: `StatusResponseDto<T>` or `PaginatedResponse<T>`
- Pagination: `?page=1&pageSize=25`
- Errors use the `StatusResponseDto` error envelope `{status:"error", message, code, args}`; `GlobalExceptionMiddleware` writes the same envelope for 500s; only the tenant-suspended 403 in `TenantResolutionMiddleware` is RFC 7807 `problem+json`.
- Interactive API docs: `http://localhost:5080/scalar`

### SignalR Hubs

| Hub | Path | Purpose |
|-----|------|---------|
| `DashboardHub` | `/hubs/dashboard` | Real-time dashboard updates (chat feed, stats, alerts) |
| `OverlayHub` | `/hubs/overlay` | Browser-source overlays (alerts, now-playing widgets) |
| `OBSRelayHub` | `/hubs/obs` | OBS WebSocket relay |
| `AdminHub` | `/hubs/admin` | Platform admin operations |

For the full event list, see `Api/Hubs/Clients/IDashboardClient.cs`.

The dashboard connects through its SignalR client (`dashboard/src/realtime`). Auth token passed as `?access_token=<jwt>`.

### Authentication Flow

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

### Running the Backend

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

### Deploy Topology

Caddy owns host port `5080`; `api-blue` / `api-green` publish nothing. `scripts/switchover.ps1` is the
zero-downtime path.

### Migrations (two sets)

Postgres migrations live in `Infrastructure/Platform/Persistence/Migrations`; SQLite migrations live in
`NomNomzBot.Migrations.Sqlite`. A schema change needs both. Prove it with `scripts/migration-check.ps1`.

### Docs Exposure

`/scalar` is served only in Development or when `Api:ExposeDocs=true`; the docker default is `false`.

### Running Tests

```bash
cd server
dotnet test                                    # all projects
dotnet test tests/NomNomzBot.Domain.Tests      # one project
```

---

<!-- merged-from: reference/pipeline-engine.md | last change 2026-11-13 -->

# Pipeline Engine

Commands and event responses run a visual pipeline. A pipeline is a **tree** of steps, not a flat list.

## Tree model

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

## Actions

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

## Conditions

Conditions are blocks (`if`, `switch`) and comparison actions. They test the user's role (broadcaster / mod / sub / vip / everyone), random chance, and variable comparisons.

## Template variables

Templates use single braces: `{user}`, `{channel.title}`, `{args.1}`, and so on. `TemplateResolver` (`NomNomzBot.Infrastructure/Platform/Templating/`) resolves them.
The double-brace form (`{{user.name}}`) is **not** implemented.
The template grammar is an open owner question. Do not spec or build a new form until the owner answers.

## Declared inputs

A pipeline can declare named `text`, `number`, `boolean`, `list`, or `object` inputs. Each declaration has a required flag, an optional default, and a description. The dashboard editor saves them with the pipeline and asks for their values in a test-run dialog. When testing an unsaved graph with changed declarations, the dashboard sends `inputDefinitions` with the draft graph and `inputs` values so validation uses the draft. Automation clients send an `inputs` object to `POST /automation/v1/invoke` and discover declarations in `GET /automation/v1/pipelines`.

Missing required values and values of the wrong JSON type fail before any step runs. A default fills an omitted optional input. Steps read a bound input with the same single-brace syntax as other variables, for example `{blocks}`. A list or object stays JSON when bound as a whole to an action field; `play_tts` accepts `{blocks}` in its `segments` field. `run_pipeline` passes named values through `named_args`. Pipelines with no declarations keep their previous invocation behavior.

## Scripting

`run_code` executes sandboxed user scripts (Jint on self-host) via `IScriptExecutor`. All other actions are compiled C# classes.

---

<!-- merged-from: reference/twitch-integration.md | last change 2026-10-16 -->

# Twitch Integration

### OAuth Flow

1. Backend redirects user to `https://id.twitch.tv/oauth2/authorize` with required scopes
2. Twitch calls back to `/api/v1/auth/twitch/callback`
3. API exchanges the code, routes the result by `state` (`user`, `bot`, or `channel_bot`), stores encrypted tokens (`ENCRYPTION_KEY`), and returns JWTs or success redirects

**Redirect URIs are computed at runtime from `App:BaseUrl`** — do not set them in config or env vars. All Twitch OAuth flows now share one callback path:
- `{App:BaseUrl}/api/v1/auth/twitch/callback`

Register only that single callback URL in the Twitch Developer Console using your actual API base URL. For the deployed-dev, local-tunnel and production domains, see the Domain table in `.claude/docs/design/PRODUCT-ALIGNMENT.md`.

**Progressive scopes** — don't request everything up front. Request scopes when the user enables the relevant feature (e.g., `channel:manage:raids` when they enable raid responses).

### Streamer Account Scopes

A fresh login requests only `TwitchLoginScopes` (`user:read:chat`, `user:write:chat`, `user:read:moderated_channels`); every other scope is requested on demand (progressive, additive re-grant). `TwitchScopeRegistry.FullCatalogue` is what the missing-scope sweep and re-grant check against.

### Bot Account Scopes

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

### EventSub (WebSocket — not webhooks)

The bot uses `wss://eventsub.wss.twitch.tv/ws` — **no public HTTPS URL required** during local dev.

Default transport: per-owner EventSub WebSocket sessions. Conduit mode (WebSocket shards, blue/green handover) is OFF by default; enable it with `EventSub:Conduits:Enabled=true` (env `EventSub__Conduits__Enabled`).

- `TwitchEventSubHostedService` runs as `IHostedService`
- Manages WebSocket lifecycle automatically
- Reconnects with exponential backoff on disconnect
- Re-registers all subscriptions after an unplanned disconnect (a Twitch `session_reconnect` is different, see below)
- Twitch sends a `reconnect` message every ~5 minutes (normal behavior, not a bug). `session_reconnect` is a handoff: subscriptions migrate to the new session and nothing is re-created.
- When conduit mode is enabled and a Twitch app secret is configured, subscriptions live on an EventSub **conduit** (2 WebSocket
  shards, one per running instance) so a blue/green deploy hands over without losing an event — see
  `.claude/docs/design/spec/twitch-eventsub.md` §10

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

### Twitch chat

- Chat **send** via `IChatProvider` = `ChatPlatformRouter` → `HelixChatProvider` for Twitch: **Helix Send Chat Message** (`POST /helix/chat/messages`, `user:write:chat`) on **every** profile — stateless, no per-channel socket, no sharding. Whispers via `POST /helix/whispers`.
- Chat **read** via EventSub `channel.chat.message` (bot `user:read:chat` scope) on every profile (`spec/scaling-qos.md` §6).
- IRC is **fully retired** — there is no `TwitchIrcService` and no TLS IRC socket; no chat flows over IRC on any profile (decision: Helix everywhere). The bot **types** via Helix Send Chat Message on its own token (`user:write:chat`) and **reads** via EventSub (`user:read:chat`); no IRC scopes are requested.
- **Note:** If `ENCRYPTION_KEY` changes, the stored bot token becomes unreadable — the bot needs to re-auth.

### Kick / YouTube chat

- Kick: send via `KickChatPlatform`; read via Kick webhook ingest (`KickWebhookController` / `IKickWebhookIngest`).
- YouTube: send via the YouTube `IChatPlatform`; read via `YouTubeLiveChatPollWorker`.
- X: not built (S031).

### Cloudflare Tunnel (for OAuth redirects)

Twitch requires HTTPS redirect URIs. For local dev:

```bash
cloudflared tunnel --url http://localhost:5080
```

`appsettings.Development.json` is gitignored and absent from a clone, so create your own. `App:BaseUrl` is set via `API_BASE_URL` → `App__BaseUrl` (`docker-compose.yml`); set it to the tunnel URL and add that URL to your Twitch app's redirect URIs. For the `ResolvePublicOrigin` precedence, see `backend-architecture.md`.

The owner's local-dev tunnel `bot-dev-api.nomercy.tv` is a dev convenience only (set in the owner's own `appsettings.Development.json`); self-host needs no NoMercy domain. See the Domain table in `PRODUCT-ALIGNMENT.md` for the deployed and planned domains.

---
