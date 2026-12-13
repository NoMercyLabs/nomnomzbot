# Spec: frontend (IA, data layer, structure, Vue plan)

> Merged on 2026-12-13 from 8 files. Frontend specs, including the Vue page map that scripts/check-page-map.py reads. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/frontend.md` (2026-10-28)
- `design/spec/frontend-ia.md` (2026-10-28)
- `design/spec/frontend-data-layer.md` (2026-10-28)
- `design/spec/frontend-structure.md` (2026-10-28)
- `design/spec/frontend-vue-components.md` (2026-12-09)
- `design/spec/frontend-vue-foundation.md` (2026-10-13)
- `design/spec/frontend-vue-page-map.md` (2026-10-13)
- `design/spec/community-dashboard.md` (2026-09-30)

<!-- merged-from: design/spec/frontend.md | last change 2026-10-28 -->

# Frontend — Interface Specification

**Status:** Implementable. Build the dashboard from this directly.
**Subsystem:** The NomNomzBot dashboard — one **Kotlin Multiplatform (KMP) + Compose Multiplatform** codebase shipping the **identical** app to **JVM desktop** and **web (wasmJs)** (Android/iOS later). Profile-agnostic, direct-connect: REST (v1) + SignalR are reached through one typed shared client; there is no broker. Public viewer/OBS pages (song-request, overlays, OAuth landing) are **not** this app — they are served by the API host and are out of scope here.

## Grounding & locked decisions (binding)

- **One codebase, two first-class targets.** Desktop (`jvm`) and web (`wasmJs`) build from the **same** `commonMain` — the web build is a full dashboard, not a cut-down view. Every decision below is constrained by **wasmJs parity**: no JVM-only shortcut (reflection, `Locale.setDefault`, raw sockets) may leak into `commonMain`.
- **Profile-agnostic, direct-connect.** The app needs only a backend **base URL** and talks REST + SignalR straight to it — no central orchestrator, so a self-host bot needs zero NoMercy infrastructure. **Native is multi-origin** (a saved-connection switcher fed by mDNS LAN discovery + manual add; switching swaps the active backend + its keychain token and reconnects). **Web is single-origin** — it only talks to the origin that served it (`window.location.origin`); no host picker, mDNS is a no-op.
- **The typed shared client is the *only* integration point.** Screens fetch/mutate exclusively through it (REST + SignalR). No screen constructs an `HttpClient`, URL, or hub connection ad hoc.
- **i18n: `en` + `nl`, never hardcode user-facing strings.** Compose Multiplatform resources; runtime locale switch without restart.
- **shadcn/ui (new-york) is the design source of truth** — ported 1:1 to Compose; fully specified in `frontend-design-system.md`. The previous Figma file is discarded (it did not represent a viable dashboard); a fresh Figma, if ever minted, is derived *from* this spec, never the reverse. The OKLCH token contract, component catalogue, and the dynamic chat-color accent live in `frontend-design-system.md` (§8 below is a summary).
- **Hand-synced DTOs, guarded against drift.** REST DTOs and endpoint facades are hand-written `@Serializable` Kotlin types in `core/network`. The backend's committed OpenAPI snapshot (`server/openapi/v1.json`) is the source of truth. `ApiContractTest` fails when a Kotlin DTO field is missing from the matching backend schema. `ApiRouteContractTest` fails when a client URL is not a route the API serves. SignalR has no schema → hand-authored.
- **Kotlin/Compose house style.** Explicit types, `commonMain`-first, feature packages (never a `misc`/`utils` dump), one responsibility per file, UDF state. PolyForm Noncommercial header on every source file (`//` line comments).

---

## 1. Module & source-set structure

The KMP project lives under `app/` (per repo layout). **One** Compose module, `:composeApp`, holds all targets — a separate `:shared` module is added only if a non-Compose consumer ever appears (YAGNI until then). Targets now: `jvm` (desktop), `wasmJs` (web). `androidTarget` / iOS frameworks are added later without touching `commonMain`.

```
app/
├── settings.gradle.kts                      # includes :composeApp
├── gradle/libs.versions.toml                # version catalog (the §10 coordinate set)
├── build.gradle.kts
└── composeApp/
    ├── build.gradle.kts                     # kotlin { jvm(); wasmJs { browser() } }, compose, serialization
    └── src/
        ├── commonMain/
        │   ├── kotlin/bot/nomnomz/dashboard/
        │   │   ├── App.kt                    # root composable: theme + connection/session gate (Destination) + shell
        │   │   ├── core/
        │   │   │   ├── network/              # Ktor client config, auth, ApiResult mapping, hand-written DTOs + facades
        │   │   │   ├── realtime/             # HubSocket (expect/actual transport) + hand-rolled SignalR hub clients
        │   │   │   ├── connection/           # ConnectionProfile, store, mDNS (expect), token vault (expect)
        │   │   │   ├── di/                   # AppGraph — explicit constructor wiring (Koin: owner question pending)
        │   │   │   ├── navigation/           # Destination gate, RouteStore (URL sync), ShellRouteSlug
        │   │   │   └── designsystem/         # shadcn OKLCH tokens/theme + component/ + pattern/ + icon/  (core also holds query/ + i18n/ — see frontend-structure.md §1)
        │   │   └── feature/
        │   │       ├── setup/                # first-run wizard (connect Twitch, connect bot, basics)
        │   │       ├── dashboard/            # home widgets + live chat feed
        │   │       ├── commands/             # command CRUD + pipeline attach
        │   │       ├── pipeline/             # visual pipeline builder
        │   │       ├── community/  moderation/  rewards/  timers/
        │   │       ├── widgets/              # overlay/widget management
        │   │       ├── integrations/         # Spotify/Discord/YouTube/TTS
        │   │       └── settings/             # incl. connection switcher, language
        │   └── composeResources/
        │       ├── values/strings.xml        # en (default)
        │       ├── values-nl/strings.xml     # nl
        │       └── drawable/  font/
        ├── jvmMain/kotlin/.../               # main.kt (window), Ktor CIO engine, Swing dispatcher,
        │                                     #   OS-vault token store, NSD/JmDNS discovery, loopback OAuth
        └── wasmJsMain/kotlin/.../            # main.kt (canvas), Ktor JS engine, sessionStorage token store,
                                              #   no-op discovery, redirect OAuth; resources/index.html
```

**Platform source sets stay thin** — only `actual` implementations of the `expect` seams in §6 (token vault, discovery, OAuth launcher, Ktor engine, main dispatcher). All UI, state-holders, navigation, the query engine (`core/query`), i18n (`core/i18n`), and the client live in `commonMain` (authoritative tree: `frontend-structure.md` §1).

---

## 2. Stack — the locked library set

| Concern | Library | Coordinate (version) | wasmJs note |
|---|---|---|---|
| Language | Kotlin | `org.jetbrains.kotlin.multiplatform` + `.plugin.serialization` + `.plugin.compose` (2.2.21) | first-class |
| UI + targets | Compose Multiplatform | `org.jetbrains.compose` (CMP plugin, 1.9.0) | first-class |
| State collection | Lifecycle-aware `Flow` collection | `org.jetbrains.androidx.lifecycle:lifecycle-runtime-compose:2.9.4` (`lifecycle-viewmodel-compose:2.9.4` is also on the classpath) | ✅ — `collectAsStateWithLifecycle`; the state model is an owner question (§4) |
| DI | **Koin — owner question pending.** Not in the catalogue today | `AppGraph` wires everything by explicit constructor injection | ✅ |
| REST | Ktor client | `io.ktor:ktor-client-core:3.3.0` (+ engines below) | engine per target |
| REST engine (desktop) | Ktor CIO | `io.ktor:ktor-client-cio:3.3.0` (jvmMain) | — |
| REST engine (web) | Ktor JS/Fetch | `io.ktor:ktor-client-js:3.3.0` (wasmJsMain) | ✅ Fetch-backed |
| Content negotiation | Ktor + kotlinx JSON | `io.ktor:ktor-client-content-negotiation:3.3.0`, `io.ktor:ktor-serialization-kotlinx-json:3.3.0` | ✅ |
| Serialization | kotlinx.serialization | `org.jetbrains.kotlinx:kotlinx-serialization-json:1.9.0` | ✅ |
| Date/time | kotlinx-datetime | `org.jetbrains.kotlinx:kotlinx-datetime:0.6.2` | ✅ |
| Realtime (SignalR) | **hand-rolled** over a `HubSocket` expect/actual | jvm: `io.ktor:ktor-client-websockets:3.3.0`; wasmJs: the browser-native `WebSocket` | ✅ one protocol implementation, two thin transports |
| Coroutines | kotlinx-coroutines | `org.jetbrains.kotlinx:kotlinx-coroutines-core:1.10.2`; `-swing` (jvmMain, desktop main dispatcher); `-test` (tests) | ✅ |
| Images | Coil 3 | `io.coil-kt.coil3:coil-compose:3.1.0`, `io.coil-kt.coil3:coil-network-ktor3:3.1.0` | ✅ |
| Browser interop | kotlinx-browser | `org.jetbrains.kotlinx:kotlinx-browser:0.3` (wasmJsMain) | web only |
| Resources / i18n | Compose resources | built into the CMP Gradle plugin (`compose.components.resources`) | ✅ `values-nl/`, async load |
| LAN discovery (native) | JmDNS | `org.jmdns:jmdns:3.6.3` (jvmMain) | no-op on web |
| Code-editor host (desktop) | SwingWebView | `ca.weblite:webview:1.7.0` (jvmMain) — the OS's own web view, no bundled browser engine | n/a |
| Native helper (desktop) | JNA | `net.java.dev.jna:jna:5.19.1` (jvmMain) — points WebView2's user-data folder at the app-data dir | n/a |

> **Why hand-rolled SignalR.** No Kotlin SignalR library has a wasmJs target, and the MS Java client is JVM-only and heavyweight. The hub JSON protocol is small and stable, so one `commonMain` implementation (handshake → `0x1E`-framed invocation/ack/ping) gives **identical desktop+web behavior** — the cleanest parity play (§3.2). Only the raw text socket differs per target (`HubSocket`): Ktor's WebSockets plugin never opens a socket on the wasmJs Fetch engine, so the web actual uses the browser's native `WebSocket`.

---

## 3. The typed shared backend client (`core/network`, `core/realtime`)

The single integration surface. Two halves: **REST** (request/response) and **SignalR** (push). Both consume the **active `ConnectionProfile`** (§6) for base URL + bearer token; both react to a profile switch by re-targeting.

### 3.1 REST

- **Hand-synced DTOs (`core/network/`).** Every DTO is a hand-written `@Serializable` type beside the API that uses it. There is no code generation. The committed snapshot `server/openapi/v1.json` (regenerated by the backend `OpenApiSpecSnapshotTest`) is the contract, and two jvm tests guard it. `ApiContractTest` asserts every typed DTO's serialized field names exist on the matching backend schema; extra backend fields are allowed, a Kotlin field the backend dropped fails. `ApiRouteContractTest` scans the client sources for `api/v1/…` URL literals and asserts each is a route the spec serves. A new typed response DTO gets a line in `ApiContractTest.contracts`.
- **Hand-written facade (`core/network/`).** Per-subsystem typed API interfaces (`AuthApi`, `CommandsApi`, `PipelinesApi`, `ModerationApi`, `RewardsApi`, …) each with a `Rest…Api` implementation over the shared `ApiClient`, returning **`ApiResult<T>`** (single) or **`ApiResult<Page<T>>`** (paginated) — mirroring the backend envelopes:

```kotlin
package bot.nomnomz.dashboard.core.network

// Mirrors the backend StatusResponseDto<T> / PaginatedResponse<T> / RFC-7807 problem details.
sealed interface ApiResult<out T> {
    data class Ok<T>(val value: T) : ApiResult<T>
    data class Failure(val error: ApiError) : ApiResult<Nothing>
}

data class ApiError(
    val status: Int,                 // HTTP status
    val code: String?,               // problem-details "type"/code or backend error code
    val message: String,             // human message (already localized server-side where applicable)
    val traceId: String?,
    val retryAfter: Duration? = null, // parsed Retry-After on 429, consumed by the query-engine retry policy
)

data class Page<T>(val items: List<T>, val page: Int, val pageSize: Int, val total: Long)
```

- **One shared `HttpClient`**, configured in `commonMain` (ContentNegotiation+JSON, default request base URL from the active profile, `Authorization: Bearer <jwt>` via an auth plugin, timeouts, a 401→refresh-once interceptor against the backend session). The **engine** (`CIO` jvm / `Js` wasm) is the only platform piece.
- **Auth refresh.** On 401 the client calls the auth-refresh endpoint once (refresh token from the token vault), retries; a second 401 clears the active token and routes to the setup/connect screen. Matches identity-auth's rotation model.

### 3.2 SignalR (`core/realtime`)

A hand-authored client speaking the **SignalR JSON Hub Protocol over a raw text WebSocket** — WebSockets-only (the backend hubs assume WS; there is no long-polling/SSE fallback). The transport is `HubSocket` (`expect class`: `open(url)`, `send(text)`, `receive(): String?`, `close()`). The jvm actual uses Ktor CIO WebSockets. The wasmJs actual uses the browser-native `WebSocket`. Everything above it is shared `commonMain` code.

- **Connection sequence.** `{ws|wss}://{base}/hubs/{hub}?access_token=<jwt>` → send the handshake frame `{"protocol":"json","version":1,"useStatefulReconnect":true}` terminated by the record separator `0x1E` → await the handshake response (an `error` key aborts the attempt) → then exchange messages. Every message is UTF-8 JSON terminated by `0x1E`; the reader splits on `0x1E`. The token comes from a `tokenProvider` lambda read on **every** (re)connect, never captured once. When an attempt fails to establish (typically an expired JWT), the client calls the injected `refreshToken` lambda before the next retry.
- **Message types handled:** `1` Invocation (server→client hub method), `6` Ping (client sends `{"type":6}` every **15 s**; **60 s** — four ping intervals — with no inbound frame counts as a dead socket and triggers reconnect), `7` Close (surface + reconnect), and the stateful-reconnect pair `8` Ack / `9` Sequence. `2`/`3`/`4`/`5` (stream and completion messages) are unused. Client→server invocations are `type:1` with `target` + `arguments`.
- **Stateful reconnect.** The server runs `WithStatefulReconnect()`. Outbound `JoinChannel`/`LeaveChannel` invocations are numbered and buffered until acked. A reconnect after a prior successful connection sends `Sequence` first and resends only the unacked buffer, so the server's persisted group membership is reused. Inbound invocations are numbered and acked. A resent duplicate (id at or below the highest processed) is dropped, never redelivered. A resume with no confirming frame within **5 s** resets the resume state, and the next attempt is a plain fresh connect with a full group replay.
- **Reconnect/backoff.** Exponential backoff, `1 s · 2ⁿ`, **cap 30 s**, reset once a session establishes; no jitter. Only an explicit `disconnect()` stops the loop.
- **Connection state** is a `StateFlow<HubConnectionState>` (`Connected | Reconnecting | Disconnected`). `Connected` holds only while the handshake is complete. `Reconnecting` covers the first attempt and every retry. `Disconnected` holds only before the first `connect` or after `disconnect()`. The shell's live indicator reads it.

```kotlin
package bot.nomnomz.dashboard.core.realtime

enum class HubConnectionState { Connected, Reconnecting, Disconnected }

class DashboardHubClient {                      // /hubs/dashboard — user JWT
    val events: SharedFlow<HubEvent>            // every server invocation, decoded to a HubEvent
    val connectionState: StateFlow<HubConnectionState>
    val isConnected: Boolean
    fun connect(baseUrl: String, tokenProvider: () -> String?, channelId: String,
                refreshToken: (suspend () -> Boolean)? = null)   // opens, handshakes, invokes JoinChannel
    fun join(channelId: String)                 // add a channel group on the same connection (multi-chat)
    fun leave(channelId: String)
    fun disconnect(); fun dispose()
}

sealed interface HubEvent {                     // ChatMessage, StreamStatusChanged, StreamInfoChanged, AlertTriggered,
                                                // ModAction, CommandExecuted, RewardRedeemed, RedemptionStatusChanged,
                                                // MusicStateChanged, ChannelEvent, PermissionChanged, ObsBridgeStateChanged,
                                                // ObsLiveStateChanged, ConfigChanged, RewardChanged, AutoModQueueChanged,
                                                // Unknown(target, rawArgs)
}
```

- `ConfigChanged(domain, entityId, action)` is the backend's announcement that any operator (or the bot) mutated config. A page subscribes with `events.onConfigChange("commands", …) { reload }` and **refetches**. It never patches state from the payload, because the rendered list is filtered, sorted and paged server-side.
- `AdminHubClient` (`/hubs/admin`) has no channel group and no `JoinChannel` step. The handshake is gated on the `iam:manage` platform grant. It exposes `events: SharedFlow<AdminHubEvent>` and mirrors the same reconnect and resume logic.

Hubs on the server: `DashboardHub` `/hubs/dashboard`, `OverlayHub` `/hubs/overlay`, `OBSRelayHub` `/hubs/obs`, `AdminHub` `/hubs/admin`. This app connects only to `/hubs/dashboard` and `/hubs/admin`; the overlay and OBS hubs serve the overlay pages and the OBS bridge. The token is passed as `?access_token=<jwt>`.

---

## 4. Presentation architecture

**No ViewModels — the `QueryClient` is the server-state container, with state-holders for local state
and Stores for global state** (the owner's decision; detailed in `frontend-data-layer.md` and
`frontend-structure.md` §2). Three state homes, one responsibility each:

- **Server state → query hooks.** Screens call `useQuery(key) { api.… }` / `useMutation { … }`
  (`core/query`), which read/write the **injected `QueryClient`** cache (stale-while-revalidate,
  dedup, push-invalidation, optimistic writes). A hook returns a `Query<T>` the composable renders
  (`isLoading`/`data`/`error`). The QueryClient *is* the view-model for server data.
- **Local/ephemeral state → Compose + state-holders.** Trivial UI state is `remember` /
  `mutableStateOf`; when a screen's logic outgrows the composable, a plain **state-holder** class
  (`feature/<x>/state/`, exposing `StateFlow` + functions — **not** an androidx `ViewModel`) owns it.
- **Global state → Stores.** Long-lived cross-screen state (active connection, session, locale, active
  channel) lives in injected `Store` singletons (`StateFlow`).
- **UDF + DI.** Data flows down as params, events up as lambdas. Wiring is explicit constructor injection (`AppGraph`), no reflection (`wasmJs`-safe). Whether to adopt Koin modules is an owner question (pending). Placement: `frontend-structure.md`.

```kotlin
// A screen reads server state through a hook — no ViewModel.
@Composable
fun CommandsScreen() {
    val commands: Query<List<CommandDto>> = useCommands()          // feature/commands/data
    val mutations: CommandMutations = useCommandMutations()
    when {
        commands.state.isLoading -> Skeleton()
        commands.state.isError   -> ErrorState(commands.state.error)
        else -> CommandList(commands.state.data.orEmpty(), onToggle = mutations::toggle)
    }
}
```

---

## 5. Navigation / routing

Navigation is **state-driven** today: a connection/session gate resolves a `Destination`, and the shell shows one `ShellRoute` at a time. A Navigation Compose `NavHost` with type-safe `@Serializable` routes is an **owner question (pending)**; it is not in the dependency catalogue.

- **Gate (in `App.kt`).** The `Destination` enum is `Splash | Connect | Unreachable | Setup | Shell`. It resolves from a boot flag and the `SessionPhase` (`NotConnected | NeedsSetup | Connected`):
  1. **Boot.** `Splash` holds for at least 1.2 s. In parallel, `connectController.restoreSession()` restores a remembered session, so a returning operator lands on the shell without a new login. The gate lifts only after both finish, so there is no Connect→Shell flash.
  2. **Onboarding probe.** If the phase is still `NotConnected` and the build has a served origin (web is single-origin), the gate pins that origin's profile and calls the anonymous `GET /api/v1/system/status` → `SystemStatus { onboardingComplete, checks }`. `onboardingComplete == false` means no platform app credentials exist yet, so the gate calls `sessionStore.enterSetup(profile)` (phase `NeedsSetup`) and the operator never sees a sign-in affordance before setup. A failed probe falls through to Connect. The probe never depends on the platform bot (that is per-channel work done after login). Native's multi-origin picker has no fixed backend to probe, so it goes to Connect, where the operator enters one.
  3. **Resolve.** `booting` → `Splash`; phase `Connected` → `Shell`; phase `NeedsSetup` → `Setup`; a remembered session whose backend is unreachable → `Unreachable` (retries the restore every 4 s); otherwise → `Connect`.
- **Setup wizard (`feature/setup`).** The wizard is self-describing: it renders from `GET /api/v1/system/setup/wizard` (`SetupWizard` → steps, fields, actions), so a new backend step needs no new client code. All calls are anonymous during the first-run window: `PUT /system/setup/credentials/twitch`, `PUT /system/setup/credentials/{provider}` (spotify, discord, youtube), `POST /system/setup/credentials/twitch/use-shared` (the explicit choice of the shared public Twitch app), `GET /system/setup/bot/oauth-url`, `GET /system/setup/bot/status`, and `POST /system/setup/complete`. The streamer sign-in follows. On web the OAuth redirect tears the wizard down, so `SetupController.finish()` leaves a pending record and `resumePendingSetupFinish` completes it once the session is `Connected`.
- **Route inventory — `ShellNav.pages` / `ShellRoute` is the single home.** The `ShellRoute` enum (`feature/shell/nav/ShellNav.kt`) lists every sidebar page. `ShellNav.pages` gives each one its `NavGroup`, `readFloor`, `manageFloor` and `readActionKey`, in sidebar order. The spec keeps no second route list: read the inventory from those two types, and the group layout from `frontend-ia.md` §3. Two sections exist: the feature groups (Home · Chat · Moderation · Loyalty · Music · Stream · Community · Connect) and the pinned `Setup` area (Roles, Integrations, Settings, …).
- **Shell.** A persistent left nav plus a content area that renders the selected `ShellRoute`. A parameter such as which pipeline or widget is open lives in the page's own state; there is no per-page route object. The platform **Admin** surface is one `ShellRoute.Admin` page with tabs (Tenants, IAM, Audit, Support, Platform defaults, …). It appears only when `SessionUser.isAdmin`.
- **URL sync.** `RouteStore` (`expect class`) mirrors the selected page to the address bar on web as `#/<slug>` and feeds browser Back/Forward back in as `externalChanges`. `ShellRouteSlug` derives each slug from the lower-cased enum name, so a new `ShellRoute` gets a slug for free; an empty or unknown slug lands on Dashboard. On jvm the route stays in memory and nothing is emitted.

---

## 6. Connection / profile model (the direct-connect heart)

The feature that makes one app serve self-host + SaaS + LAN. Five `expect`/`actual` seams; everything else is shared.

```kotlin
package bot.nomnomz.dashboard.core.connection

data class ConnectionProfile(
    val id: String,                 // uuid
    val displayName: String,        // "My self-host", "NomNomz SaaS", discovered name
    val baseUrl: String,            // https://api… or http://192.168.x.x:5080 or window.origin
    val source: ProfileSource,      // Manual | Discovered | ServedOrigin
)
enum class ProfileSource { Manual, Discovered, ServedOrigin }

data class SessionTokens(
    val accessToken: String,
    val refreshToken: String?,      // null on web — refresh rides the backend HttpOnly cookie
    val expiresAt: Long?,           // epoch ms; null = unknown → refresh on 401
)
enum class OAuthFlow { Streamer, Bot }   // maps to the backend `state`: user / channel_bot

interface SessionStore {            // the signed-in identity for the active connection (core/connection)
    val userId: StateFlow<String?>  // Twitch user id from the session; null = signed out
    val chatColor: StateFlow<String?>   // the signed-in user's chat color (default theme subject, §8)
}

interface ConnectionStore {                 // active profile + saved list + token wiring
    val active: StateFlow<ConnectionProfile?>
    val saved: StateFlow<List<ConnectionProfile>>
    suspend fun switchTo(profileId: String) // swaps active → reloads token from vault → reconnects REST+SignalR
    suspend fun add(profile: ConnectionProfile)
    suspend fun remove(profileId: String)
}

expect class TokenVault {                   // per-target secure custody of the JWT/refresh token, keyed by profile
    suspend fun read(profileId: String): SessionTokens?
    suspend fun write(profileId: String, tokens: SessionTokens)
    suspend fun clear(profileId: String)
}

expect class LanDiscovery {                 // mDNS — native only
    fun discovered(): Flow<ConnectionProfile>   // _nomnomz._tcp services on the LAN; web returns emptyFlow()
}

expect class OAuthLauncher {                // start the Twitch OAuth dance, return the resulting session
    suspend fun authorize(baseUrl: String, flow: OAuthFlow): ApiResult<SessionTokens>
}
```

- **Token custody (the `TokenVault` actual)** — matches the backend secret-custody rule (OS-native vault):
  - **Desktop:** OS keychain — Windows **DPAPI**, macOS **Keychain**, Linux **libsecret** (via the platform actual). Refresh + access tokens at rest, per profile.
  - **Web (wasmJs):** the build is served **first-party by its own bot** (single origin), so the short-lived **access token lives in `sessionStorage`** (cleared on tab close) and the refresh token rides the backend session/`HttpOnly` cookie set on callback — the app never persists a long-lived secret in JS. Documented XSS caveat; acceptable for a first-party origin.
- **mDNS (the `LanDiscovery` actual):** desktop browses `_nomnomz._tcp` and surfaces discovered bots as `Discovered` profiles in the switcher (zero-friction LAN onboarding); web returns `emptyFlow()` (no-op). Self-host bots advertise the service (backend concern).
- **Web single-origin:** on first load the wasmJs build synthesizes a `ServedOrigin` profile from `window.location.origin`, marks it active, and **hides the switcher** (no host picker, mDNS no-op). To use another bot's web dashboard you open that bot's URL.
- **OAuth (the `OAuthLauncher` actual):**
  - **Desktop:** RFC-8252 **loopback** — bind a transient listener on an **OS-assigned ephemeral port** on `127.0.0.1`, open the system browser to `{base}/api/v1/auth/twitch/login?client=desktop&redirect=http://127.0.0.1:<port>/cb`. **Backend contract:** for `client=desktop` the backend whitelists any `http://127.0.0.1:<port>/cb` loopback redirect (RFC-8252 §7.3) — separate from the single registered HTTPS callback — and returns the one-time code/JWT there. The listener captures it; exchange → `SessionTokens` → vault. Bot-account auth reuses the flow with `OAuthFlow.Bot`.
  - **Web:** standard same-origin redirect to the backend login; the backend completes the dance and returns the session to the served origin.
- **Switching** (`switchTo`) atomically: set active profile → load its tokens from the vault → tear down the current REST client base + all hub connections → **`queryClient.clear()`** (drop cached server state) → re-point to the new base → reconnect. Surfaced as a profile-menu action (native only).
- **Web `ConnectionStore`:** single-origin — `saved` holds only the served-origin profile and `active` is always it; `add`/`remove`/`switchTo` are **no-ops** (switcher hidden). The interface is common; only the native impl is multi-origin.

---

## 7. i18n

- **Compose Multiplatform resources** (`Res`, `stringResource`) — first-party, Wasm-supported; **not** moko. `composeResources/values/strings.xml` (en) + `values-nl/strings.xml` (nl). No user-facing string is hardcoded — every label/format goes through `stringResource(Res.string.key)`; keys are dotted by feature (`commands.add.title`).
- **Runtime locale switch** (Settings → Language) drives a **Compose environment / locale override provided via composition** (not `Locale.setDefault`, which won't recompose on web) so the change re-renders without restart on both desktop and web. Selected locale is persisted in app prefs.
- **Async load caveat (web):** resources resolve asynchronously on wasmJs — guard first-frame `painterResource`/string reads so the web build never flashes empty content the desktop build wouldn't.

---

## 8. Design system (`core/designsystem`)

Fully specified in `frontend-design-system.md` (the style guide). In brief:

- **shadcn/ui (new-york) is the source of truth**, ported 1:1 to Compose — a closed **OKLCH** token
  contract, a closed component catalogue (variants-as-data), each component on the most-correct
  primitive (Material3-wrapped or Compose Foundation, correctness-first). Figma is **not** canonical.
- **Neutral base + a dynamic accent derived from the *current theme subject's* Twitch chat color** —
  you by default, the viewed broadcaster/viewer on their page — applied subtly app-wide (light + dark,
  crossfaded) via a deterministic OKLCH function (`frontend-design-system.md` §2–§3).
- A single `NomNomzTheme { }` provides `LocalTokens` (+ spacing/typography); screens never hardcode a
  hex or `dp` — a detekt linter enforces it. Icons come from the designer's pack (`IconKey`/`IconSet`).

---

## 9. Testing — prove behavior (per the project testing standard)

Surface/smoke tests are void; each test must fail if the behavior breaks.

- **Query hooks + the QueryClient** — drive the engine and assert the **resulting `QueryState` sequence** (Pending → Success with the right data *shape*, or → the right `ApiError`) against a fake API: stale-while-revalidate, dedup, retry, optimistic rollback, `gcTime` eviction (`frontend-data-layer.md` §10). Assert the data shape (fields/invariants), not "non-null".
- **REST facade** — run against a Ktor `MockEngine`: assert the request (method, path, `Authorization` header, query/body) **and** that envelopes map correctly to `ApiResult.Ok`/`Failure` (including a 401→refresh→retry path that actually re-issues with the new token).
- **SignalR client** — the highest-risk net-new code gets a protocol round-trip test against a fake WebSocket: assert the handshake frame bytes (incl. the `0x1E` terminator), that an inbound `type:1` invocation surfaces on the correct typed `Flow` with the right payload, that a `type:6` ping is answered, and that a drop triggers backoff + group re-join.
- **Navigation gate** — assert the gate routes to Connect / Setup / Main for each of (no profile) / (profile, no streamer) / (configured).
- **Connection switch** — assert `switchTo` reloads the right token and that the client/base + hub targets actually re-point (observed via the mock engine + fake hub).

---

## 10. Dependencies (the coordinate set)

| Dependency | Party | Use |
|---|---|---|
| `org.jetbrains.compose` (Gradle plugin, 1.9.0) + `org.jetbrains.kotlin.plugin.compose` | 3rd (Apache-2.0) | Compose Multiplatform UI + `compose.components.resources`. |
| `org.jetbrains.androidx.lifecycle:lifecycle-runtime-compose:2.9.4` (+ `lifecycle-viewmodel-compose:2.9.4`) | 3rd (Apache-2.0) | `collectAsStateWithLifecycle`. The state model is an owner question (§4). |
| `io.insert-koin:koin-*` | 3rd (Apache-2.0) | **Owner question pending — not in the catalogue.** DI is explicit constructor wiring in `AppGraph`. |
| `io.ktor:ktor-client-core:3.3.0` (+ `cio` jvm, `js` wasm, `content-negotiation`, `websockets` jvm transport) | 3rd (Apache-2.0) | REST + WebSocket transport. |
| `io.ktor:ktor-serialization-kotlinx-json:3.3.0` + `kotlinx-serialization-json:1.9.0` | 3rd (Apache-2.0) | JSON. |
| `org.jetbrains.kotlinx:kotlinx-coroutines-core:1.10.2` (+ `-swing` jvmMain, `-test`) | 3rd (Apache-2.0) | Coroutines; desktop main dispatcher (jvmMain). |
| `org.jetbrains.kotlinx:kotlinx-datetime:0.6.2` | 3rd (Apache-2.0) | Date/time. |
| `org.jetbrains.kotlinx:kotlinx-browser:0.3` | 3rd (Apache-2.0) | Browser interop (wasmJsMain). |
| `io.coil-kt.coil3:coil-compose:3.1.0` + `coil-network-ktor3:3.1.0` | 3rd (Apache-2.0) | Image loading. |
| `org.jmdns:jmdns:3.6.3` | 3rd (Apache-2.0) | mDNS LAN discovery (jvmMain). |
| `ca.weblite:webview:1.7.0` | 3rd (MIT) | SwingWebView: hosts the code-editor page in the OS's own web view (jvmMain). |
| `net.java.dev.jna:jna:5.19.1` | 3rd (Apache-2.0/LGPL) | One kernel32 call for WebView2's user-data folder (jvmMain). |

**Explicitly NOT used:** moko-resources (legacy vs first-party `Res`); MS `com.microsoft.signalr` Java client and SignalRKore (JVM/native only, no Wasm); OpenAPI codegen (DTOs are hand-synced, §3.1); Voyager/Appyx (not the JetBrains direction); any MVI lib at the foundation (YAGNI). React/RN (removed; Stoney dislikes React).

---

## 11. Decisions (resolved)

All settled and binding:
- **Desktop + web (wasmJs) are the identical full app** from one `commonMain`; wasmJs parity constrains every choice. Mobile targets: owner question (pending).
- **Navigation:** state-driven `Destination` gate + `ShellRoute` shell + `RouteStore` URL sync today (§5). Navigation Compose / NavHost: owner question (pending).
- **State model** (no ViewModels / `QueryClient` / Stores, §4): owner question (pending). UDF and explicit constructor wiring, no Wasm reflection, hold today.
- **DI:** explicit constructor wiring in `AppGraph`. Koin: owner question (pending).
- **Ktor 3.3 REST with hand-synced DTOs** wrapped per subsystem, guarded by `ApiContractTest` (field names) and `ApiRouteContractTest` (routes) against the committed `server/openapi/v1.json` snapshot.
- **Hand-rolled SignalR JSON-protocol in `commonMain`** (one protocol implementation, WS-only, stateful reconnect) over a `HubSocket` expect/actual: Ktor WebSockets on jvm, the browser-native `WebSocket` on wasmJs.
- **Token custody** (§6: native OS vault, web `sessionStorage` + backend session): owner question (pending).
- **OAuth:** desktop RFC-8252 loopback; web same-origin redirect.
- **i18n:** first-party Compose resources, `en`/`nl`, runtime locale via Compose environment override.
- **Design:** shadcn/ui (new-york) ported 1:1 (`frontend-design-system.md`) — OKLCH token contract, neutral base + dynamic chat-color accent, correctness-first component bases; shadcn (not Figma) is the source of truth.
- **One `:composeApp` module** under `app/`, feature packages in `commonMain`, thin platform source sets.

---

<!-- merged-from: design/spec/frontend-ia.md | last change 2026-10-28 -->

# Frontend — Information Architecture & Shell

**Status:** Implementable. Build the dashboard shell from this directly. Sections 3 to 16 come from the
approved restructure paper `ui-restructure-research-2026-10-11.md` (owner clearance 2026-10-11). The
placement ledger `ui-placement-ledger-2026-10-11.md` and the wireframes `ui-page-drawings-2026-10-11.md`
back it.
**Subsystem:** The navigation *semantics* of the KMP + Compose dashboard: the groups, pages and tabs, the
floors, the pins, the Deck, the profile menu, the Settings surface and the unlockable platform **Admin**
area. This is the fourth frontend sibling: `frontend.md` (the typed client + nav mechanics),
`frontend-structure.md` (file placement), `frontend-design-system.md` (style). **Single-home rule:** the
`Route` sealed interface itself lives in `frontend.md` section 5. This spec names pages and tabs. The slice
S-IA-ROUTES defines the routes.

## Grounding & locked decisions (binding)

- **One app, two planes of navigation.** The same KMP client serves both the per-channel **management
  dashboard** (Plane B) and — only when the connected principal holds a platform-IAM role — the
  cross-tenant **Admin** area (Plane C). One codebase, one design system, one query engine; the Admin
  area is a gated graph, not a second app. (Owner decision.)
- **Feature/Setup split, first-class pages.** Every backend-rich feature gets its own page; the sidebar
  groups them into labelled sections split into **daily-driver FEATURE workspaces** (the top, scrolling) and a
  pinned **SETUP** owner area (the bottom — configure-once). No feature is buried as an unlabeled tab inside
  another; **feature pages carry NO wire-up controls** — provider/credential setup lives in SETUP. (Owner decision.)
- **One shell, three rungs — role-gated, never role-forked.** The streamer, a delegated Mod/LeadModerator/Editor,
  and a role-less viewer all use the **same** shell; the resolved rung just selects the page set and which
  controls are live. A non-null `ManagementRole` (Plane B) gets the management rungs (nav items + actions
  show/hide/disable per role, §7); a **null** management role is the **PARTICIPANT rung (Rung 0)** — a real,
  non-empty viewer surface gated by Plane-A community standing (§3a), never a dead-end. There is no separate
  "managing someone else's channel" UI and no separate viewer app.
- **Sidebar = what you manage; profile menu = who you are + which backend + app prefs.** The sidebar is
  channel-scoped feature workspaces; the profile block holds identity, the connection switcher, My data, theme,
  language, and the Admin switch.
- **Plane A standing gates the participant rung; it never renders a management dashboard.** Community standing
  (`Everyone`…`Broadcaster`) decides the participant page set and viewer-facing actions only. The roles
  vocabulary is `roles-permissions.md` (canonical).

---

## 1. The three planes → three nav surfaces

| Plane | Vocabulary (`roles-permissions.md`) | Nav surface | Who |
|---|---|---|---|
| **A — Community** | `CommunityStanding`: `Everyone` `Subscriber` `Vip` `Artist` `Moderator` (sub tier = separate `SubTier` column, not enum values) | **none** (gates only) | viewers — read-only standing inferred from Twitch |
| **B — Management** | `ManagementRole`: `Moderator`(10) `LeadModerator`(20) `Editor`(30) `Broadcaster`(40) | **Main shell** (§2–§5) | the streamer + anyone they delegate a `ManagementRole` (or an active `PermitGrant`, or a Plane-C `tenant:access`) |
| **C — Platform IAM** | `IamRole`: `platform-super-admin` `platform-iam-admin` `platform-analyst` | **Admin area** (§6) | NoMercy Labs staff / service principals (SaaS only; self-host = `OwnerIsFullIamService` no-op) |

**Entry resolution (in the shell, after the `frontend.md` §5 connection/auth gate):**
1. The signed-in principal's **Plane-B `ManagementRole`** for the active channel decides which shell pages
   and actions are visible (§7). A SaaS admin with `tenant:access` enters a channel shell at an effective
   `Broadcaster` floor via break-glass (audited, §6).
2. If the principal additionally holds **any Plane-C `IamRole`**, the profile menu shows **"Switch to Admin"**
   (§4) which routes to the Admin graph (§6). Absent a Plane-C role the item does not render.

---

## 2. Shell layout

The main shell is one persistent frame around the content `NavHost` (`frontend.md` §5):

```
┌──────────────┬───────────────────────────────────────────────┐
│  Sidebar     │  Top bar: page title · active-channel chip ·   │
│  (grouped,   │           HubState dot · Ctrl+K search (3.6)  │
│  collapsible)├───────────────────────────────────────────────┤
│              │                                                │
│  §3 groups   │            content NavHost (the page)          │
│              │                                                │
│              │                                                │
│ ─ profile ── │                                                │
│  block (§4)  │                                                │
└──────────────┴───────────────────────────────────────────────┘
```

- **Sidebar** — grouped sections (§3), each a label + its items; collapsible to an icon rail (state persisted
  in app prefs). Built from the design-system primitives; icons from the `IconKey` pack (`frontend-design-system.md`).
- **Top bar** — current page title, the **active-channel chip**, the SignalR `HubState` indicator dot
  (`frontend.md` §3.2), and the Ctrl+K search (section 3.6). The chip is the **channel switcher**: it lists every
  channel the user can reach on this server (their own channels and the channels they moderate) and enters a
  moderated channel. Ctrl+K offers the same list.
- **Profile block** — pinned bottom-of-sidebar (`NavUser` pattern): avatar + name + role badge; opens the
  profile menu (§4).
- **Web vs native:** identical layout. The channel switcher works on both. The **connection switcher** (which
  server) and the Admin switch obey the `frontend.md` §6 rules: the connection switcher is native only, because
  web is single-origin.

---

## 3. Sidebar groups, pages and tabs (management rungs)

This section replaces the S072 group list (Home, Chat, Moderation, Loyalty, Music, Stream, Community,
Connect, Setup). The source is `ui-restructure-research-2026-10-11.md` sections 3 and 11. The placement
ledger `ui-placement-ledger-2026-10-11.md` gives the place of every feature. The wireframes are in
`ui-page-drawings-2026-10-11.md`.

This spec names pages and tabs. It does not name routes. The slice S-IA-ROUTES defines the route and the
address `#/c/<login>/<page>[/<tab>]` (section 13). The `Route` interface stays in `frontend.md` section 5.

### 3.1 The rule that places every feature

Each feature goes to the group of the job the user does when they need it.

- **Live**: things you use while the stream runs, with chat open.
- **Build**: things you make once. The bot then runs them by itself.
- **People**: everything about a person in your chat: who they are, what they did, what they may do.
- **Loyalty**: what viewers earn and spend.
- **Music & Voice**: what plays and what speaks.
- **Connect**: other services that send things in or receive things out.
- **Setup**: things you set once for the whole channel.

A tie goes to the job that happens most often. Example: the OBS scene switch happens on every stream, so
OBS control is in Live. The OBS connection happens once, so it is in Setup, Integrations.

### 3.2 Floors

"Read" is the lowest role that sees the page. "Manage" is the lowest role that changes it. The names are
the role names the user sees. Users never see numbered permission levels.

Floors are defaults, not the effective gate. Section 7 explains the effective gate.

Owner decisions that set floors (2026-10-11, verbatim):

- "moderators get granted the permission to manage stream and channel behaviors"
  Arc's reading: every page that shapes how the stream and the channel behave has a Moderator manage
  floor: Live (Stream, OBS, VTube Studio, editing the Deck), Build (all of it), Loyalty, and Music & Voice
  (the TTS Provider tab stays Editor). Setup, Connect, and People (Rules, role assignment) keep the floors
  in the tables below. A broadcaster can still raise any action for their channel (`ChannelActionOverride`,
  `ActionDefinitionSeeder.cs:131-132`).
- "we will leave the risky items to the channel manager and up"
  Arc's reading: the channel manager is the Editor role. Content labels, branded content, ads and raids
  stay at Editor. In the server these are `channel:ccl`, `channel:brandedcontent`, `live-ops:ads` and
  `live-ops:raids`. The Deck raid and ad buttons need Editor.

### 3.3 The groups

#### Home (no group header)

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Home | Streamer: Prep (offline) and Live (on air); Moderator: Mod home; Viewer: My channels | Everyone | per card | One page, shaped by role and by stream state (section 10.3). |

#### Live

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Chat | One channel (Shield mode toggle in header); All my channels | Moderator | Moderator | "All my channels" was Multi-Chat. The Shield mode toggle sits in the header (owner 2026-09-08: "chat also needs a shield mode toggle for direct access."). Platform chips filter Twitch, Kick, YouTube and X. |
| Deck | Grid; Edit | Moderator | Moderator (each button has its own floor) | New page. Section 9. |
| Stream | Info & presets; Interactions; Schedule | Moderator | Moderator (content labels, branded content, ads, raids: Editor) | Info & presets: title, category, tags, per platform, with "All platforms". Interactions: polls, predictions, raids, ads, markers, clips, goals, hype train, charity, Guest Star. Schedule was its own page. |
| OBS | Live control; Advanced | Moderator | Moderator | Scenes, sources, recording, replay. The connection moves to Integrations. Without a connection, the page shows the connect step inline. |
| VTube Studio | Hotkeys; Expressions | Moderator | Moderator | The same inline-connect pattern. |
| Analytics | Stream; Chat; Growth | Moderator | read-only | |

#### Build

One place to make a command, an overlay or an action. This answers the owner ask of 2026-09-08 (section 8).

| Page | Tabs or modes | Read | Manage | Notes |
|---|---|---|---|---|
| Commands | Custom; Built-in | Moderator | Moderator | Built-in: the 36 built-in commands, each with its own floor. |
| Event Responses | by event type | Moderator | Moderator | Absorbs Alerts (Alerts absorbed). One page answers every stream event: follow, sub, raid, cheer, reward, donation. The ledger lists the event groups. |
| Triggers & Timers | Chat triggers; Voice triggers; Timers | Moderator | Moderator | Three small pages become three tabs. |
| Pipelines | List; Editor | Moderator | Moderator | |
| Scripts | the editor itself (no list page) | Moderator | Moderator | Opens straight into the code editor. The file list and the test helpers are inside it (owner 2026-09-08). The Outbound hosts panel in the editor lists the hosts a script may call (Editor). The server already lets a Moderator write scripts (`ActionDefinitionSeeder.cs:174-179`). |
| Overlays | Gallery; My overlays | Moderator | Moderator | Was Widgets. The 23 overlay kinds. Each overlay shows its OBS URL and a test button. |
| Library | Sounds; Files; Random responses; Quotes | Moderator | Moderator | Sounds was Sound Clips. Files was Assets. Random responses was Pick Lists. Every picker in Build can upload inline. |
| Gallery | Templates; Bundles; Import | Moderator | Moderator | Bundles moves here from Setup. Every create flow also offers "Start from a template". Import brings in legacy bot data and StreamElements; the StreamElements import is also a first-run step. |

#### People

One page (slice S-USER-HUB, built by S-IA-PEOPLE). The tabs are the old Community, Moderation and Roles pages.

| Tab | Read | Manage | Notes |
|---|---|---|---|
| Overview | Moderator | read-only | Standing of the chat, actions needed, active holds, mass-ban batches. |
| Queue | Moderator | Moderator | One queue for held messages, reports, appeals and unban requests. |
| Viewers | Moderator | Moderator | Was Community. The viewer card: identity on every linked platform, history, notes, points, roles, per-user settings (owner 2026-09-08). |
| History | Moderator | read-only | Every moderation action: by whom, on which platform. |
| Rules | Moderator | Lead Moderator | AutoMod, blocked terms, spam defense, mass-ban settings and opt-in. Spam policy and Twitch AutoMod levels stay Broadcaster. |
| Roles (with Individual permissions) | Moderator | Broadcaster (assigning Moderator and VIP is Broadcaster) | Moved from Setup. "Individual permissions" are the per-user overrides. |

#### Loyalty

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Channel Points | Rewards; Redemptions | Moderator | Moderator | Was Rewards. |
| Economy | Currency; Store; Savings jars; Leaderboards | Moderator | Moderator | |
| Games | Games; Live sessions | Moderator | Moderator | A game start is also a Deck button. |
| Giveaways | Active; History | Moderator | Moderator | |

#### Music & Voice

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Music | Now playing; Song requests; Settings | Moderator | Moderator | Song requests was its own page. |
| TTS | Live; Voices; Rules; Provider | Moderator | Moderator (Provider tab: Editor) | Owner 2026-09-08: "the tts page needs to have tabs because there is too much on one page, properly split by type." |
| Media Share | Queue; Settings | Moderator | Moderator | |

#### Connect

| Page | Sections | Read | Manage | Notes |
|---|---|---|---|---|
| Discord | - | Moderator | Lead Moderator | The label "Super Mod" is wrong. Use "Lead Moderator". |
| Webhooks | - | Broadcaster | Broadcaster | Generic webhooks only. Ko-fi moves to Supporters. |
| Custom Events | - | Moderator | Moderator | |
| Supporters | - | Moderator | Broadcaster | Owns Ko-fi and the other supporter feeds. |
| Federation | - | Broadcaster | Broadcaster | A peer opens its peer detail. |
| API & devices | API tokens; Stream Deck pairing; device codes | Editor | Broadcaster | Was Automation. |

#### Setup (pinned to the bottom, collapsed)

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| Integrations | - | Broadcaster | Broadcaster | The one home of every credential: Twitch app credentials (3 places become 1), the bot account, Spotify, OBS, VTube Studio, Discord, YouTube, Kick, the TTS providers. |
| Features | - | Broadcaster | Broadcaster | Per-channel feature toggles. |
| Settings | General; Language & fonts; Notifications; Bot behavior; Privacy; Danger zone | Moderator | Broadcaster | Billing is a seventh tab in saas mode only. `saas` mode is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. |

#### Outside the sidebar

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| My data | - | Everyone | Everyone | In the profile menu. Every viewer owns their data. |
| Admin | 23 tabs unchanged; entering swaps the whole chrome | Platform admin | Platform admin | In the profile menu and in Ctrl+K, for platform admins only. Section 6. |

#### Viewer shell (kept separate from the operator shell)

| Page | Tabs | Read | Manage | Notes |
|---|---|---|---|---|
| My channels | cards, one per channel | Everyone | - | |
| Now playing | per channel | Everyone | - | |
| Leaderboards | per channel | Everyone | - | |
| Points and store | per channel | Everyone | - | |
| Games | per channel | Everyone | - | The first game in a channel shows the consent prompt. |
| Me | TTS voice, pronouns, linked accounts, my standing; My data also in the profile menu | Everyone | - | |

### 3.4 Counts

- The broadcaster sees 29 sidebar rows: Home 1, Live 6, Build 8, People 1 (its 6 tabs are not rows),
  Loyalty 4, Music & Voice 3, Connect 6. Setup adds 3 rows when expanded. The most is 32, instead of 45 plus Admin.
- 11 old pages become tabs: Multi-Chat, Schedule, Alerts, Chat Triggers, Voice Triggers, Timers, Sound
  Clips, Assets, Pick Lists, Quotes, Song Requests.
- My Data and Admin leave the sidebar. Bundles joins Gallery. The 4 Moderation routes and Community
  become People tabs. Roles joins People.
- 2 pages are new: Deck and Gallery. Library replaces 4 pages.

### 3.5 Pins

Each role gets 8 default pins at the top of the sidebar. The user can change them. The choice is stored on
the account, so it follows the user to every device. Pins start from these defaults. The restructure does
not carry old saved pins over (section 13).

| Role | Default pins |
|---|---|
| Broadcaster | Home, Chat, Deck, Commands, Event Responses, Overlays, People, Music |
| Moderator | Home, Chat, People: Queue, People: Viewers, People: History, Music: Song requests, TTS, Deck |
| Lead Moderator | The Moderator pins, with People: Rules in place of TTS |
| Editor | Home, Commands, Event Responses, Triggers & Timers, Overlays, Pipelines, Library, Chat |

### 3.6 Search (Ctrl+K)

One palette indexes:

- every page and every tab;
- every Deck button (run it from the palette);
- every command, overlay, pipeline and script, by name;
- every viewer, by name, on every platform;
- every channel the user can reach (switch channel);
- the Admin pages, for platform admins.

The palette respects floors. It never lists what the user cannot open.


## 3a. The participant rung (Rung 0)

Section 3.3 (Viewer shell) names the viewer pages of the restructure: My channels, Now playing, Leaderboards,
Points and store, Games, Me. Section 10.4 gives the rules.

A **null** `ManagementRole` is not a dead-end: the same shell renders the **participant surface**, gated by
Plane-A `CommunityStanding` rather than a management role (`ParticipantNav`). The base surface floors at
`Everyone` (every signed-in viewer sees it); a sub/VIP unlocks MORE within it. The page set below is the
**target**. `ParticipantNav.pages` ships six entries today: **My Channel**, **Now Playing**, **Leaderboards**,
**Points & Store**, **Games**, **Me** (all floor `Everyone`). **My Standing** and **My Data** are TARGET pages
and do not ship yet; `Me` ships pronouns, activity summary and participation footprint, while its own-TTS-voice
and linked-platforms sections are TARGET. The page set:

| Participant page | Floor | Purpose |
|---|---|---|
| **My Channel** | Everyone | the caller's own profile/standing/activity + the channel's public summary |
| **Now Playing** | Everyone | live now-playing + queue; submit a song request (`music:request:submit`) |
| **Leaderboards** | Everyone | the channel's leaderboards (read) + the caller's own opt-in/opt-out toggle |
| **Points & Store** | Everyone | the caller's balance, the catalog (read + purchase), community jars, points transfers |
| **Games** | Everyone | the channel's games: read, play, and the caller's own play history |
| **Me** | Everyone | the caller's own data: pronouns, activity summary, participation footprint (shipped); **own TTS voice** (`tts.md` per-viewer voice) and **linked platforms** (`UserIdentity` rows — link/unlink Twitch/Kick/YouTube/X, `platform-identity.md`) are TARGET |
| **My Standing** (TARGET) | Everyone | the caller's `CommunityStanding` on this channel (name only, never a level number), active permits, ban/timeout state across the channels they participate in |
| **My Data** (TARGET) | Everyone | `MyData` — GDPR export / erasure request, consent records (`gdpr-crypto.md`); the shipped route sits in Setup today and is re-homed here (D4 — a viewer right, not a Moderator-floor page) |

On SaaS a viewer signs in **free** and this rung spans every channel on the instance they participate in (D4); on
self-host it is the same surface for the operator's own viewers.

Progressive unlocks (a sub-only lane, sub leaderboards, higher pending limits) are decided **on the page**
from the caller's standing — never by hiding the whole page.

**Effective-level surfacing (broadcaster-lowered pages).** The participant rung is the default for a caller
who holds **no** management-page capability — out of the box a VIP clears only Quotes (`quotes:read`/`quotes:write`
seed at `Vip`) and a sub clears no management page (every other §3 default floors at `Moderator`), so nothing
else leaks. When the broadcaster **lowers** a management page's action to a level the caller's standing clears
(e.g. drops `timers:read` to `Vip` — it seeds with a `Vip` floor), that caller now holds that page's read capability, so the page **surfaces to
them** and its read works — the lowering has a visible effect. The rung fork is therefore on the caller's **effective held-capabilities**, not on holding a
`ManagementRole`: the shell renders the management rung when the caller can reach **≥1** management page
(showing exactly the pages they hold), else the participant rung. A caller with a real `ManagementRole`
(Moderator+/Editor/Broadcaster) is unchanged — they hold every page at/below their level, exactly as today.

---

## 4. Profile menu

Opened from the profile block. Contents, top to bottom:

- **Identity** — avatar, display name, the active channel and the caller's role badge.
- **Connection switcher** — *native only*; the saved-connections list (mDNS-discovered + manual), switching
  via `ConnectionStore.switchTo` (`frontend.md` §6). **Hidden on web** (single-origin).
- **My data** — the GDPR export and erasure page. Floor: Everyone.
- **Linked accounts** — link and unlink Twitch, Kick, YouTube and X.
- **Switch to Admin** — *only if the principal holds any Plane-C `IamRole`*; routes to the Admin graph (§6).
- **Theme** — Light / Dark / System (the dynamic chat-color accent still derives per `frontend-design-system.md`
  §8; this toggles only the light/dark base).
- **Language** — runtime switch (`frontend.md` §7). The same control also appears in onboarding.
- **Exit impersonation** — *only while an admin impersonates a user*; the only control that shows the admin
  identity during impersonation.
- **Log out** — clears the active-connection token (`TokenVault.clear`) and returns to the Connect/Setup gate.
- **Sign out on all devices** — ends every session of the user, on every device.

The newer plan wins over the S080 profile menu contents (conflict table, section 14).

---

## 5. Settings

`Settings` is a tabbed page in Setup. Read floor: Moderator. Manage floor: Broadcaster.

| Tab | Contents |
|---|---|
| General | Channel basics: command prefix, default language, timezone (`onboarding-setup.md`). |
| Language & fonts | The interface language and the font for each language (owner 2026-09-08: "the ui should have a font for each language..."). |
| Notifications | Notification choices for the signed-in user. |
| Bot behavior | How the bot speaks and acts. The bot uses one voice per channel. |
| Privacy | Privacy and data choices for the channel. |
| Danger zone | Disconnect the bot, replay events, delete and restore the channel. |
| Billing | A seventh tab, in saas mode only. `saas` mode is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. |

Proposal, not settled: the paper names the six tabs but does not list the controls of each tab. The old
tabs (Bot basics, Bot Account, Appearance, Account, Billing, Danger zone) map to the new tabs as the
S-IA-SETUP slice decides. The bot account connection moves to Integrations (Bot account).

Integrations is the one home of every credential (`integrations-oauth.md`). It is a Setup page, not a
Settings tab. Roles moved to People (section 3.3).

---

## 6. Admin area (Plane C)

A nested graph reached via profile-menu **Switch to Admin**, gated on a Plane-C `IamRole`. Backed by
`AdminHub` (`/hubs/admin`) and the platform-IAM endpoints (`roles-permissions.md` §3.7, `stream-admin.md` §3.2).
It is **not** in the channel sidebar; entering it swaps the shell to the admin chrome (a distinct nav set) and
back via "Exit Admin". Pages:

| Admin page | Route | Min `IamRole` | Purpose |
|---|---|---|---|
| **Tenants** | `Admin` (root) | `platform-analyst` (read) | list/search channels (tenants), status, plan, health |
| **Tenant detail** | `AdminTenant(tenantId)` | `platform-super-admin` to act | suspend/resume; **break-glass access** into the channel shell (writes `IamAuditLog` with justification, `IPlatformIamService.AuthorizePlatformAsync`) |
| **Feature flags** | `AdminFeatureFlags` | `platform-super-admin` | staged-rollout flags (`FeatureFlagAdministeredEvent`) |
| **Billing** | `AdminBilling` | `platform-super-admin` | platform billing/metering view (`monetization-billing.md`) |
| **IAM — principals** | `AdminIamPrincipals` | `platform-iam-admin` | employee/service principals; `CreatePrincipalAsync` |
| **IAM — roles** | `AdminIamRoles` | `platform-iam-admin` | role/permission assignment |
| **Audit log** | `AdminAuditLog` | `platform-iam-admin` (`audit:read`) | the `IamAuditLog` stream (every privileged action, incl. break-glass) |
| **Platform analytics** | `AdminAnalytics` | `platform-analyst` | cross-tenant metrics (`platform:analytics:read`) |

Every admin mutation flows through `IPlatformIamService.AuthorizePlatformAsync` (authorize **and** audit in
one call — no decision un-audited). Self-host builds never reach this graph (the no-op IAM adapter denies the
Plane-C gate, so "Switch to Admin" never appears).

---

## 7. Role-gated visibility (Plane B)

One rule, applied everywhere: **resolve the caller's effective access once per active channel; gate nav and
actions off the capabilities it grants — not off the raw `ManagementRole` alone.** The resolver folds the
three planes (community standing, management role, permits) AND the broadcaster's per-action overrides into
one answer, so a lowered action reaches the UI. Mechanics:

- **Effective, not default.** Every page/action floor in §3 is a **default**. The binding gate is the
  action's **effective** required level = `clamp(override ?? default, floor, Broadcaster)`
  (`roles-permissions.md` §4). A caller "holds" a page/action when their resolved level clears its effective
  level OR they hold a direct permit for it. Out of the box (no override) the defaults ARE the effective
  levels, so behaviour is identical to a pure `ManagementRole` gate until a broadcaster lowers something.
- **Page visibility** — a sidebar item renders only if the caller **holds** that page (its read capability,
  effective). A `Moderator` sees the full shell except the Broadcaster-floored Setup pages (Integrations,
  Features) and the Broadcaster-only Settings tabs; a `Moderator` SEES Discord (read floor Moderator)
  but cannot mutate it (manage floor LeadModerator). A role-less VIP normally holds **no** management page (→
  participant rung, §3a); if the broadcaster lowers a page's action to the VIP's standing, that page — and
  only that page — surfaces to them.
- **Action gating** — within a visible page, mutating controls are **disabled with a reason tooltip** (not
  hidden) when the caller does not hold that action's **effective** manage capability — so a Mod browsing
  Commands sees the list but the "New command" button is disabled ("Requires Editor"). A page may carry
  **several action keys at different floors**: e.g. Quotes gates add/edit on `quotes:write` (Vip by
  default) but delete on `quotes:delete` (Moderator, a moderation-grade floor), so a VIP who adds quotes
  still cannot delete. Visibility-hide for
  *pages*, disable-with-reason for *actions* — consistent, never silent.
- **Source of truth** — the gate reads the caller's **resolved held-capability set** for the active channel
  from the unfloored `/effective/me` self-introspection (the same envelope that already carries the caller's
  `effectiveLevel` and permit capabilities). It lists the action keys the caller clears **after** overrides,
  so the frontend never has to fetch — nor is it allowed to, that matrix is `roles:read`/Moderator+ — the
  channel-wide override table to gate a participant. The backend re-checks every write (the frontend gate is
  UX, never the security boundary — `roles-permissions.md` enforces server-side).
- **Break-glass admins** — a Plane-C principal who entered via `tenant:access` operates at an effective
  `Broadcaster` floor; the active-channel chip shows a "platform access" marker so the context is never
  ambiguous.

---

## 8. Owner decisions that bind this layout (verbatim)

Each sentence below is binding input. Each is on disk in `ui-restructure-research-2026-10-11.md` section 2.

- 2026-09-08: "there should be a beter organization in navigating, in the sense that all stream features and behaviors are in one place, administative features for the bots behavior from a users perspecitve close together and so on. i currently feel that there is too much juggeling required to find features related to getitng a new command working or adding a custom overlay with special actions and so on."
- 2026-09-08: "chat also needs a shield mode toggle for direct access."
- 2026-09-08: "the tts page needs to have tabs because there is too much on one page, properly split by type."
- 2026-09-08: "the main code script edit page should not exist, this should directly be the code editor with the testing helpers inside the editor..."
- 2026-10-10: "EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states".
- 2026-06-23: "Use the same terminology as twitch does please so lead moderator and not super moderator."
- 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors".
- 2026-10-11: "we will leave the risky items to the channel manager and up".
- 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code".
- 2026-10-11, clearance for S-IA-SPEC: "if you are sure that this matches human psychology for dashboards then you have my clearance to execute".
  Arc's reading: the layout passed the check in `ui-page-drawings-2026-10-11.md` section 10, after three
  fixes to Home Live. The plan runs. Nothing is pushed until the owner is happy with how it runs.

Settled rules this spec keeps:

- One shell, gated by role. Never a separate app per role.
- Hide a page when the user is below its read floor. Disable an action, with the reason, when the user is
  below its manage floor.
- Feature pages carry no connection (wire-up) controls. Integrations owns connections.
- The profile menu holds identity, theme, language, My data and the switch into Admin.
- Persona order: streamer first, then a moderator of many channels, then the viewer.
- Users see role names, never numbers.
- A consequence is shown before saving (blast radius).

## 9. The Deck: everything on stream, one tap away

The owner asked that everything is "right in front of you when you need it the most or when you want to
create some shenanigans on stream with all of its features". The Deck is a new page in Live.

### 9.1 What a button can do

A Deck button is a generic primitive. It binds to one action from the existing action catalogue. No feature
gets a bespoke button type.

- Run a pipeline (this covers every multi-step shenanigan).
- Play a sound from the Library.
- Speak a TTS line.
- Test an event response (fire a fake follow, sub, raid).
- Show or hide an overlay.
- Send a chat message or an announcement.
- Start a poll or a prediction from a preset.
- Raid, run an ad, place a marker, make a clip.
- Chat modes: emote-only, sub-only, slow, followers-only, Shield mode.
- Switch an OBS scene, toggle a source, start or stop recording.
- Fire a VTube Studio hotkey.
- Start a game or a giveaway.
- Pause or resume a timer.
- Skip a song, pause the music, clear the TTS queue.

### 9.2 Rules

- Each button carries its own floor. A Moderator sees the buttons at or below their role. A button above
  their role is not shown.
- Editing the Deck needs Moderator (owner 2026-10-11).
- A button with a risky action (ban wave, raid, ad) asks for a second tap. Raid and ad buttons need Editor
  (owner 2026-10-11: "we will leave the risky items to the channel manager and up").
- A button shows its live state from the event stream (for example "Shield on", the current scene, the song
  playing).
- The layout is stored per channel, with an optional private layout per user. It needs one small table in
  BOTH migration sets (Postgres and SQLite).
- No tile on the grid is the primary action. Every tile is equal by design. Edit mode holds the primary.

### 9.3 Where the Deck shows

- Live, Deck: the full grid.
- Home, Live layout: the first 8 buttons.
- Phone: a full-screen grid, one tap per action.
- Desktop: a pop-out window for the second monitor. It replaces a TV layout.
- Stream Deck: the plugin from `spec/stream-deck.md` shows the same Deck. It calls
  `POST /automation/v1/invoke` and reads key state from the event stream. No new server table is needed
  beyond the layout.
- Ctrl+K: every button by name.

## 10. Who sees what

### 10.1 The ladder

Viewer, Subscriber, VIP, Artist, Moderator, Lead Moderator, Editor, Broadcaster. A higher role holds
everything a lower management role holds. Platform admin is a separate plane (IAM), not a channel role.
Users see the names, never numbers.

### 10.2 What each role uses most (importance rank, 1 is highest)

The rank comes from the owner persona order, the benchmark (`benchmarks/dashboard-ia.md`) and the stream
state (live or offline).

- **Broadcaster, live:** 1 Chat, 2 Deck, 3 Home Live layout (stream health, attention inbox), 4 Stream:
  Interactions, 5 OBS, 6 Music, 7 People: Queue, 8 TTS Live.
- **Broadcaster, offline:** 1 Home Prep layout, 2 Commands, 3 Event Responses, 4 Overlays, 5 Pipelines,
  6 Library, 7 Analytics, 8 Integrations.
- **Moderator:** 1 Chat (with "All my channels" for moderators of many channels), 2 People: Queue,
  3 People: Viewers, 4 People: History, 5 Song requests, 6 TTS Live, 7 Deck (moderator buttons),
  8 Commands (read, simple replies).
- **Lead Moderator:** the Moderator list, plus People: Rules and Discord
  settings.
- **Editor:** 1 Commands, 2 Event Responses, 3 Overlays, 4 Pipelines, 5 Triggers & Timers, 6 Library,
  7 Stream: Info & presets, 8 Loyalty pages.
- **Viewer:** 1 chat commands in the streamer's chat (the main viewer UI), 2 the public commands page,
  3 the song request page, 4 points and store, 5 games, 6 leaderboards, 7 Me (TTS voice, pronouns, linked
  accounts, my standing), 8 My data.
- **Platform admin:** the Admin plane (23 tabs), entered from the profile menu.

### 10.3 Role homes (the Home page)

Home is one page. The role and the stream state shape it.

- **Streamer, Live (on air).** Stream health sits in the header, one word per platform. A red card shows
  only on a problem. The attention inbox is top left and holds the one primary action. When nothing waits,
  the inbox shrinks to one line, "Nothing waits for you", with no button. The top 8 Deck buttons and the
  activity feed follow. Chat is a full-height column on the right.
  (Owner-approved fixes to Home Live, 2026-10-11: health in the header, a red card only on a problem; the
  empty inbox shrinks to one line; chat is a full-height column.)
- **Streamer, Prep (offline).** The Stream info editor (the same component as Live, Stream), the schedule
  and the checklist "Before you go live".
- **Moderator, Mod home.** Arc's reading: the paper names the Mod home but gives no layout. The Moderator
  ranking in 10.2 and the "Needs you" inbox decide its content.
- **Viewer, My channels.** One card per channel. The live channel gets the primary Open. The others are outline.

### 10.4 The viewer side

- The viewer shell stays separate from the operator shell: My channels (cards), and per channel Now
  playing, Leaderboards, Points and store, Games, Me.
- My data is in the viewer profile menu too.
- Public pages that need no sign-in stay plain HTML served by the server, not the Compose app: the channel
  commands page (`/c/<login>`), the song request page, the leaderboard.
- A viewer never sees a moderator tool. A viewer who is also a moderator in another channel sees the
  operator shell for that channel only.

### 10.5 Differences laid out

This is the paper matrix, cell by cell.

| Need | Viewer | Moderator | Lead Moderator | Editor | Broadcaster |
|---|---|---|---|---|---|
| Chat and Shield toggle | own chat client | yes | yes | yes | yes |
| Deck | no | moderator buttons, and edit | moderator buttons, and edit | all, and edit | all, and edit |
| Stream info and interactions | no | edit, except content labels, branded content, ads and raids | edit, except content labels, branded content, ads and raids | edit | edit |
| Build pages | public commands list | edit | edit | edit | edit |
| Scripts | no | yes | yes | yes | yes |
| People: Queue, Viewers, History | own standing only | yes | yes | yes | yes |
| People: Rules | no | read | edit | edit | edit |
| People: Roles | no | read | read | read | all |
| Loyalty | points, store, games | edit | edit | edit | edit |
| Music & Voice | request songs, pick TTS voice | queue control and settings (not TTS Provider) | queue control and settings (not TTS Provider) | settings | settings |
| Connect | no | Discord, Custom events (edit), Supporters read | Discord edit, Custom events edit, Supporters read | the Lead Moderator set plus API read | all |
| Setup | no | Settings read | Settings read | Settings read | all |
| My data | yes | yes | yes | yes | yes |

The cells follow the floor rule in section 16. Section 15 lists how the five contradictions resolve.

## 11. Layout per screen size

- Wide (840 dp and up): sidebar with groups and pins. The viewer card opens in a side panel, so chat stays
  visible.
- Medium (600 to 839 dp): an icon rail. The viewer card opens in a sheet.
- Phone (under 600 dp): a bottom bar with 4 role-pinned items and "More". "More" opens a sheet with the
  full sidebar. The Deck is a full-screen grid.
- No TV layout. The Deck pop-out covers the second monitor.

## 12. More than one platform

- Chat and People have platform chips: Twitch, Kick, YouTube, X. "All" is the default.
- Stream: Info & presets edits each platform connection, with "All platforms" to set one title everywhere.
- A platform-specific action is disabled with the reason ("Not on Kick"). It is never hidden.
- The viewer card shows the person on every linked platform.

## 13. Moving from today to the new layout

- V0 (owner 2026-10-11: "and we are V0 so no backwards compattible bullshit tangled in the code"). The
  new routes replace the previous ones outright. There is no alias map, no redirect of old addresses and
  no mapping of saved pins. `scripts/check-no-compat.py` blocks such code at commit.
- The new address shape is `#/c/<login>/<page>[/<tab>]`, so a link always opens the right channel.
- Saved pins and expanded groups start from the role defaults (section 3.5). They are not carried over.
- No user is logged out (standing rule: never log out for a schema or scope change).
- A test proves that every page and tab in section 3.3 opens at its new address.
- Empty states: a feature page that needs a connection shows the connect step inline. Integrations stays
  the one home of the settings. Every create flow starts with "Start from a template" or "Start empty".
  A new channel gets starter content: a few commands, event responses and a starter Deck.
- This spec, `FEATURES-BY-SIDEBAR.md` and `FEATURES.md` change in the same slice.

## 14. Conflicts this spec settles

The left side loses.

| Conflict | Settled as | Why |
|---|---|---|
| Slice S072's sidebar groups vs the owner's 2026-09-08 navigation sentence | The new groups (section 3), with Build | The owner sentence is newer and names the pain. This spec replaces the S072 group list. |
| S106 (stream info on its own page) vs the usability finding H1c (stream info on Home) | Both: one Stream Info editor component, shown on Live, Stream and on Home Prep | No second editor. Two entry points for two moments. |
| Alerts page vs Event Responses page | Event Responses absorbs Alerts | One page per job: answer an event. |
| Sound Clips vs Assets | Library with tabs Sounds and Files | Same read key, same users. |
| Ko-fi on Webhooks and Supporters | Supporters | Ko-fi is a supporter feed. Webhooks stays generic. |
| Twitch app credentials in 3 places | Setup, Integrations only | The settled rule: Integrations owns connections. |
| My Data floor Moderator | Everyone, in the profile menu | Every viewer owns their data. |
| "Super Mod" label | "Lead Moderator" | Owner 2026-06-23. |
| Stream presets inside a dialog on Home | Live, Stream: Info & presets | The same component on Home Prep. |
| Templates page vs create flows | Gallery page plus "Start from a template" in every create flow | Templates are found where you create. |
| S080 profile menu contents vs the newer plan | The newer plan: identity, theme, language, My data, Admin | The newer decision wins. |
| OBS connection on the OBS page | Integrations, with the connect step inline on OBS when not connected | Feature pages carry no wire-up controls. |
| Commands manage floor Moderator today | Moderator for every command | Owner 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors". The server already has `commands:write` at Moderator (`ActionDefinitionSeeder.cs:139`). |
| 35 server actions sit at Editor (stream presets and schedule, title, category, tags, language, extensions, content labels, branded content, predictions, raids, ads, music settings, economy and bundles) | Moderator for the stream and channel behavior actions (slice S-IA-MOD-FLOORS) | Owner 2026-10-11: "moderators get granted the permission to manage stream and channel behaviors". Connect wiring (webhooks, egress, integrations, API tokens, EventSub) stays at Editor. Content labels, branded content, ads and raids stay at Editor: "we will leave the risky items to the channel manager and up". |

## 15. Open points in the paper

The five contradictions between the paper and this spec are resolved by the floor rule in section 16. The
resolutions are listed there. Arc's reading: the owner can still overrule any line.

## 16. Decisions (resolved)

- The sidebar has eight groups: Home, Live, Build, People, Loyalty, Music & Voice, Connect, Setup. Setup
  is pinned at the bottom and starts collapsed.
- Admin and My data sit in the profile menu, not in the sidebar.
- Feature pages carry no wire-up controls. Setup, Integrations owns every credential.
- One shell, three rungs: participant (3a), management, Admin. Role-gated, never role-forked.
- Stream live operations are Deck buttons and Live, Stream. Home Live shows the first 8 Deck buttons.
- The `Route` sealed interface is owned by `frontend.md` §5. This spec maps pages and tabs to groups,
  floors and purpose.
- Arc's reading: a page's view floor is the lowest read floor of its actions. Its manage floor is the lowest write floor. Each control is disabled below its own action floor, with the reason. A higher rung holds everything a lower rung holds. No server floor changes.
- Arc's reading: People, Rules. The page manage floor is Lead Moderator (`moderation:automod:write`, `moderation:shieldmode:write`, `spam:lockdown:manage`). Spam policy and Twitch AutoMod levels stay Broadcaster. The Editor edits, because the ladder puts Editor above Lead Moderator. The app gates Rules at Editor today: slice S-IA-MOD-FLOORS / S-IA-GUARD fixes it.
- Arc's reading: People, Roles. The manage floor is Broadcaster. Assigning Moderator and VIP is Broadcaster (`moderation:vip`, `moderation:moderator:write`). Lead Moderator and Editor read.
- Arc's reading: Discord. The manage floor is Lead Moderator (config, role and opt-in writes). Moderator reads. Editor holds the Lead Moderator set.
- Arc's reading: Custom Events. The manage floor is Moderator (`customdata:write`). Supporters: Moderator reads (`supporters:read`), config writes stay Broadcaster.
- Arc's reading: the Rules floor does not move on the server. Only the app gate changes, from Editor to Lead Moderator, so the owner's line that Rules keep their floors holds.

---

<!-- merged-from: design/spec/frontend-data-layer.md | last change 2026-10-28 -->

# Frontend Data Layer — the query engine

**Status:** Implementable. This is the multi-file, ground-up rebuild of the custom TanStack-Query
client (the single 1,900-line `QueryClient.kt` from the nomercy KMP app), rebuilt **clean,
`commonMain`/`wasmJs`-safe, dependency-injected, and small-file**. It is the server-state layer for
the dashboard — in the no-ViewModel model (`frontend.md` §4), **the QueryClient is the server-state
container** ("its own ViewModel"); screens read it through query hooks.

**Area:** `core/query/` — a **generic, feature-agnostic** cache engine. It knows nothing about
commands, rewards, or any domain (the nomercy version had media-server logic fused in — that is
stripped out; domain logic lives in per-feature hooks, `frontend-structure.md` §3).

**Conventions:** `commonMain`-first, full `wasmJs` parity; explicit types; one public type per file;
package == folder path; PolyForm Noncommercial header; coroutines (never block); `ApiResult<T>` (`frontend.md` §3) is
the fetcher contract.

---

## 0. Decisions (binding)

- **Q1 — One injected `QueryClient` per active connection.** A Koin **singleton behind an
  `interface`**, not a global `object` + service-locator (the nomercy anti-pattern). Constructor-
  injected, testable, swappable. On a connection switch (`core/connection`) the cache is cleared and
  re-pointed (different backend = different data).
- **Q2 — TanStack-v5 status model, not boolean soup.** `status ∈ {Pending, Success, Error}` +
  `fetchStatus ∈ {Idle, Fetching}`. Derived booleans (`isLoading = status==Pending && fetchStatus==Fetching`)
  are computed, not stored — kills the nomercy `isLoading/isFetching/isStale/isMutating` drift.
- **Q3 — Hierarchical keys, prefix-matchable, feature-owned.** `QueryKey = List<String>`, canonical
  `join("|")`, exact + prefix match. Key factories live per feature (`<x>Keys`, `frontend-structure.md`
  §2) and **mirror the backend route space** so an invalidation maps to the same key the screen reads.
- **Q4 — Stale-while-revalidate + in-flight dedup (kept) + real GC (new).** Cache returns instantly and
  revalidates in the background; concurrent fetches of one key dedupe to one request; **entries with
  zero observers are evicted `gcTime` after going idle** (observer ref-count) — fixes the nomercy cache
  that grew forever.
- **Q5 — Retry with backoff, only when retryable.** `RetryPolicy.Default = 3 retries`, exponential
  backoff `1s · 2ⁿ` with full jitter, **cap 30 s**; retries network errors, `5xx`, and `429` (honoring
  `Retry-After`); **never** other `4xx`. One policy object (`RetryPolicy.kt`), mirrors the REST client.
- **Q6 — Config-gated refetch triggers via platform seams.** On-mount-if-stale, on-app/tab-focus,
  on-reconnect, on-`refetchInterval`. Focus/online are `expect`/`actual` seams (desktop window focus /
  web `visibilitychange` + `online`) — **replacing the Android `LifecycleOwner` coupling**, which does
  not exist on `wasmJs`.
- **Q7 — Mutations follow the TanStack lifecycle.** `onMutate` (optimistic snapshot) → on error
  **rollback** → `onSuccess`/`onSettled` (invalidate keys). The optimistic helpers (`setData`,
  `updateData`, list add/remove/update) are kept.
- **Q8 — Realtime invalidation shares the key vocabulary.** The backend pushes an invalidation message
  carrying a `QueryKey` **in the same vocabulary the client uses**; the bridge calls
  `invalidate(key)` — **no client-side key remapping** (deletes nomercy's brittle `invalidateFromServer`
  translation). The shared contract is documented in §8.
- **Q9 — Platform-clean.** No `System.currentTimeMillis()`, no `android.util.Log`, no `LifecycleOwner`,
  no `okhttp`. Time, logging, focus, and online are seams (§7); everything else is `commonMain`.
- **Q10 — Performance is a first-class engine concern.** `select`/transform to derive without
  refetch; structural equality to suppress no-op recompositions; `placeholderData`/`keepPreviousData`
  for paging — the "fast & responsive" requirement, by construction.

---

## 1. File decomposition (`core/query/`)

The whole point of the rebuild — one tiny single-purpose file each, replacing the monolith:

| File | Responsibility |
|---|---|
| `QueryKey.kt` | key type, canonicalization, exact/prefix matching |
| `QueryStatus.kt` | `QueryStatus`, `FetchStatus` enums |
| `QueryState.kt` | immutable `QueryState<T>` snapshot + derived booleans |
| `QueryOptions.kt` | per-query options + `QueryDefaults` presets (realtime/standard/static) |
| `RetryPolicy.kt` | retry count, backoff+jitter, retryable classifier |
| `QueryEntry.kt` | **internal** — one cache cell: `StateFlow`, mutexed fetch, dedup, stale check, retry, observer ref-count |
| `QueryCache.kt` | **internal** — entry registry + `gcTime` eviction scheduler |
| `QueryClient.kt` | public **interface** (the API surface) |
| `DefaultQueryClient.kt` | impl: observe/get/set/update, invalidate, prefetch, cancel, remove, clear |
| `Query.kt` | the read **handle** the UI gets (`state` + `refetch()`) |
| `Mutation.kt` | `MutationState`, `Mutation<TData,TVars>` handle + options |
| `time/QueryClock.kt` | clock seam (`interface` + default via `kotlinx.datetime`) |
| `log/QueryLog.kt` | logging seam (`interface` + no-op default) |
| `platform/AppActivity.kt` | `expect` focus + online `Flow`s; `actual` per target |
| `realtime/QueryInvalidationBridge.kt` | SignalR invalidation messages → `queryClient.invalidate` |
| `compose/LocalQueryClient.kt` | composition access to the injected client |
| `compose/UseQuery.kt` | `useQuery` / `useQueries` |
| `compose/UseInfiniteQuery.kt` | pagination over `Page<T>` |
| `compose/UseMutation.kt` | `useMutation` |
| `di/QueryModule.kt` | Koin module: client singleton, bridge, seams |

---

## 2. Core types

```kotlin
@JvmInline value class QueryKey(val segments: List<String>) {
    fun canonical(): String = segments.joinToString("|")
    fun matches(prefix: QueryKey, exact: Boolean): Boolean =
        if (exact) canonical() == prefix.canonical() else canonical().startsWith(prefix.canonical())
    companion object { fun of(vararg s: String): QueryKey = QueryKey(s.toList()) }  // <x>Keys factories return QueryKey
}

interface Subscription { fun dispose() }   // idempotent; releases the gcTime observer ref-count (§3)

enum class QueryStatus { Pending, Success, Error }
enum class FetchStatus { Idle, Fetching }

data class QueryState<out T>(
    val status: QueryStatus = QueryStatus.Pending,
    val fetchStatus: FetchStatus = FetchStatus.Idle,
    val data: T? = null,
    val error: ApiError? = null,
    val isStale: Boolean = true,
    val updatedAt: Long = 0L,
    val isPlaceholder: Boolean = false,
) {
    val isLoading: Boolean get() = status == QueryStatus.Pending && fetchStatus == FetchStatus.Fetching
    val isError: Boolean get() = status == QueryStatus.Error
    val isSuccess: Boolean get() = status == QueryStatus.Success
}

data class QueryOptions<T>(
    val staleTime: Duration = 30.seconds,
    val gcTime: Duration = 5.minutes,
    val refetchOnFocus: Boolean = true,
    val refetchOnReconnect: Boolean = true,
    val refetchInterval: Duration? = null,
    val enabled: Boolean = true,
    val retry: RetryPolicy = RetryPolicy.Default,
    val placeholder: Placeholder<T> = Placeholder.None,   // None | KeepPrevious | Value(T)
    val select: ((T) -> T)? = null,                        // derive/slice without refetch
)

sealed interface Placeholder<out T> {
    data object None : Placeholder<Nothing>
    data object KeepPrevious : Placeholder<Nothing>        // show the prior key's last Success.data on key change
    data class Value<T>(val value: T) : Placeholder<T>
}

data class RetryPolicy(
    val maxRetries: Int = 3,
    val baseDelay: Duration = 1.seconds,                   // backoff = baseDelay · 2^attempt, full jitter
    val maxDelay: Duration = 30.seconds,                   // cap
) {
    fun isRetryable(error: ApiError): Boolean =            // network (status 0) / 5xx / 429 — never other 4xx
        error.status == 0 || error.status in 500..599 || error.status == 429
    companion object { val Default = RetryPolicy() }
}
```

`QueryDefaults` holds the named presets carried over from nomercy (`realtime` 30s/1m, `standard`
5m/10m, `static` 30m/60m + no auto-refetch), **exposed as functions** returning `QueryOptions<T>`
(`QueryDefaults.realtime()`, `.standard()`, `.static()`).

---

## 3. The entry lifecycle (`QueryEntry` + `QueryCache`)

- **One `QueryEntry<T>` per canonical key**, holding a `MutableStateFlow<QueryState<T>>`. The cache is a
  concurrent map keyed by canonical string.
- **`fetch(force)`** is mutex-guarded: if data is fresh (`now - updatedAt < staleTime`) and not forced →
  no-op; if a fetch is in flight → join it (**dedup**); else run the fetcher and fold the result with
  the sibling's exact variants — `ApiResult.Ok(value)` → `QueryState(status=Success, data=value)`,
  `ApiResult.Failure(error)` → `QueryState(status=Error, error=error)` — applying `retry` on retryable
  failures. `now`/`updatedAt` are read from `QueryClock` (§7), never `System.currentTimeMillis()`.
- **Stale-while-revalidate:** a revalidation keeps the old `data` visible (`fetchStatus=Fetching`,
  `status=Success`) so the UI never blanks.
- **Observer ref-count + GC:** `useQuery` mounting calls `entry.subscribe()`, unmount `dispose()`.
  When count hits 0 the cache starts a `gcTime` timer; on expiry with still-0 observers the entry is
  **evicted**. **Races (pinned):** (a) the timer is scheduled on the client scope and measured against
  `QueryClock`; (b) if observers hit 0 while a fetch is in flight, the fetch is **allowed to complete**
  but its result is discarded if the entry was evicted meanwhile; (c) `invalidate(refetch=true)` on a
  **zero-observer** entry only marks it stale — it does **not** start a fetch or reset the GC timer;
  (d) `subscribe()` always cancels a pending GC timer. (This is the nomercy memory leak, fixed.)
- **Cancellation:** a forced refetch cancels the prior in-flight fetch for that key; `CancellationException`
  never lands in `error`.

---

## 4. The client API (`QueryClient`)

```kotlin
interface QueryClient {
    fun <T> observe(key: QueryKey, options: QueryOptions<T>, fetcher: suspend () -> ApiResult<T>): StateFlow<QueryState<T>>
    fun subscribe(key: QueryKey): Subscription          // observer ref-count for gcTime (§3); dispose() on unmount
    fun <T> getData(key: QueryKey): T?
    fun <T> setData(key: QueryKey, data: T)
    fun <T> updateData(key: QueryKey, update: (T?) -> T?)
    suspend fun <T> prefetch(key: QueryKey, options: QueryOptions<T>, fetcher: suspend () -> ApiResult<T>)
    fun invalidate(key: QueryKey? = null, exact: Boolean = false, refetch: Boolean = true)
    fun cancel(key: QueryKey)
    fun remove(key: QueryKey)
    fun clear()                                   // connection switch / logout
    fun <TData, TVars> mutation(options: MutationOptions<TData, TVars>): Mutation<TData, TVars>
}
```

`invalidate` keeps nomercy's exact/prefix + refetch semantics. **`setData`/`updateData` create a
detached entry if the key is absent** (with `QueryDefaults.standard()` gcTime) so optimistic writes
survive; `updateData` returning `null` leaves `data=null` but does **not** evict. The **list helpers are
extension functions** on `QueryClient` in `ListHelpers.kt`, matching by predicate —
`fun <T> QueryClient.updateInList(key, match: (T)->Boolean, update: (T)->T)`,
`addToList(key, item, index = -1)`, `removeFromList(key, match)`. The client holds its own
`CoroutineScope`; **`clear()` cancels it and creates a fresh child scope** so the *same* singleton
instance is reusable after a connection switch / logout-then-login (§9).

## 5. The UI surface (`compose/`)

```kotlin
@Composable
fun <T> useQuery(
    key: QueryKey,
    options: QueryOptions<T> = QueryDefaults.standard(),
    fetcher: suspend () -> ApiResult<T>,
): Query<T> {
    val client: QueryClient = LocalQueryClient.current
    val flow: StateFlow<QueryState<T>> = remember(key.canonical()) { client.observe(key, options, fetcher) }
    DisposableEffect(key.canonical()) {                    // ref-count for GC (Q4) + trigger-if-stale
        val handle = client.subscribe(key); onDispose { handle.dispose() }
    }
    val state: QueryState<T> by flow.collectAsStateWithLifecycle()
    return Query(state) { client.invalidate(key, exact = true) }
}
```

- `Query<T>` = `{ val state; fun refetch() }` — the handle screens render (`state.isLoading/data/error`).
  The composable is **thin**: it binds the injected client to composition (the client is the state
  owner, not the composable). No reflection, explicit Koin access via `LocalQueryClient` — `wasmJs`-safe.
- **On-mount fetch:** `observe()` triggers a force-if-stale fetch on the entry's **first** subscription
  (the `DisposableEffect` ref-counts via `subscribe()`), so a hook always refetches a *stale* entry on
  mount, never a fresh one.
- `useInfiniteQuery` wraps `Page<T>` (from `core/network`; the backend DTO `PaginatedResponse<T>` is
  mapped to `Page<T>` by the facade). It accumulates pages in **one** cache entry, derives the next page
  as `page + 1` while `page * pageSize < total`, exposes `fetchNextPage()` / `hasNextPage`, and uses
  `Placeholder.KeepPrevious` so paging never blanks (Q10).
- `useQueries(specs: List<QuerySpec<*>>): List<Query<*>>` runs many queries (e.g. a dashboard's parallel
  widgets) in one call, where `data class QuerySpec<T>(val key: QueryKey, val options: QueryOptions<T>,
  val fetcher: suspend () -> ApiResult<T>)`.

## 6. Mutations (`Mutation.kt`, `UseMutation.kt`)

```kotlin
data class MutationOptions<TData, TVars>(
    val mutate: suspend (TVars) -> ApiResult<TData>,
    val onMutate: (suspend (TVars) -> Any?)? = null,         // snapshot for optimistic rollback
    val onSuccess: (suspend (TData, TVars) -> Unit)? = null,
    val onError: (suspend (ApiError, TVars, context: Any?) -> Unit)? = null,  // rollback here
    val onSettled: (suspend () -> Unit)? = null,
    val invalidateKeys: List<QueryKey> = emptyList(),
)
```

Flow: `onMutate` snapshots (its return value is the `context`) + optimistically writes via
`setData/updateData` → run `mutate` → on `ApiResult.Failure` call `onError(error, vars, context)` (which
restores the snapshot) → on `ApiResult.Ok` call `onSuccess` → always `onSettled`, then
`invalidate(invalidateKeys)`.

```kotlin
data class MutationState<out TData>(
    val status: QueryStatus = QueryStatus.Pending,   // Pending = idle/in-flight; Success; Error
    val data: TData? = null,
    val error: ApiError? = null,
) { val isPending: Boolean get() = status == QueryStatus.Pending }

interface Mutation<TData, TVars> {
    val state: StateFlow<MutationState<TData>>
    fun mutate(vars: TVars)                              // fire-and-forget
    suspend fun mutateAsync(vars: TVars): ApiResult<TData>
    fun reset()
}

@Composable fun <TData, TVars> useMutation(options: MutationOptions<TData, TVars>): Mutation<TData, TVars>

// sugar over a single-key optimistic mutation:
fun <TData, TVars, T> optimisticUpdate(
    key: QueryKey, update: (T?) -> T?, options: MutationOptions<TData, TVars>,
): MutationOptions<TData, TVars>
```

## 7. Platform seams (the wasm-parity boundary)

**Five seams; only two are `expect`/`actual`.** `QueryClock` and `QueryLog` are plain `commonMain`
interfaces with platform-supplied defaults (not `expect`/`actual`); `AppActivity.focus`/`online` are the
genuine `expect`/`actual` pair; reconnect observes the realtime `HubState`. Everything else is shared:

| Seam | `commonMain` | desktop `actual` | web `actual` |
|---|---|---|---|
| `QueryClock` | `interface { fun nowMs(): Long }` | `kotlinx.datetime` | `kotlinx.datetime` (shared default; interface stays for fake-clock tests) |
| `QueryLog` | `interface` + no-op | bridge to Serilog-style sink | `console` |
| `AppActivity.focus` | `expect fun focusEvents(): Flow<Unit>` | window focus-gained | `visibilitychange` → visible |
| `AppActivity.online` | `expect fun onlineEvents(): Flow<Boolean>` | network reachability | `navigator.onLine` + `online`/`offline` |
| (reconnect) | observes the realtime `HubState` from `core/realtime` | — | — |

`refetchOnFocus`/`refetchOnReconnect` subscribe to these and force-refetch stale entries — the
multiplatform replacement for nomercy's `ON_RESUME` + `invalidateAllStale` sweep.

## 8. Realtime invalidation (`QueryInvalidationBridge`)

The backend already pushes over SignalR (`DashboardHub`, etc.). One server→client message —
`InvalidateMessage{ key: List<String>, exact: Boolean }` (declared in `frontend.md` §3.2, surfaced on
`DashboardHubClient.invalidations`) — carries a `key` in the **same `QueryKey` vocabulary** the client
uses (we own both ends, per `frontend.md` §3 / backend route space). The bridge:

```kotlin
class QueryInvalidationBridge(private val client: QueryClient, private val hub: DashboardHubClient) {
    fun start(scope: CoroutineScope) = scope.launch {
        hub.invalidations.collect { msg -> client.invalidate(QueryKey(msg.key), exact = msg.exact, refetch = true) }
    }
}
```

No translation table (nomercy's `invalidateFromServer` mapping is deleted). The shared key contract is
asserted by a cross-cutting test that the backend's emitted keys and the client's `<x>Keys` factories
agree.

**Backend emit (both ends closed).** The matching emit is the **`CacheInvalidationBroadcaster`**
(`Api/Hubs/Broadcasters/`, specified in `backend-structure.md` §2): it subscribes to mutation /
projection-completed events and pushes `Invalidate{ key, exact }` to the channel's `DashboardHub` group
(e.g. command created → `Invalidate(["commands","list",channelId])`), in this exact `QueryKey`
vocabulary. The message shape above is the binding contract for both ends, and the cross-cutting test
asserts the backend's emitted keys and the client's `<x>Keys` agree.

## 9. Connection-switch behavior

There is **one** `QueryClient` singleton (Q1) for the app's lifetime — its **instance identity does not
change** across switches, so every injected site and `LocalQueryClient` stays valid.
`ConnectionStore.switchTo` (`frontend.md` §6) calls `queryClient.clear()` as a step: `clear()` empties
the cache, cancels the current internal `CoroutineScope`, **and creates a fresh child scope**, so the
same instance works cold against the new base (the injected REST facade already re-points). This
replaces nomercy's `currentServer.collect { clear()/invalidate() }` block — now explicit and testable.

## 10. Testing — prove behavior (project testing standard)

- **Entry lifecycle:** assert stale-while-revalidate (old data stays visible during refetch), in-flight
  dedup (two concurrent `observe`s → one fetcher call), and **GC eviction** (0 observers + `gcTime`
  elapsed via the fake `QueryClock` → entry gone; re-subscribe before expiry → retained).
- **Retry:** a 5xx retries with backoff and succeeds; a 4xx does **not** retry; assert attempt counts.
- **Mutation optimistic path:** `onMutate` writes, `mutate` fails → state rolled back to the snapshot;
  success → `invalidateKeys` refetched.
- **Realtime:** an `Invalidate{key}` message marks the matching entry stale and refetches; a
  non-matching key is untouched.
- **Refetch triggers:** a focus event force-refetches a stale entry but not a fresh one (fake clock).
- **Connection switch:** `clear()` drops all entries and cancels in-flight fetches; the new client
  fetches cold.

## 11. Ported from nomercy — keep / fix ledger

| nomercy behavior | here |
|---|---|
| `QueryKey` list + canonical join + prefix invalidate | **kept** (Q3) |
| stale-while-revalidate + in-flight dedup | **kept** (Q4) |
| optimistic `setData`/`updateData`/list helpers | **kept** (Q6/Q7) |
| named config presets (`realtime`/`standard`/`static`) | **kept** as `QueryDefaults` |
| SignalR push → invalidation | **kept**, generalized (Q8) |
| 1,900-line single file | **fixed** → 20 single-purpose files (§1) |
| Android-only (`Log`, `LifecycleOwner`, `currentTimeMillis`, okhttp) | **fixed** → `commonMain` + 5 seams (§7) |
| global `object QueryClient` + `QueryClientContext.get()` | **fixed** → injected `interface` singleton (Q1) |
| `cacheTime` never evicts (unbounded growth) | **fixed** → `gcTime` + observer ref-count (Q4/§3) |
| boolean state soup (`isLoading/isFetching/isStale/isMutating`) | **fixed** → `status`+`fetchStatus`, derived booleans (Q2) |
| `invalidateFromServer` hardcoded server→client key map | **fixed** → shared key vocabulary, no remap (Q8) |
| `while(true){delay}` polling in hooks | **fixed** → first-class `refetchInterval` (Q6) |
| media-server domain logic inside the engine | **fixed** → engine is generic; domain in feature hooks |
| `@Suppress("UNCHECKED_CAST")` throughout | **reduced** → typed entries; casts isolated to the cache map boundary |

## 12. Decisions (resolved)

All settled and binding: one injected `QueryClient` per connection behind an interface (Q1);
v5 status model (Q2); feature-owned hierarchical keys mirroring backend routes (Q3); SWR + dedup +
`gcTime` eviction (Q4); backoff retry, retryable-only (Q5); seam-driven refetch triggers (Q6);
TanStack mutation lifecycle + optimistic rollback (Q7); shared-vocabulary realtime invalidation, no
remap (Q8); platform-clean with five seams (Q9); performance via `select`/structural-equality/
`keepPreviousData` (Q10). Twenty single-purpose files (§1) replace the monolith.

---

<!-- merged-from: design/spec/frontend-structure.md | last change 2026-10-28 -->

# Frontend Structure — the placement rulebook

**Area:** where every frontend artifact lives, how it is registered, and the line between the engine
(`core/`) and feature code. There is exactly **one** home for each thing — never "it could also go
here." This is the rulebook every contributor and scaffold follows, the sibling of
`backend-structure.md`.

**Applies to:** `app/composeApp/src` (the one KMP module). Backend layout is owned by
`backend-structure.md`; the design layer by `frontend-design-system.md`; the query engine by
`frontend-data-layer.md`.

**Status:** Koin (§4), the taxonomy linter (§7), the `core/query/` query layer and OpenAPI codegen
(§5, F6) are not built. They belong to the frontend-architecture owner question in
`SHORTCOMINGS-EXECUTION-PLAN.md`. What ships instead: explicit constructor injection in
`core/di/AppGraph.kt` and hand-written `…Api` facades in `core/network/`.

**Conventions:** `commonMain`-first with full `wasmJs` parity; explicit types; one public type per
file; **package == folder path**; PolyForm Noncommercial header on every `.kt`; `ApiResult<T>` over exceptions/null;
async via coroutines (never block). Package root is `bot.nomnomz.dashboard`.

---

## 0. Decisions (binding)

- **F1 — One module, thin platforms.** A single `:composeApp` with targets `jvm` + `wasmJs`; platform
  source sets hold only `actual` seams. All UI, state, data, and engine live in `commonMain`. (Per
  `frontend.md` §1; a `:shared` module is added only on Rule-of-Three.)
- **F2 — Two zones, legible by location.** `core/` is the **engine** (network, realtime, query,
  connection, designsystem, navigation, di, i18n) — rarely changes. `feature/<x>/` is **user-facing**.
  The split is the path; no markers, no separate module. (Mirrors backend D4.)
- **F3 — Feature-first packages.** Organize by feature/domain, never by provenance. **Banned folder
  names:** `utils`, `helpers`, `misc`, `common`, `shared` (as a dump), `generated` (except the single
  committed OpenAPI folder, F6). (Mirrors backend D2.)
- **F4 — Closed artifact taxonomy (§2).** Every `.kt` is one of the listed types; each has exactly one
  folder pattern and one base type/marker. Learn it once → you always know where a thing goes.
  (Mirrors backend D3.)
- **F5 — Deterministic registration, no forgotten wires.** Every feature exposes one Koin module; a
  single committed aggregate lists them; the **linter red-builds if a `*Module` (or a `Route`) is not
  in the aggregate**. That achieves backend D5's *outcome* ("you cannot ship an unregistered artifact") by a
  different, **wasm-safe mechanism** (hand aggregate + linter — assembly-scan/reflection is unavailable
  on wasmJs); it upgrades to Koin annotation-scan 1:1 when that path is stable (§4).
- **F6 — Generated contracts: committed, never hand-edited.** The v1 OpenAPI generator emits REST
  DTOs + raw stubs into the **one** allowed `core/network/generated/` folder (`// <auto-generated />`
  first line), regenerated on contract change, hand-wrapped by facades. SignalR has no schema → hand
  authored. (Per `frontend.md` §3; mirrors the backend's generated-Helix rule.)
- **F7 — One of each engine singleton.** Exactly one `HttpClient`, one `QueryClient`, one realtime
  client, one `ConnectionStore`. Duplicates are a linter failure. (No backend D-number twin — backend's "one of each" falls out of its D5 scan; here it is a standalone linter rule.)
- **F8 — Scaffolds, not improvisation.** A template per artifact type drops a new file in its
  canonical home with header, base type, and registration stub pre-filled (§6). (Mirrors backend D8.)

---

## 1. The module & its zones

```
app/composeApp/src/
├─ commonMain/kotlin/bot/nomnomz/dashboard/
│  ├─ App.kt                      # theme + connection gate + NavHost root
│  ├─ core/                       # ENGINE (F2) — rarely changes
│  │  ├─ network/                 # HttpClient config, ApiResult, auth/refresh, per-subsystem facades
│  │  │  └─ generated/            # OpenAPI DTOs + raw stubs (committed, auto-generated — F6)
│  │  ├─ realtime/                # hand-rolled SignalR client + typed hub clients
│  │  ├─ query/                   # the QueryClient engine (frontend-data-layer.md)
│  │  ├─ connection/              # ConnectionProfile/Store, mDNS (expect), TokenVault (expect)
│  │  ├─ designsystem/            # theme/ (tokens) + color/ + component/ + pattern/ + icon/ (frontend-design-system.md)
│  │  ├─ navigation/              # Route graph, shell, gate
│  │  ├─ i18n/                    # locale state + Res helpers
│  │  └─ di/                      # coreModule + AppModules aggregate
│  └─ feature/<x>/                # USER-FACING (F2) — one folder per feature
│     ├─ ui/                      # composables (screens, sections, rows)
│     ├─ state/                   # plain state-holders + feature Stores (no androidx ViewModel)
│     ├─ data/                    # query/mutation hooks, query keys, facade wiring
│     └─ di/                      # the feature's Koin module
├─ jvmMain/…                      # actuals: CIO engine, OS-vault, JmDNS, loopback OAuth, Swing dispatcher
└─ wasmJsMain/…                   # actuals: JS engine, sessionStorage token, no-op discovery, redirect OAuth
```

Features (one folder each under `feature/`): `admin` · `alerts` · `analytics` · `assets` ·
`attention` · `automation` · `bundles` · `chat` · `chatpolls` · `chattriggers` · `codescripts` ·
`commands` · `community` · `connect` · `customevents` · `discord` · `economy` · `emoji` ·
`eventresponses` · `features` · `federation` · `games` · `giveaways` · `home` · `integrations` ·
`language` · `liveops` · `mediashare` · `moderation` · `music` · `mydata` · `obs` · `participant` ·
`picklists` · `pipelines` · `platformdefaults` · `platformtemplates` · `quotes` · `rewards` ·
`roles` · `settings` · `setup` · `shell` · `songrequests` · `sound` · `splash` · `supporters` ·
`timers` · `tts` · `voicetriggers` · `vts` · `webhooks` · `widgets`.

---

## 2. The artifact taxonomy

Every `.kt` is one of these. `Folder` is relative to the package root; `<x>` is a feature.

| Artifact | Zone | Folder | Base type / marker | Registered |
|---|---|---|---|---|
| Screen | feature | `feature/<x>/ui/` | `@Composable …Screen(...)` | nav graph (§4) |
| Section / row composable | feature | `feature/<x>/ui/` | `@Composable` | — |
| State-holder (presenter) | feature | `feature/<x>/state/` | plain `class …State` (StateFlow) — **not** androidx ViewModel | feature module if injected |
| Store (global state) | core/feature | `core/<area>/` or `feature/<x>/state/` | `class …Store` (StateFlow singleton) | module (single) |
| Query hook | feature | `feature/<x>/data/` | `@Composable fun use…(): Query<T>` | — (calls QueryClient) |
| Mutation hook | feature | `feature/<x>/data/` | `@Composable fun use…Mutation(): Mutation<…>` | — |
| Query keys | feature | `feature/<x>/data/` | `object …Keys` | — |
| REST facade | core | `core/network/<x>/` | `class …Api` | core/feature module |
| Generated DTO/stub | core | `core/network/generated/` | `@Serializable` (auto-gen) | — |
| Hub client | core | `core/realtime/` | `interface …HubClient` + `internal class Default…HubClient` (separate files) | core module |
| DS primitive | core | `core/designsystem/component/` | `@Composable` + `*Styles.resolve()` + variant/size enums, row in `catalogue.md` | — |
| DS pattern | core | `core/designsystem/pattern/` | `@Composable` | — |
| Theme / token / color util | core | `core/designsystem/theme/` (tokens + theme) · `core/designsystem/color/` (OKLCH util) | — | — |
| Icon set | core | `core/designsystem/icon/` | `: IconSet` | core module |
| Route | core | `core/navigation/` | `@Serializable … : Route` | nav graph (§4) |
| Nav graph contribution | feature | `feature/<x>/ui/` | `fun NavGraphBuilder.<x>Graph(...)` | shell (§4) |
| String resource | core | `composeResources/values*/` | xml (`en` + `nl`) | — |
| DI module | core/feature | `core/di/` or `feature/<x>/di/` | `val …Module: Module` | **AppModules aggregate (linted, F5)** |
| expect/actual seam | core + platform | `core/<area>/` (expect) + `{jvm,wasmJs}Main` (actual) | `expect` / `actual` | — |

> A **state-holder** (feature/state, holds screen logic) is distinct from a **Store** (global,
> long-lived, injected) and from a **query hook** (reads server state from the cache). Three different
> homes because they have three different lifetimes — exactly the §4 state model of `frontend.md`.
>
> **Single-home rule for the dual-zone rows.** A `Store` / `DI module` / `expect`-`actual` seam is
> `core/` **iff** it belongs to an engine area (the F2 list: network, realtime, query, connection,
> designsystem, navigation, di, i18n); otherwise it is `feature/<x>/` — every feature owns its own
> `feature/<x>/di/` module and `feature/<x>/state/` stores. No real choice in practice.

---

## 3. Feature anatomy — worked example (Commands)

```
feature/commands/
  ui/      CommandsScreen.kt · CommandRow.kt · CommandEditorSheet.kt
  state/   CommandEditorState.kt          # plain holder: edit buffer, validation, submit()
  data/    CommandsApi.kt (facade) · useCommands.kt · useCommandMutations.kt · CommandsKeys.kt
  di/      commandsModule.kt              # val commandsModule: Module = module { … }
```

- `useCommands()` calls `useQuery(CommandsKeys.list(channelId)) { commandsApi.list(...) }` (which binds
  the injected `QueryClient.observe`) and returns a `Query<List<CommandDto>>`; the screen renders its
  `isLoading/data/error`.
- `useCommandMutations()` exposes `create/update/toggle/delete` mutations that invalidate
  `CommandsKeys.list(...)` on success (optimistic where it helps).
- **Query-key space mirrors the backend routes** — `CommandsKeys` tracks `CommandsController`, so an
  invalidation pushed over SignalR maps to the same key the screen reads.

---

## 4. Registration (F5) — the determinism guarantee

- Each feature exposes `val <x>Module: Module`. `core/di/AppModules.kt` holds the **one** aggregate:
  `val appModules = listOf(coreModule, designSystemModule, commandsModule, /* … */)`.
- Started once per platform entry: `initKoin { modules(appModules) }`.
- **The linter fails the build if** a `*Module` exists that is **not** in `appModules` → forgetting to
  register is impossible (backend D5's *outcome*, achieved without reflection — unavailable on wasmJs).
- **Navigation registers the same way.** Each feature contributes `fun NavGraphBuilder.<x>Graph()` and
  a `Route`; the shell's single `NavHost` calls each `…Graph()`; the linter fails the build if **a `*Graph()`
  extension is never invoked by the shell, or a `Route` is declared but never wired**. One NavHost, no
  orphan routes or graphs.
- **Upgrade path:** when Koin's compiler-plugin annotation-scan is stable + wasm-documented, `@Module`
  / `@ComponentScan` replace the hand aggregate 1:1 and the "in AppModules" lint rule retires — no
  structural change to features.

---

## 5. The generated layer (F6)

One Gradle `openapi-generator` task (`generatorName=kotlin`, `library=multiplatform`) runs against the
backend's published v1 OpenAPI document → Kotlin `@Serializable` DTOs + raw endpoint stubs in
`core/network/generated/`, committed, `// <auto-generated />` first line, **never hand-edited**.
Per-subsystem `…Api` facades wrap the stubs and return `ApiResult<T>` (mirrors the backend's
generated-Helix-client rule: external contracts are generated, not transcribed).

---

## 6. Scaffolds (F8)

**Not built.** None of these templates exist yet; today every file is placed by hand per §2. The
table is the design.

A template per artifact type, each emitting files in their canonical homes with header + base + wiring
stub:

| Template | Emits |
|---|---|
| `nomnomz-feature <x>` | `feature/<x>/{ui,state,data,di}/` skeleton + `<x>Module` + `<x>Graph()` + **inserts `<x>Module` into `core/di/AppModules.kt`** (the linter is the backstop, F5) |
| `nomnomz-screen <x> <Name>` | `feature/<x>/ui/<Name>Screen.kt` + `Route` + graph entry |
| `nomnomz-query-hook <x> <Name>` | `use<Name>.kt` + `<x>Keys` entry + facade method stub |
| `nomnomz-component <Name>` | `core/designsystem/component/<Name>.kt` + variant enums + resolver + `catalogue.md` row |
| `nomnomz-store <Name>` | `…Store.kt` (StateFlow) + module binding |

---

## 7. Linting — the rulebook is enforced

A detekt ruleset (+ CI gate), the frontend `taxonomy-linter`, fails the build on:

- a **banned dump folder** (F3), or an artifact whose folder doesn't match its base type (§2);
- a **package that doesn't equal its folder path** (hand-written `.kt` under `kotlin/` only; the OpenAPI generator emits `packageName = bot.nomnomz.dashboard.core.network.generated`, and `composeResources/` XML is exempt), or a missing PolyForm Noncommercial header;
- a `*Module` **not** in `AppModules`, or a `Route` **not** wired into the shell (F5);
- more than one `HttpClient` / `QueryClient` / realtime client (F7);
- a hand-edit inside `core/network/generated/`;
- plus the **design-system rules** (`frontend-design-system.md` §8): raw color/`dp`, off-catalogue
  components, direct `MaterialTheme.*` reads, hardcoded user-facing strings, raw icon paths.

---

## 8. Current state

`SystemApi` exists in `core/network` with `status()`/`wizard()`/setup calls.

---

## 9. Decisions (resolved)

All settled and binding:
- One `:composeApp` module, `jvm` + `wasmJs`, thin platforms (F1).
- Two zones by location: `core/` engine vs `feature/<x>/` (F2); feature-first, banned dump folders (F3).
- Closed artifact taxonomy, one home per type (F4, §2).
- Deterministic registration: per-feature Koin module + linter-enforced aggregate, same for routes
  (F5, §4); annotation-scan upgrade later.
- Generated REST contracts committed + never hand-edited (F6, §5); hand-authored SignalR.
- One of each engine singleton (F7); scaffolds per artifact type (F8, §6).
- Everything enforced by a detekt `taxonomy-linter` + CI gate (§7).

---

<!-- merged-from: design/spec/frontend-vue-components.md | last change 2026-12-09 -->

# Vue dashboard: the component set and the page plan

Stoney, 2026-10-13 (translated from Dutch): "Make sure everything is reusable, so that you do not keep making
new components. That it is well thought out. And that all the pages that are in the mockup now are finished."
And: "I hope that a tab view also simply becomes a component."

This file fixes the building blocks before any page is built (foundation plan V13, V21, V22, step 3 and 5).
Sources: the 17 mockup files in `.scratch/layout-mockups/` (their frame rules in `base/frame.css` comments and
`index.html:45-59`), the psychology check (`ui-page-drawings-2026-10-11.md` section 10), the IA
(`spec/frontend-ia.md`) and the research (`ui-restructure-research-2026-10-11.md`).

## 1. Rules every component carries

| # | Rule | Source |
|---|---|---|
| C1 | The window never scrolls. Only a panel body scrolls. | `frame.css:1-2`, V14 |
| C2 | One tab row per page, in the page header, never inside a panel. More than one screen of content becomes tabs. | `frame.css:78`, `index.html:45-48` |
| C3 | One primary action per group. Siblings are outline or ghost. A solid red button only for the final confirm in a delete dialog; other harm is red words on a plain edge. | `frame.css:101-127, 338`, sleak |
| C4 | Panel tiers: lead, default, quiet. Every tier keeps its card surface and edge. One lead panel per view. | `frame.css:326-337` |
| C5 | Status is a dot plus words, never a tinted pill. Pink is the one primary action; red is harm. | `frame.css:335`, memory visual-weight |
| C6 | Concentric radius: rows 12 in a panel of 20; popover rows 8. | `frame.css:99` |
| C7 | A panel keeps its size in the loading, empty and error states. A skeleton shows only after 150 ms. | `9-components.html:188`, V-budget |
| C8 | A risky action shows its consequences before it runs (blast list from the server), and an undoable action shows its result in place with Undo. | `9-components.html:135`, `inline-flow.js:14-26` |
| C9 | Done goes to a toast. Broken goes to the error inbox in the frame and links to its fix. | `9-components.html:254`, foundation step 3 |
| C10 | Every user name opens the profile dialog, on every page. | `profile.js:2` |
| C11 | Words come from the page's i18n file; every sentence maps to a stored field. A value with no source shows a dash with a reason, never a guess. | memory plain-words, `8-viewer.html:66` |
| C12 | Hit areas 24 / 32 / 44 px by density; the person's readability settings apply everywhere. | `frame.css:286-298`, `readability.js:1` |

## 2. Primitives (shadcn-vue, `components/ui/`, CLI output only)

alert-dialog, avatar, badge, breadcrumb, button, button-group, card, chart (Unovis), checkbox, collapsible,
command, dialog, dropdown-menu, empty, field, input, input-group, item, kbd, label, popover, progress,
radio-group, scroll-area, select, separator, sheet, sidebar, skeleton, slider, sonner, spinner, switch, table,
tabs, textarea, toggle, toggle-group, tooltip. Libraries beside them: TanStack Virtual (long lists), VueUse
(timers, storage, keys), Monaco (code editor, memory code-editor-vscode-web-real-sdk).

Some CLI parts carry English screen-reader labels. Our code never shows them (guard: `structure.spec.ts`):
`SheetContent` and `DialogContent` get `:show-close-button="false"` and a translated close button;
`SidebarTrigger`, `BreadcrumbEllipsis` and `DialogScrollContent` are not used. The shadcn `Sidebar` turns into
a sheet with an English title under 768 px, so the frame shows the sidebar from 1024 px only (Stoney, 2026-12-09: "A mobile menu should not squeeze the
page"); below that it uses the icon rail (600 to 1023) and the bottom bar of 4 plus More (under 600).

## 3. Our building blocks (`components/layout/`)

One file each. A page composes these; it never restyles a primitive.

| Component | Built on | Props and slots | Mockup source | Used by |
|---|---|---|---|---|
| `PageHeader` | none | `title`, `crumb?`; slots `status`, `actions` (one primary), `meta`, `tabs` | `frame.css:69-76` | every page |
| `PageTabs` | Tabs | `tabs: {value, label}[]`; the value lives in the route query `?view=`, so a link opens a tab and Back works | `frame.css:79-84`, `10-stream.html:63` | stream, analytics, tts, commands, people, overlays, scripts, workbench, settings |
| `BoardGrid` / `BoardCell` | CSS grid | 12 columns; cell `span`, `rows` | `1-board.html:9` | home, music, tts, stream, analytics, viewer |
| `ListDetail` | none | slots `list`, `detail`, `aside?`; widths from tokens; on a phone the detail opens over the list | `2-list-detail.html:9` | commands, overlays, scripts, people, settings, admin |
| `PanelCard` (exists) | Card | add `state: ready / loading / empty / error`, `emptyText`, `onRetry`; slots `actions`, `footer` | `frame.css:89-97, 332` | every page |
| `RowGroup` (exists) | Item group | one muted group with 1 px dividers (V22) | `frame.css:100` | every list |
| `SummaryRow` (exists) | Item | `title`, `detail`, `pick`, `selected`; slots `lead`, `trail` | `frame.css:100-105` | every list |
| `SettingRow` | Item + Switch | `title`, `description`, `modelValue`; the whole row toggles | `9-components.html:243` | settings, stream labels, tts, music rules |
| `StatusBadge` | Badge | `tone: ok / warn / bad / live / off`, label | `frame.css:144-148, 335` | home, stream, overlays, scripts, admin, settings |
| `StatTile` / `StatStrip` | none | `label`, `value`, `context?`; no icons | `9-components.html:202` | home, stream, analytics, viewer |
| `KeyValueList` | dl | `items: {label, value}[]` | `frame.css:223` | stream, admin, overlays, scripts |
| `FilterBar` | ToggleGroup / Select | 2-4 options become a segmented control, more become a select; `search?` | `9-components.html:217` | people, admin, overlays, scripts, analytics, commands |
| `SearchField` | InputGroup | `modelValue`, placeholder key; `/` focuses it | `12-overlays.html` `#q` | every list |
| `InlineFlow` + `useInlineFlow` | Button | kinds `confirm / apply / run / note`; shows the result in place with Undo; Esc backs out | `inline-flow.js:14-26` | home, stream, settings, music, workbench, scripts |
| `ConfirmDialog` + `BlastList` | AlertDialog | `title`, `consequences[]` (from the blast-radius endpoint), `action` label; Cancel outline left, red button names the action | `9-components.html:135`, `frame.css:234` | every delete, raid, ban, regenerate, view-as |
| `FormDialog` | Dialog | 5 fields or fewer; 6 or more become an editor page | `9-components.html:169` | new command, new script, pair device, poll |
| `ProfileDialog` + `UserName` | Dialog + Tabs | one instance in the frame; `UserName` opens it by user id; tabs Overview / Chat / Activity / Moderation; footer actions | `profile.js:99-275` | chat, people, home, analytics, music |
| `TemplateField` + `HelperPanel` | Textarea + Command | `{` suggests template helpers; the panel inserts at the cursor | `2-list-detail.html:196-199` | commands, timers, event responses, pipelines |
| `CodeEditor` | Monaco | files, problems, console, runs | `12-overlays.html:413`, `13-scripts.html:374` | scripts, overlays |
| `VirtualList` | TanStack Virtual | rows by key, sticky at the bottom for chat | V11 | chat, people, history |
| `Countdown` | VueUse `useNow` | target time; shows mm:ss; emits at zero | `10-stream.html:352` | home ads, stream ads, timers |
| `ChartPanel` | Chart (Unovis) | line, area, bar, grouped bar; a one-line takeaway above every chart | `11-analytics.html:150-197` | analytics, stream |

Frame parts (`layouts/` and `components/layout/`): `DashboardLayout` (Sidebar with groups that fold, the open
page's group stays open; `ChannelSwitch`; `ProfileMenu` holding Admin and My data; `ShieldToggle` in every
dashboard header; `ErrorInbox`), `ViewerLayout` (viewer sidebar, channel chip), `FocusLayout` (no sidebar, for
the setup wizard). Source: `shell.js:5-6, 60-62, 170-196`.

Composables (`composables/`): `useOptimisticSave` (V7), `useCurrentChannel`, `usePageView` (the `?view=` tab
state used by `PageTabs`), `useUndo`.

## 4. The pages

| Route | View folder | Layout | Mockup | Tabs |
|---|---|---|---|---|
| `/app` | `dashboard/home` | board | `1-board.html` | none; live and offline states |
| `/app/chat` | `dashboard/chat` | live split | `3-live-split.html` | One channel / All my channels |
| `/app/stream` | `dashboard/stream` | board | `10-stream.html` | Stream info / Run the stream / History |
| `/app/analytics` | `dashboard/analytics` | board | `11-analytics.html` | Overview / Cause and effect / What chat likes / One stream / Streams / Chat / Community |
| `/app/commands` | `dashboard/commands` | list-detail | `2-list-detail.html` | Custom / Built-in |
| `/app/pipelines/:id` | `dashboard/pipelines` | workbench | `5-workbench.html` | Steps / Runs |
| `/app/scripts` | `dashboard/scripts` | list-detail | `13-scripts.html` | All / On / Off / Failed |
| `/app/overlays` | `dashboard/overlays` | list-detail | `12-overlays.html` | All / On / Off / Has a problem |
| `/app/people` | `dashboard/people` | list-detail | `14-people.html` | All / Moderators / VIPs / Subscribers / Regulars / New |
| `/app/music` | `dashboard/music` | board | `15-music.html` | none |
| `/app/tts` | `dashboard/tts` | board | `16-tts.html` | Overview / Voices / Rules |
| `/app/settings` | `dashboard/settings` | settings | `4-settings.html` | Channel / This device |
| `/app/admin/channels` | `dashboard/admin` | table | `6-table.html` | none |
| `/setup` | `site/setup` | focus | `7-focus.html` | none; steps |
| `/me` | `viewer/home` | board | `8-viewer.html` | none |
| `/app/catalog` | `dashboard/catalog` | none | `9-components.html` | development builds only |

Route names are `dashboard-<slug>` from the view folder (`dashboard-home`, `dashboard-chat`,
`dashboard-admin-channels`); the sidebar shows an entry only when its route name exists. Each page is one slice: its view, its `api/<slug>.ts` queries and mutations from the generated client, its
`i18n/` words, its tests, and a live check signed in against the local bot. A mockup control with no endpoint
is not built as a fake: it shows the designed empty or "not recorded" state with its reason (C11).

## 5. Order

1. Primitives through the CLI, then remove the Google Fonts import the CLI adds (guard: `structure.spec.ts`).
2. The building blocks of section 3, each with a behavior test, shown together on `/app/catalog`.
3. `DashboardLayout` with the sidebar from the page list, the channel switch, sign-in guard and the role landing.
4. The pages, stream-facing first: home, chat, stream, tts, music, people, commands, then the rest.

---

<!-- merged-from: design/spec/frontend-vue-foundation.md | last change 2026-10-13 -->

# Vue dashboard: the foundation plan

Owner words, 2026-10-13 (translated from Dutch; in `.scratch/layout-mockups/inventory/owner-words.md`):
"make sure we really plan everything well ahead, so that we do not have to rewrite 100 API calls
again" and "It has to be performant, it has to be snappy. Things have to react immediately".
Next message: "Vue".

The go, same day: "Can we not better go to Vue right now, take over everything we have decided so far,
and lay the good base from the start?" and "So we go through it page by page, and we just look at what
works well and what does not work well. Until we have worked out every page and every feature. While you
know up front where everything ends up." And why: "Two of my biggest annoyances with Kotlin are the
long build times. And that there is simply no hot reload, so that we can spar quickly".

This plan replaces the KMP verdict in `ui-restructure-research-2026-10-11.md` §9 (keep Kotlin). The
HTML mockups stop here: what they decided moves into the components (V13, V21, V22), and the rest is
decided page by page in the Vue app.

## 1. What we have today (counted 2026-10-13)

| Thing | Count | Source |
|---|---|---|
| API operations in `server/openapi/v1.json` | 883 (710 paths, 1129 schemas) | contract scout |
| Operations with an `operationId` | 0 | contract scout |
| Auth scheme declared in the spec | none (code uses JWT bearer, `Program.cs:317`) | contract scout |
| Hand-written Kotlin API functions | 743, in 70 `Rest*Api` classes | `core/network/` |
| Dashboard pages / routes / sidebar rows | 33 / 56 / 54 | `ShellPage.kt`, `ShellRoute.kt`, `ShellNav.kt` |
| Viewer pages | 6 | `ParticipantNav.kt:50-86` |
| SignalR hubs on the server | 4 (dashboard 15 events, overlay 10, obs 2, admin 3) | `Program.cs:798-801` |
| Hubs the dashboard uses | 2 (dashboard, admin) | `DashboardHubClient.kt`, `AdminHubClient.kt` |
| Translation keys | 6911 per language, 2 languages (en, nl) | `composeResources/values*/` |
| Design components (Compose) | 60 | `core/designsystem/component/` |
| Kotlin files | 958 | `app/composeApp/src` |
| Web first load today | 46 MB | research §9 |
| Vue already in the repo | 23 widget `.vue` files, Vue 3.5.39 pinned | `Content/Widgets/Vendor/README.md` |

## 2. The decisions

Each row is one decision. My recommendation is in the row. Stoney signs the whole table.

| # | Area | Decision | Why |
|---|---|---|---|
| V1 | Framework | Vue 3 + TypeScript (strict) + Vite. Same Vue version as the widgets. | One Vue in the repo. TypeScript catches contract breaks at build time. |
| V2 | Folder | New `dashboard/` folder at the repo root. `app/` stays until every page is moved, then it is deleted. | The live bot keeps a working dashboard during the move. No dual code after the move. |
| V3 | API calls | Types are generated from `server/openapi/v1.json` (`openapi-typescript`). Calls go through one typed fetch client (`openapi-fetch`). Nobody writes a URL or a DTO by hand. | A server change regenerates the types. Every call that breaks shows as a build error. That is the "never rewrite 100 calls" guard. |
| V4 | API calls, one place | Each area has one query file (`dashboard/src/api/<area>.ts`). Pages never call the client directly. A lint rule blocks it. | When an endpoint changes, one file changes. |
| V5 | Backend step before V3 | Declare JWT bearer in the OpenAPI document. Add a test that every operation has a tag. | The spec must say the truth about auth. |
| V6 | Speed engine | TanStack Query for Vue holds all server data. Cache first: a page shows the last known data at once, then refreshes in the background. | Pages open instantly on the second visit. |
| V7 | Instant clicks | Every save is optimistic: the screen changes at once; on an error it rolls back and shows the error. | A click reacts before the server answers. |
| V8 | Live updates | The official `@microsoft/signalr` client. One connection per hub. A hub event writes straight into the query cache. | Live data shows without a refetch. The hand-written Kotlin protocol is not needed in a browser. |
| V9 | Prefetch | Hovering a sidebar row or a summary row loads that page's code and data. | The next page is ready before the click. |
| V10 | Code split | One code chunk per page. The shell loads first. | The first load drops from 46 MB to a few hundred KB. |
| V11 | Long lists | Virtual lists (TanStack Virtual) for chat, people, history and logs. | 10,000 rows scroll as fast as 10. |
| V12 | Components | shadcn-vue (Reka UI primitives) + Tailwind 4. The tokens come from one CSS file, ported from the mockup `tokens.css`. | Same design source as before (shadcn new-york). Accessible primitives for free. |
| V13 | Our own components | Built once from the mockup patterns: page shell, board grid, panel, summary row, detail header with back, inline flow, profile dialog. | One change to a component changes every page. That ends the many-file edits. |
| V14 | Page layout rule | Overview with summary rows; a click opens the detail; advanced goes deeper. One view = one screen. The page never scrolls. | Stoney 2026-10-13 (translated from Dutch): "Too much on one page". |
| V15 | Routing | Vue Router, history mode, the same 33 page slugs and 56 routes. The server sends `index.html` for unknown dashboard paths. | Same links as today. The OAuth `#access_token` fragment no longer fights a hash router. |
| V16 | Auth | Same backend as today: access token in memory only; refresh token in the httpOnly cookie; `client=web`; OAuth returns in the fragment. | No backend change. No token in localStorage. |
| V17 | Translations | vue-i18n. A script converts the 6911 keys per language from the Compose XML to JSON, once, and counts them in and out. One language file loads at a time. | No text in code. Nothing lost in the move. |
| V18 | State outside server data | Pinia, only for UI state (open panels, chosen channel, readability). | Server data has one home (V6). |
| V19 | Desktop | A native webview window around the same web app (no CEF). The choice of shell (Tauri or Photino.NET) is made when the web app is complete. | The app does not depend on the shell. |
| V20 | Three areas, one app | One Vue app, three areas, each with its own layout and its own code chunks. **Site** (`/`): the public website, signed out, prerendered to plain HTML at build time so it loads at once and search engines read it; it replaces `server/.../Assets/landing`. **Viewer** (`/me/...`): the viewer's own view (D4), phone first: balance, TTS voice, pronouns, linked platforms, and per channel now playing, leaderboards, store, games. **Dashboard** (`/app/...`): streamers and moderators, desktop first, dense. Sign-in is shared; after it a streamer or moderator lands in `/app`, a viewer in `/me`. Areas share the API layer, auth, `components/ui`, tokens and translations, never each other's views. The server-HTML pages (voice listener, overlays, widgets) stay server pages. | Stoney 2026-10-13 (translated from Dutch): "we have to have a main website and a user optimized view". A visitor never downloads dashboard code. |
| V21 | Type roles | The shadcn new-york-v4 source sets every size. Card title 16 semibold. Section label, form label and item title 14 medium. Description 14 normal, muted. Page title 20. 12 only for badges, counts, captions and table headers. A title and its description differ by weight and colour, not by size. | Stoney 2026-10-13 (translated from Dutch): "UI rules ... that are standard across the whole internet". Sources: `card.tsx`, `item.tsx`, `field.tsx`. |
| V22 | Grouped lists | Items in one group sit on the muted surface, with a 1 px divider (foreground at 10 %) between them. The group is part of its card, never a floating block. Two inputs that set one thing (for example Limits) are one field with one label. | Stoney 2026-10-13 (translated from Dutch): "a neat divider everywhere and the hierarchy". One component (V13) carries it. |
| V23 | Page map first | Before any page is built, a script-built map puts every feature of `FEATURES-BY-SIDEBAR.md` on one page, one view and one level (overview, detail, advanced). The map is the checklist for the page slices. | Stoney 2026-10-13 (translated from Dutch): "While you know up front where everything ends up." |
| V25 | Connect to any bot | Every client connects to every bot it can reach: a local self-contained bot, a bot on the home network, or the SaaS. The client keeps a list of saved bots and one active bot; the API client takes its base address from the active bot. The bot that serves the page is the first entry. A typed address is cleaned up (trim, no trailing `/`, `http://` when no scheme) and checked with `GET /api/v1/system/status` before it is saved. Sign-in options come from `GET /api/v1/auth/providers`: the OAuth redirect, or a device code that works on any client. How the session is kept sits behind one seam in `api/session/`: the HttpOnly refresh cookie on the web, the OS keychain in the native shell (the server already returns both tokens as JSON to native clients). Finding bots on the home network (`_nomnomz._tcp` mDNS) is native only; a browser cannot do it. An https page cannot reach an http bot (mixed content); the client says so in plain words and offers the bot's own address or the native app. | Stoney 2026-10-13 (translated from Dutch): "I want every client to be able to connect to every server that it can reach. So the native app must be able to connect to a local self-contained bot, a local network, or the SaaS." |
| V24 | Folder layout | Fixed before the first file, in section 2a. The generators set the base (create-vue, shadcn-vue `components.json`); we add only what they lack. | Stoney 2026-10-13 (translated from Dutch): "think carefully about the folder structure ... so that we do not constantly start swapping and switching and renaming and moving". |

## 2a. Folder layout (V24)

One name runs through every layer: the area and the page slug. The dashboard TTS page is route
`/app/tts`, folder `views/dashboard/tts/`, query file `api/tts.ts`, translation keys `dashboard.tts.*`.
Find one, and you find all. The three areas (V20) are `site`, `viewer` and `dashboard`; sign-in lives
in `views/site/login/`.

```
dashboard/
  index.html  package.json  vite.config.ts  tsconfig*.json  eslint.config.ts   (create-vue)
  components.json                        (shadcn-vue init)
  e2e/                                   (create-vue, Playwright)
    gates/       affordance, work, hover, fit, axe (section 4), run on every route
    speed/       the budgets of section 3
  src/
    main.ts  App.vue                     (create-vue)
    router/      index.ts joins the areas; site.ts, viewer.ts, dashboard.ts hold each area's routes,
                 one lazy import per view (V10, V15); guard.ts holds the sign-in guard
    layouts/     SiteLayout.vue, ViewerLayout.vue, DashboardLayout.vue: one per area (V20)
    views/       one folder per area, then one folder per page slug
      dashboard/
        tts/
          TtsView.vue      the page
          route.ts         the page's route constant
          i18n/            en.json, nl.json: only the keys `dashboard.tts.*`, loaded with the page
          components/      parts used by this page only
          __tests__/       (create-vue)
      viewer/    the same shape
      site/      the same shape; login/ lives here
    components/
      ui/        shadcn-vue output; changed only through its CLI
      layout/    our own building blocks (V13, V21, V22): PageShell, BoardGrid, Panel,
                 SummaryRow, DetailHeader, InlineFlow
      shared/    a part used by two or more views (moved here on the second user, not before)
    api/
      client.ts            the one openapi-fetch client
      queryClient.ts       the one TanStack QueryClient and its cache defaults (V6)
      auth.ts              sign-in, refresh, sign-out; the access token lives here, in memory only
      session/             how the refresh token is kept: cookie (web), keychain (native shell) (V25)
      schema.d.ts          generated from server/openapi/v1.json, never edited
      <slug>.ts            the queries and mutations of one area (V4, V6, V7)
    realtime/    dashboardHub.ts, adminHub.ts: hub events write into the query cache (V8)
    stores/      Pinia, UI state only (V18): connections.ts (saved bots, the active bot, V25),
                 channel.ts, panels.ts                         (create-vue)
    composables/ shared use* functions (current channel, optimistic save)
    i18n/        index.ts (loadPage); locales/en.json, nl.json hold only the shared words (`common.*`) (V17)
    styles/      tokens.css (from the mockup tokens), main.css
    lib/         utils.ts holds cn() only, as shadcn-vue requires; a plain function shared by two or
                 more areas gets one file named after its topic (duration.ts, currency.ts)
```

Placement rules:

- A file lives with the one page that uses it. On a second user it moves to `components/shared/`. That
  is the only planned move.
- No `utils`, `helpers` or `misc` file or folder. `lib/utils.ts` is shadcn's fixed name for `cn()`.
  `__tests__/structure.spec.ts` fails on a new one, and on a second export in `lib/utils.ts`.
- Each page owns its route constant in `views/<area>/<slug>/route.ts`. The area file in `router/`
  only lists them. Code names a route through its constant (`loginRoute.name`), never a string.
- Each page owns its words in `views/<area>/<slug>/i18n/`. They load with the page code (`loadPage`),
  so no locale file grows with the app. A word used by two or more areas moves to `common.*`.
  The structure test fails on a key of another page; ESLint (`@intlify/vue-i18n`) fails on a missing
  key and on text written in a template.
- Generated folders (`components/ui/`, `api/schema.d.ts`) are never edited by hand.
- A new top-level folder in `src/` needs a row in this table first.

## 3. Speed budgets (a test fails when one is broken)

| Budget | Limit |
|---|---|
| First load, shell JavaScript (gzip) | 200 KB |
| One page chunk (gzip) | 100 KB |
| Click to visible change (optimistic) | 100 ms |
| Open a page already in the cache | 100 ms to full content |
| Open a new page, first paint | 300 ms; a skeleton shows only after 150 ms |
| Dev loop: save a file to see the change (Vite hot reload, page state kept) | 1 s |
| Dev server cold start | 5 s |

A Playwright test measures these on every page in a production build. A size check runs on every build.

## 4. Gates carried from the mockups

The mockup guards become Playwright tests that run on every route:

- `affordance-check.js` (everything pressable looks pressable);
- `work-check.js` (every control does something);
- the hover check and the fit check (no view scrolls);
- axe accessibility.

The scripts are reused as they are. They are injected into the page.

## 5. Order of work

Each step is one validated slice.

1. Backend: auth scheme in the OpenAPI document (V5). Refresh `v1.json`.
2. `dashboard/` scaffold: Vite, TypeScript, lint rules, tokens, the generated client, the gates and the speed test. No pages yet.
3. Shell. Every building block a page needs exists before the first page, so no page invents its own:
   - sign-in, the refresh cookie, and a client middleware that refreshes once on a 401 and retries (V16);
   - the connect page (V25): saved bots (the serving bot and the official bot `https://api.nomnomz.bot`
     are always listed and cannot be forgotten), a typed address with its status check, the sign-in options of the
     chosen bot, the device code, and the "cannot reach" states;
   - server, for a dashboard on another origin than its bot (V25): OAuth may return to an allow-listed client
     origin (`Cors:Origins`), and the refresh cookie is `SameSite=None; Secure` only for such an origin;
   - TanStack Query wired in `main.ts`; sign-out clears the cache (V6);
   - `composables/useOptimisticSave`: change the cache at once, roll back and report on an error (V7);
   - `realtime/`: both hubs connected after sign-in, events written into the query cache (V8);
   - prefetch on hover: the route chunk and the page's first query (V9);
   - translation keys checked: ESLint fails on a key missing from the locale files (V17);
   - Pinia stores for the chosen channel and the open panels (V18);
   - the role landing: a streamer or moderator lands in `/app`, a viewer in `/me` (V20);
   - `DashboardLayout` with the sidebar from the page list and the channel switch; `ViewerLayout`; the site home;
   - the error inbox in the frame: every actionable error shows outside the page and links to its fix;
   - loading: a skeleton only after 150 ms; empty and error states as shared components.
4. Translations converted (V17), with a count check. The script writes each key into its page's `i18n/` file by the page map, and into `common.*` when two or more areas use it.
5. Shared components (V13, V21, V22), shown on one catalogue page that runs the same gates. The component set,
   the page-to-route map and the build order are in `frontend-vue-components.md`. Traps found so far:
   - every `shadcn-vue add` puts a Google Fonts import back into `main.css`; remove it (guard: `structure.spec.ts`);
   - CLI parts carry English screen-reader labels; callers hide them (same guard, rules in the components spec);
   - a `Select` item list needs a `SelectGroup` around its items;
   - sign-in from a plain-http LAN address has no secure context, so the client uses the device code flow there;
   - the Vite dev server forwards the API with `xfwd`, so the bot sees the browser's origin.
6. The page map (V23).
7. Pages, one slice each, stream-facing first: Home, Chat, Stream, TTS, Music, People, Commands, then the rest of the 33. Stoney walks each page in the running app; what does not feel right is fixed in the component, so every page gets it.
8. The server serves `dashboard/` in place of the Wasm app. Delete `app/`.
9. Desktop shell (V19).

## 6. Docs that change when this is signed

- `CLAUDE.md`: 5 lines name Compose, KMP, `jvmTest` or `compileKotlinWasmJs`.
- `.claude/docs/reference/`: 28 lines in 8 files.
- `spec/frontend*.md`: 70 lines in 6 files. `frontend.md` is replaced by this file.
- `SHORTCOMINGS-EXECUTION-PLAN.md`: the Kotlin-only slices (S-KMP-FONTS, S-KMP-CMP112, S-KMP-FALLBACK, S-KMP-A11Y) close as replaced. The `ApiContractTest` lines in acceptance criteria become "the generated types build".
- `ui-restructure-research-2026-10-11.md` §9: marked as replaced by this plan.

---

<!-- merged-from: design/spec/frontend-vue-page-map.md | last change 2026-10-13 -->

# Vue dashboard: the page map (V23)

This file puts every feature of `FEATURES-BY-SIDEBAR.md` on one page, one view and one level.
It is the checklist for the page slices. Decision V23 in `frontend-vue-foundation.md` asks for it.
The script `scripts/check-page-map.py` proves the coverage. Run it after every edit of this file.

## How to read it

- The feature is the bold page or tab name in a table of `FEATURES-BY-SIDEBAR.md`. It is copied word for word.
- The routes are the 16 routes of section 4 in `frontend-vue-components.md`.
- Level `overview` means the first thing you see when the route opens.
- Level `detail` means one click in: a tab, a panel or a dialog.
- Level `advanced` means behind a section, a nav row or a "more options" control.
- The mockup column names the file in `.scratch/layout-mockups/` and the element.
- "nav row, view not drawn" means the mockup lists the name in its side navigation, but no view is drawn for it yet.
- The endpoint column is the method and path from `server/openapi/v1.json`. It shows one endpoint that feeds the view. A page needs more calls than the one shown.
- "no endpoint" means `v1.json` has nothing for it. The page shows the designed empty state with its reason (C11). It is never faked.
- A feature that fits no route is in the last table, "Not placed".

## /app (Home)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Home | dashboard/home, live and offline states | overview | `1-board.html` header, "Review queue", "Needs attention", "Quick actions", "Ready for the next stream" | `GET /api/v{version}/dashboard/{channelId}/stats` |

## /app/chat (Chat)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Chat | dashboard/chat, One channel / All my channels | overview | `3-live-split.html` tabs "One channel" and "All my channels", "Chat modes", "Mod tools" | `GET /api/v{version}/channels/{channelId}/chat/messages` |

## /app/stream (Stream)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Stream | dashboard/stream, Stream info / Run the stream / History | overview | `10-stream.html` tabs "Stream info", "Run the stream", "History", "Ad breaks", "Stream markers" | `GET /api/v{version}/channels/{channelId}/stream` |

## /app/analytics (Analytics)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Analytics | dashboard/analytics, Overview and six more tabs | overview | `11-analytics.html` tabs "Overview", "Cause and effect", "What chat likes", "One stream", "Streams", "Chat", "Community" | `GET /api/v{version}/channels/{channelId}/analytics/channel/summary` |

## /app/commands (Commands)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Commands | dashboard/commands, Custom / Built-in | overview | `2-list-detail.html` list, "Response", "Who and where", "More options: cooldown" | `GET /api/v{version}/channels/{channelId}/commands` |

## /app/pipelines/:id (Pipelines)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Pipelines | dashboard/pipelines, Steps / Runs | detail | `5-workbench.html` "Starts from", "Step by step", "Test runs", "Last test run" | `GET /api/v{version}/channels/{channelId}/pipelines` |

## /app/scripts (Scripts)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Scripts | dashboard/scripts, All / On / Off / Failed | advanced | `13-scripts.html` "Scripts" list, "Open in editor", "Test", "Runs", "Console" | `GET /api/v{version}/code-scripts` |

## /app/overlays (Overlays)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Overlays | dashboard/overlays, All / On / Off / Has a problem | detail | `12-overlays.html` "Overlays" list, "Live preview", "Health", "Settings" | `GET /api/v{version}/channels/{channelId}/widgets` |

## /app/people (People)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Viewers | dashboard/people, All / Moderators / VIPs / Subscribers / Regulars / New | overview | `14-people.html` "Search people" list and the profile panel | `GET /api/v{version}/channels/{channelId}/community` |

## /app/music (Music)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Music | dashboard/music | overview | `15-music.html` "Now playing", "Request queue", "Request rules", "History" | `GET /api/v{version}/channels/{channelId}/music/now-playing` |

## /app/tts (TTS)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| TTS | dashboard/tts, Overview / Voices / Rules | overview | `16-tts.html` tabs "Overview", "Voices", "Rules", "Spoken history", "Word filter and pronunciation" | `GET /api/v{version}/channels/{channelId}/tts/config` |

## /app/settings (Settings)

| Feature | View / tab | Level | Mockup element | Endpoint |
|---|---|---|---|---|
| Settings | dashboard/settings, Channel tab, section Bot basics | overview | `4-settings.html` tabs "Channel" and "This device", nav rows "Bot basics", "Bot personality", "Your data", "Channel management" | `GET /api/v{version}/channels/{channelId}/settings/basics` |
| Features | dashboard/settings, Channel tab, section Features | detail | `4-settings.html` nav row "Features" (nav row, view not drawn) | `GET /api/v{version}/channels/{channelId}/features` |
| Integrations | dashboard/settings, Channel tab, section Integrations | detail | `4-settings.html` nav row "Integrations" (nav row, view not drawn); `1-board.html` "Connections" shows the status | `GET /api/v{version}/channels/{channelId}/integrations` |
| Discord | dashboard/settings, Channel tab, section Discord | advanced | `4-settings.html` nav row "Discord" (nav row, view not drawn) | `GET /api/v{version}/channels/{channelId}/discord/connections` |
| Supporters | dashboard/settings, Channel tab, section Supporter sources | advanced | `4-settings.html` "Supporter sources", "Sources", "Last deliveries", "Test delivery" | `GET /api/v{version}/supporters/connections` |
| Federation | dashboard/settings, Channel tab, section Federation | advanced | `4-settings.html` nav row "Federation" (nav row, view not drawn) | `GET /api/v{version}/federation/peers` |
| API & devices | dashboard/settings, Channel tab, section API & devices | advanced | `4-settings.html` "API & devices", "Tokens and devices", "Pair a device" | `GET /api/v{version}/channels/{channelId}/automation/tokens` |
| Webhooks | dashboard/settings, Channel tab, section Webhooks | advanced | `4-settings.html` nav row "Webhooks" (nav row, view not drawn) | `GET /api/v{version}/channels/{channelId}/webhooks/inbound` |
| Custom Events | dashboard/settings, Channel tab, section Custom event feeds | advanced | `4-settings.html` nav row "Custom event feeds" (nav row, view not drawn) | `GET /api/v{version}/custom-data-sources` |

## /app/admin/channels (Platform Admin: Channels)

No feature of `FEATURES-BY-SIDEBAR.md` lives here. Platform Admin is outside the management sidebar.
The mockup is `6-table.html`.

## /setup (First-time setup)

No feature of `FEATURES-BY-SIDEBAR.md` lives here. The setup wizard is outside the management sidebar.
The mockup is `7-focus.html`. The credentials it asks for belong to Integrations, which is placed on /app/settings.

## /me (Viewer home)

No feature of `FEATURES-BY-SIDEBAR.md` lives here. The viewer shell is outside the management sidebar.
The mockup is `8-viewer.html`.

## /app/catalogue (Component catalogue)

No feature lives here. Development builds only. The mockup is `9-components.html`.

## Not placed

These features have no route and no drawn page yet. The reason says what is missing.
The proposed home is where the page builder should put it once a mockup exists. Stoney decides.

| Feature | Reason | Proposed home | Endpoint |
|---|---|---|---|
| Deck | No mockup and no route. `1-board.html` "Quick actions" shows only a few buttons. The button layout has no storage endpoint. | New route /app/deck; Home shows the top 8 | no endpoint |
| OBS | No mockup and no route. Only the connection is drawn, in Integrations. | New route /app/obs | `GET /api/v{version}/channels/{channelId}/obs/state` |
| VTube Studio | No mockup and no route. | New route /app/vtube-studio | `GET /api/v{version}/channels/{channelId}/vts/inventory` |
| Event Responses | No mockup and no route. `1-board.html` shows only a count ("15 event responses on"). | New route /app/event-responses | `GET /api/v{version}/channels/{channelId}/event-responses` |
| Triggers & Timers | No mockup and no route. `1-board.html` has a timers dialog that only switches timers on and off. | New route /app/triggers | `GET /api/v{version}/channels/{channelId}/timers` |
| Library | No mockup and no route. `2-list-detail.html` draws only a sound picker inside the command editor. | New route /app/library | `GET /api/v{version}/sound-clips` |
| Gallery | No mockup and no route. Only `index.html` lists it. | New route /app/gallery | `GET /api/v{version}/channels/{channelId}/platform-templates` |
| Overview | The People mockup has no overview tab. `1-board.html` "Review queue" shows a small part. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/stats` |
| Queue | The People mockup has no queue tab. `1-board.html` "Review queue" shows the held messages. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/automod/queue` |
| History | The People mockup has no history tab. The viewer card shows one person only. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/history` |
| Rules | The People mockup has no rules tab. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/moderation/rules` |
| Roles (with Individual permissions) | The People mockup has no roles tab. `4-settings.html` has an old "Permissions" nav row. | Tab on /app/people | `GET /api/v{version}/channels/{channelId}/roles` |
| Channel Points | No mockup and no route. `1-board.html` has a rewards dialog that only switches rewards on and off. | New route /app/channel-points | `GET /api/v{version}/channels/{channelId}/rewards` |
| Economy | No mockup and no route. | New route /app/economy | `GET /api/v{version}/channels/{channelId}/economy/config` |
| Games | No mockup and no route. | New route /app/games | `GET /api/v{version}/channels/{channelId}/games/sessions` |
| Giveaways | No mockup and no route. | New route /app/giveaways | `GET /api/v{version}/giveaways` |
| Media Share | No mockup and no route. Only `index.html` lists it. | New route /app/media-share | `GET /api/v{version}/media-share/queue` |

---

<!-- merged-from: design/spec/community-dashboard.md | last change 2026-09-30 -->

# Community & Dashboard — Interface Specification

Implementable spec for **two aggregation surfaces**: the **community/viewer** surface
(`CommunityController` — chatters/followers/subscribers/VIPs/moderators from real Twitch data, viewer detail
folding analytics + standing + role + recent activity) and the **dashboard home** surface
(`DashboardController` — live-stream summary, today's stats, recent activity feed, top viewers/earners, active
health signals). Both **own no schema, no domain events and no persisted writes** — they compose existing read models, live provider reads, and
the journal. The one action they carry, the dashboard's **activity replay** (§3.5), is presentation-only: it re-plays a past event's chat, TTS and overlay output and persists nothing. Code from this directly.

Source of truth: the read models these controllers aggregate are owned by their respective specs —
`twitch-helix.md` (live Helix chatters/followers/subs/VIPs/moderators reads), `analytics.md` (Domain **M**
projections: M.1 `ViewerProfiles`, M.7 `ViewerEngagementDaily`, M.8 `ChannelAnalyticsDaily`), `roles-permissions.md`
(B.2 `ChannelCommunityStandings`, B.1 `ChannelMemberships`), `event-store.md` (O.1 `EventJournal` filtered read),
`economy.md` (L.1–L.3 leaderboards). Library choices: `2026-06-16-stack-and-dependencies.md`. Conforms to the
resolved cross-cutting decisions in `2026-06-16-decisions-resolved.md`. These two controllers exist
today as thin shells; this spec gives them a typed service layer over the now-owned read models (replacing the
ad-hoc Helix/DbContext calls the legacy shells made).

## Binding conventions (every signature below obeys these)

- Namespace root `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way
  (never `.Result`/`.Wait`).
- Fallible operations return `Result` / `Result<T>` (`NomNomzBot.Application.Common.Models`). Never null,
  never throw for expected failure. Error codes reuse `BaseController.ResultResponse`'s known set
  (`NOT_FOUND`, `VALIDATION_FAILED`, `FORBIDDEN`, `FEATURE_DISABLED`, `RATE_LIMITED`, …) plus the Helix-surfaced
  codes these services propagate unchanged from `ITwitchHelixClient` (`missing_scope`, `no_token`,
  `rate_limited`, `not_found`).
- **Tenant key `BroadcasterId` is `Guid`** (locked schema §1.1 — `ITenantScoped.BroadcasterId` widened
  `string`→`Guid`). Viewer/user ids are internal `Guid`; Twitch ids are indexed `string` attribute columns,
  never keys — surfaced on DTOs as `*TwitchUserId` strings.
- **No new schema, no new surrogate PKs.** Neither service persists anything (§1 states this explicitly); both
  are pure aggregation over read models owned elsewhere. No `IUnitOfWork` write, no soft-delete concern.
- Repository / `IApplicationDbContext` reads only; no raw `DbContext` in controllers — the read services hold
  the queries. List endpoints page via `PageRequestDto` → `PaginationParams` and return `PagedList<T>` from
  services (rendered as `PaginatedResponse<T>`). **Live Helix lists** (chatters/followers/subscribers) page
  through Twitch's own cursor — these services translate `PaginationParams` ↔ the Helix `TwitchPageRequest`
  cursor (§3.3) so the controller surface stays uniform.
- `[VC:enum]` read columns surface as their domain enum on the DTO (`CommunityStanding`, `ManagementRole`).
- Responses are `StatusResponseDto<T>` or `PaginatedResponse<T>`; serialized **Newtonsoft.Json**.
- Controllers: `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/...")]`, `[Authorize]`, inherit
  `BaseController`, return through `ResultResponse` / `GetPaginatedResponse`.
- DI via typed interfaces (NO MediatR, no Roslyn). The single injected clock is `TimeProvider`
  (`platform-conventions.md` §3.11) — drives the channel-local "today" boundary for the dashboard's daily
  stats; never `DateTimeOffset.UtcNow`.

---

## 1. Entities

**None new — both services own zero schema.** They persist nothing; everything they return is folded
from tables and read models owned by other specs, or read live from Helix. No table, column, PK, projection, or
soft-delete filter is introduced here. The complete set of read dependencies (never mutated by this subsystem):

| Read dependency | Owner spec | What this subsystem reads from it |
|---|---|---|
| Live chatters / followers / subscribers / VIPs / moderators — **target: provider-fanned** (Twitch Helix + Kick + YouTube), merged under one viewer identity (`UserIdentity`). **Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.** | `twitch-helix.md` §3.2–3.4 + the Kick/YouTube providers (`platform-identity.md`) | The community lists — Twitch leg (built): `ChatAssets.GetChattersAsync`, `Channels.GetChannelFollowersAsync`, `Subscriptions.GetBroadcasterSubscriptionsAsync`, `Moderators.GetVipsAsync`, `Moderators.GetModeratorsAsync`; Kick/YouTube legs via their provider clients (not built yet; real platform data only; **no seed/fake list, ever**) |
| Live channel/stream state | `twitch-helix.md` §3.2 | `GetChannelInformationAsync` / `GetStreamAsync` for the dashboard live-summary widget |
| **M.1 `ViewerProfiles`** (per-viewer aggregate) | `analytics.md` §3.2 | `IViewerAnalyticsService.GetProfileAsync` — the viewer detail's lifetime totals, first/last seen, follower/sub flags |
| **M.7 `ViewerEngagementDaily`** | `analytics.md` §3.2 | viewer-detail engagement series (optional drill-down range) |
| **M.8 `ChannelAnalyticsDaily`** | `analytics.md` §3.3 | `IChannelAnalyticsService.GetSummaryAsync` / `GetTopViewersAsync` — dashboard "today's stats" + top viewers |
| **B.2 `ChannelCommunityStandings`** | `roles-permissions.md` §3.5 | `ICommunityStandingService.GetStandingAsync` — viewer detail's `CommunityStanding` |
| **B.1 `ChannelMemberships`** | `roles-permissions.md` §3.4 | `IRoleResolver.ResolveAccessAsync` — viewer detail's `ManagementRole` (+ full plane breakdown) |
| **O.1 `EventJournal`** (filtered read) | `event-store.md` §3.1 | `IEventJournal.QueryAsync(EventJournalQuery)` → `PagedList<EventRecord>` — viewer recent-activity + dashboard recent-activity feed |
| **L.1–L.3 leaderboards** | `economy.md` §3.8 | `IEconomyLeaderboardService.GetRankingAsync` — dashboard "top earners" widget |

> The legacy `CommunityController`/`DashboardController` reached into `ITwitchApiService` and `DbContext`
> directly. This spec repoints them at the **owned** read services above; the controllers themselves never touch
> Helix or EF directly (the read services do).

---

## 2. Domain events

**None.** Both services are pure read-side aggregators — no state change, so nothing to emit (consistent with
`analytics.md` §2 and `event-store.md` §2: read surfaces do not invent per-action events). Live dashboard
freshness is pushed by the **existing** `DashboardHub` (SignalR), driven by the projections and event handlers
that already journal their own events — this subsystem neither owns nor extends that hub's event vocabulary; it
serves the REST read snapshot the dashboard loads on open and the hub keeps fresh.

---

## 3. Service interfaces

Interfaces in `NomNomzBot.Application/Contracts/Community/` and `NomNomzBot.Application/Contracts/Dashboard/`;
implementations in `NomNomzBot.Infrastructure/Services/Community/` and `.../Services/Dashboard/`. Every fallible
op returns `Result`/`Result<T>`. Neither service calls Helix or EF directly for anything another spec owns — they
**compose** the typed read services in §1. No method persists anything; the replay action (§3.5) is presentation-only.

### 3.1 `ICommunityService` — viewer/community surface

```csharp
namespace NomNomzBot.Application.Contracts.Community;

public interface ICommunityService
{
    // Live present-viewer list (Helix chatters). Maps PaginationParams to the Helix cursor (§3.3); each item
    // is enriched with the local CommunityStanding/ManagementRole if the viewer is known locally (else
    // Everyone / null). missing_scope (moderator:read:chatters) propagates unchanged — NOT a silent empty list.
    Task<Result<PagedList<CommunityMemberDto>>> ListChattersAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live followers (Helix), newest first, paged via the Helix cursor. Enriched as above.
    Task<Result<PagedList<CommunityMemberDto>>> ListFollowersAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live subscribers (Helix). Requires channel:read:subscriptions — propagates missing_scope (closes the
    // "subscriber count always 0" silent-failure). Each item carries Tier/IsGift from the Helix DTO.
    Task<Result<PagedList<CommunitySubscriberDto>>> ListSubscribersAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live VIPs (Helix GetVipsAsync — single page of up to 100, returned as one PagedList page).
    Task<Result<PagedList<CommunityMemberDto>>> ListVipsAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // Live moderators (Helix GetModeratorsAsync). Same shape as VIPs.
    Task<Result<PagedList<CommunityMemberDto>>> ListModeratorsAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);

    // One viewer's full detail: the analytics ViewerProfile (M.1) + resolved CommunityStanding (B.2) +
    // ManagementRole / plane breakdown (B.1 via IRoleResolver) + the viewer's recent activity (EventJournal
    // rows where ActorUserId == viewer, newest first, capped). NOT_FOUND if the viewer never appeared in this
    // channel (no ViewerProfile anchor). Composes IViewerAnalyticsService + ICommunityStandingService +
    // IRoleResolver + IEventJournal — never re-derives any of them.
    Task<Result<ViewerDetailDto>> GetViewerAsync(Guid broadcasterId, Guid viewerUserId, int recentActivityLimit = 25, CancellationToken ct = default);
}
```

### 3.2 `IDashboardService` — dashboard home aggregation

```csharp
namespace NomNomzBot.Application.Contracts.Dashboard;

public interface IDashboardService
{
    // The full dashboard-home snapshot in one call (the page-open payload): live-stream summary + today's
    // stats + recent activity feed + top viewers + top earners + active health signals. Each sub-section is best-effort
    // and degrades independently (§3.4): a missing-scope or rate-limited Helix leg yields a null LiveStream
    // with a Degraded note rather than failing the whole snapshot. Returns Result.Failure only on a hard
    // tenant/authorization fault.
    Task<Result<DashboardSnapshotDto>> GetSnapshotAsync(Guid broadcasterId, CancellationToken ct = default);

    // Just the live-stream + today's-stats header (cheap, polled more often than the full snapshot).
    Task<Result<DashboardSummaryDto>> GetSummaryAsync(Guid broadcasterId, CancellationToken ct = default);

    // The channel-wide recent activity feed (EventJournal rows for this tenant, newest first, paged).
    // Distinct from the viewer-scoped feed in ICommunityService.GetViewerAsync (which filters by ActorUserId).
    Task<Result<PagedList<ActivityItemDto>>> GetRecentActivityAsync(Guid broadcasterId, PaginationParams paging, CancellationToken ct = default);
}
```

### 3.3 Helix-cursor ↔ `PaginationParams` mapping (the one mechanical decision)

Helix list reads (`GetChattersAsync`, `GetChannelFollowersAsync`, `GetBroadcasterSubscriptionsAsync`) page by an **opaque cursor**
(`TwitchPageRequest.After`), not by `(page, pageSize)`. To keep the controller surface uniform with the locally
paged endpoints, `ICommunityService` treats `PaginationParams.PageSize` as the Helix `first` and accepts the
opaque Helix `After` cursor as the page token, surfacing the next cursor on the `PagedList` so the dashboard can
request the next page. `PagedList<T>.TotalCount` carries Helix's reported `Total` where Twitch provides it
(followers/subs) and is `-1` ("unknown, cursor-driven") for chatters (Twitch reports no total for the chatter
list). VIPs/moderators are bounded single-page Helix reads and return one `PagedList` page. This is the only
adaptation; no Helix call is re-implemented here (all go through `ITwitchHelixClient`, `twitch-helix.md`).

### 3.4 Degradation & enrichment rules (binding behavior)

- **No fake data — hard rule.** Every community list comes from live provider reads — target: fanned across the channel's
  platform connections (Twitch Helix + Kick + YouTube) and merged under one viewer identity. **Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.** A provider failure
  surfaces as a `Result.Failure(ErrorCode)` (or, for the dashboard snapshot's best-effort legs, a `Degraded` note +
  null section) — **never** a fabricated viewer/subscriber/follower list. `missing_scope` is propagated, not masked.
- **Enrichment is a left-join, never a gate.** A Helix chatter/follower with no local `ViewerProfile`/standing
  row is still returned (standing `Everyone`, `ManagementRole` null) — the community list is the Twitch truth,
  decorated where local data exists, not filtered to locally-known users.
- **Dashboard snapshot is best-effort per section.** `GetSnapshotAsync` composes five independent reads; any one
  failing (Helix scope/rate-limit, an empty leaderboard) nulls that section with a typed `Degraded` reason and
  the rest still render. Only a tenant/authorization fault fails the whole call.
- **Recent activity is journal-sourced, display-safe.** Feed items are projected from `EventRecord` to a thin
  `ActivityItemDto` (type token, actor display snapshot, occurred-at, a short summary) — the raw `PayloadJson`
  and any `[PII-hash]`/encrypted payload fields are **never** surfaced through these read endpoints; only the
  already-display-safe snapshot fields the journal carries are mapped.

### 3.5 Activity replay — `IActivityReplayService` (presentation-only)

`NomNomzBot.Application/Dashboard/Services/IActivityReplayService.cs`; implementation `NomNomzBot.Infrastructure/Dashboard/Replay/ActivityReplayService.cs`, bound by the `I<X>Service` convention. It lets a moderator re-run a past activity-feed event the way viewers experienced it (e.g. to re-test an alert, or to replay one a stream missed).

```csharp
namespace NomNomzBot.Application.Dashboard.Services;

public interface IActivityReplayService
{
    // NOT_FOUND when the event can neither be rebuilt from the event journal nor has a captured overlay alert.
    Task<Result<ActivityReplayResult>> ReplayAsync(Guid broadcasterId, string channelEventId, CancellationToken ct = default);
}

public sealed record ActivityReplayResult(int EventsReplayed, int ChatMessagesSent, int TtsQueued, int OverlaysShown, int WidgetsNotified);
```

Design (binding):

- **Source.** An activity row's id **is** the domain event's `EventId`, which the journal keeps as `EventJournal.EventId`. `JournaledDomainEventReader` rebuilds the event from its journal row.
- **It re-runs the full event response — chat + TTS + overlay.** The rebuilt event goes to the event type's alert handler through `IEventResponsePresenter.ReplayAsync`. That is the handler's own presentation half: the same variables, the same response key and the same `IEventResponseExecutor` the live event used. So the bot's chat reply, the queued TTS and the overlay response all run again. After that, `IRenderedAlertReplayer` re-sends the captured overlay alert payloads to the subscribed widgets. When the replayed response queued its own TTS, the captured utterance is skipped, so the line is spoken once.
- **Gift-bomb chains.** A `GiftSubscriptionEvent` replays as its whole chain: the gifter's line, then each named recipient's line in announcement order (`GiftBombChainResolver` finds the recipients). The steps run one after another, in the original order. `EventsReplayed` is 1, or 1 + the recipients.
- **It never runs currency, loyalty or reward services.** By construction it never publishes the event on the bus, never calls a handler's `HandleAsync` (which would log the activity row and run the handler's other work, e.g. the watch-streak upsert), and never reaches any currency, loyalty-point, reward-fulfilment, counter, stats or hype-train service. It writes no activity row and no journal row. The only side effects are the presentation outputs a viewer saw: real bot chat lines, queued TTS and overlay pushes.
- **Truthful counts.** Every count in `ActivityReplayResult` is real work done. `0` is a valid outcome (the response is disabled, or every subscribed widget was removed since the alert fired); it is never dressed up as a full success.
- **Gate.** `dashboard:replay` at the Moderator floor (`ActionDefinitionSeeder`), plus the `WriteExpensive` rate-limit policy, because a replay sends real chat and TTS.

---

## 4. DTOs / contracts

Responses in `NomNomzBot.Application/Contracts/Community/` and `.../Contracts/Dashboard/`, serialized
**Newtonsoft.Json**. Cross-spec types (`ViewerProfileDto`, `ResolvedAccessDto`, `LeaderboardEntryDto`,
`ChannelAnalyticsSummaryDto`, `TopViewerDto`, `TwitchSubscriberDto`) are **referenced, not redefined** — they
live in their owner specs.

### Community responses

```csharp
namespace NomNomzBot.Application.Contracts.Community;

// One row in a community list (chatters/followers/VIPs/mods). Helix identity + local enrichment.
public sealed record CommunityMemberDto(
    Guid? UserId,                    // internal id when the viewer is known locally; null if Helix-only
    string TwitchUserId,             // Helix is the source of truth for identity
    string Login,
    string DisplayName,
    CommunityStanding Standing,      // resolved B.2 standing; Everyone when unknown locally
    ManagementRole? Role,            // resolved B.1 role; null when not a manager
    bool IsFollower,
    bool IsSubscriber);

// Subscriber list row — adds the Helix subscription facts.
public sealed record CommunitySubscriberDto(
    Guid? UserId,
    string TwitchUserId,
    string Login,
    string DisplayName,
    string Tier,                     // "1000" | "2000" | "3000"
    bool IsGift,
    string? GifterTwitchUserId,
    CommunityStanding Standing,
    ManagementRole? ManagementRole);

// The viewer-detail composite. Each block is the owner spec's type, referenced not redefined.
public sealed record ViewerDetailDto(
    ViewerProfileDto Profile,                          // analytics.md M.1
    CommunityStanding CommunityStanding,               // roles-permissions.md B.2
    ManagementRole? ManagementRole,                    // roles-permissions.md B.1
    ResolvedAccessDto Access,                          // roles-permissions.md — full plane breakdown
    IReadOnlyList<ActivityItemDto> RecentActivity);    // EventJournal rows for this viewer, newest first
```

### Dashboard responses

```csharp
namespace NomNomzBot.Application.Contracts.Dashboard;

// A display-safe projection of one EventJournal row (event-store.md EventRecord) — never the raw payload.
public sealed record ActivityItemDto(
    Guid EventId,
    string EventType,                // e.g. "channel.follow", "reward.redeemed"
    string? ActorDisplayName,        // already-display-safe snapshot; null for system events
    string? ActorTwitchUserId,
    string Summary,                  // short human-readable line built from the type + safe snapshot fields
    DateTime OccurredAt);

// Live stream/channel header (from Helix; null section when Helix leg is degraded).
public sealed record LiveStreamSummaryDto(
    bool IsLive,
    string? Title,
    string? GameName,
    int ViewerCount,
    DateTime? StartedAt,
    int FollowerCount,
    int SubscriberCount);

// "Today's stats" — the channel-local current-day slice of M.8 (analytics.md ChannelAnalyticsSummaryDto folded
// to a single day). Referenced shape, surfaced as the dashboard's today block.
public sealed record DashboardSummaryDto(
    LiveStreamSummaryDto? LiveStream,                  // null + Degraded note if Helix leg failed
    ChannelAnalyticsSummaryDto? Today,                 // analytics.md — today's M.8 summary; null if unavailable
    IReadOnlyList<DashboardSectionNote> Degraded);     // per-section degradation reasons (empty = all healthy)

// The full page-open snapshot.
public sealed record DashboardSnapshotDto(
    LiveStreamSummaryDto? LiveStream,
    ChannelAnalyticsSummaryDto? Today,                 // analytics.md M.8 today summary
    IReadOnlyList<ActivityItemDto> RecentActivity,     // newest-first, capped
    IReadOnlyList<TopViewerDto> TopViewers,            // analytics.md — top viewers (today/range)
    IReadOnlyList<LeaderboardEntryDto> TopEarners,     // economy.md — currency leaderboard ranking
    IReadOnlyList<DashboardHealthSignalDto> HealthSignals,  // active health signals (see below)
    IReadOnlyList<DashboardSectionNote> Degraded);

// An active health signal surfaced on the dashboard — composed from existing health/connection signals, NOT a
// new store. Sourced from the integration-connection health the dashboard already observes (e.g. a Twitch
// needs_reauth / missing-scope state, a paused projection). Read-only; no health-signal table is introduced.
// (Not an "alert" — alerts are the on-air viewer-facing notifications produced by event responses.)
public sealed record DashboardHealthSignalDto(
    string Kind,                     // "twitch_reauth" | "missing_scope" | "projection_paused" | ...
    string Severity,                 // "info" | "warning" | "error"
    string Message,
    string? ActionHint);             // e.g. "Reconnect Twitch" — a UI affordance hint, not a route

public sealed record DashboardSectionNote(
    string Section,                  // "live_stream" | "today" | "top_earners" | ...
    string Reason);                  // e.g. "missing_scope", "rate_limited", "feature_disabled"

// The outcome of POST /activity/{eventId}/replay (§3.5) — what the replay actually re-performed. Declared on
// DashboardController and mapped from the service's ActivityReplayResult (same five fields).
public sealed record ReplayActivityResultDto(
    int EventsReplayed,              // 1, or 1 + each named recipient of a gift bomb
    int ChatMessagesSent,            // chat lines the bot sent through its normal send path
    int TtsQueued,                   // TTS utterances the replayed responses queued
    int OverlaysShown,               // overlay-type event responses pushed to the overlay
    int WidgetsNotified);            // widget pushes of the captured alert payloads
```

> `DashboardHealthSignalDto` composes signals the platform already produces (Twitch connection status from
> `IntegrationConnections`, paused/faulted projections from `IProjectionRunner` checkpoints); it owns **no**
> storage — the dashboard derives health signals on the fly from existing health reads.

---

## 5. Controller endpoints

Two controllers under `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, inherit `BaseController`,
`[Authorize]`, route through `ResultResponse`/`GetPaginatedResponse`. Channel `{channelId}` resolves to
`Guid broadcasterId` via tenant middleware + `IChannelAccessService` (Gate-1; caller must control the channel).

**Role gate** (schema B.3 `ActionDefinitions`). Both surfaces are **management**-plane dashboard data: every route
is a read except the presentation-only activity replay. **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). **Gate-2** =
`IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route
floor before the service call (403 `FORBIDDEN` below floor). Keys are seeded global `ActionDefinitions` (added to
`roles-permissions.md` §7.1 — see §7 deltas below); a broadcaster may raise a floor via `ChannelActionOverride`
but not below the seeded `FloorLevel`. Effective level = `MAX(community standing, management role, active permit
grant)`.

### CommunityController — `api/v{version}/channels/{channelId}/community`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/chatters` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/followers` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/subscribers` | `PageRequestDto` | `PaginatedResponse<CommunitySubscriberDto>` | management / Moderator · `community:read` |
| GET | `/vips` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/moderators` | `PageRequestDto` | `PaginatedResponse<CommunityMemberDto>` | management / Moderator · `community:read` |
| GET | `/viewers/{viewerUserId}` | `?recentActivityLimit=` | `StatusResponseDto<ViewerDetailDto>` | management / Moderator · `community:read` |

### DashboardController — `api/v{version}/channels/{channelId}/dashboard`

| Verb | Route | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<DashboardSnapshotDto>` | management / Moderator · `dashboard:read` |
| GET | `/summary` | — | `StatusResponseDto<DashboardSummaryDto>` | management / Moderator · `dashboard:read` |
| GET | `/activity` | `PageRequestDto` | `PaginatedResponse<ActivityItemDto>` | management / Moderator · `dashboard:read` |
| POST | `/activity/{eventId}/replay` | — | `StatusResponseDto<ReplayActivityResultDto>` | management / Moderator · `dashboard:replay` (write-expensive rate tier) |

`POST /activity/{eventId}/replay` re-runs one past activity event's full response (chat + TTS + overlay), including a gift bomb's whole chain, and never runs currency, loyalty or reward services (§3.5). `eventId` is the activity row's id (the journal `EventId`). It fails with `NOT_FOUND` when there is neither a stored event nor a captured alert to replay. As built, `DashboardController` is routed `api/v{version}/dashboard/{channelId}/…`, so the replay route is `POST api/v{version}/dashboard/{channelId}/activity/{eventId}/replay`.

A Helix-sourced read that hits a missing scope returns `403`/`409`/`429` problem-details by error code
(`missing_scope`→403, `no_token`→409, `rate_limited`→429, `not_found`→404) for the dedicated community list
endpoints; the **dashboard** snapshot/summary endpoints instead degrade per section (§3.4) and return `200` with
`Degraded` notes, because the page must render even when one widget's source is unavailable.

---

## 6. Pipeline actions

**None.** Both subsystems are HTTP aggregation surfaces (read-only apart from the presentation-only replay, §3.5) — they expose no pipeline action and no
template variable. (Community/standing data consumed inside pipelines is read via the owner services'
template-variable helpers, not added here.)

---

## 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`, "Application services" block — **scoped** (per-request,
read-only; they compose other scoped read services). No projection registration (these own no read model), no
`ICommandAction`, no deployment-profile adapter pair (pure read aggregation, identical on self-host and SaaS).

```csharp
// Community & Dashboard — read-only aggregation services (scoped: compose owned read services)
services.AddScoped<ICommunityService, CommunityService>();
services.AddScoped<IDashboardService, DashboardService>();
// IActivityReplayService (§3.5) is bound by the I<X>Service convention scan — no explicit line.
```

Both implementations constructor-inject the **already-registered** owner interfaces — `ITwitchHelixClient`
(`twitch-helix.md`), `IViewerAnalyticsService` / `IChannelAnalyticsService` (`analytics.md`),
`ICommunityStandingService` / `IRoleResolver` (`roles-permissions.md`), `IEventJournal` (`event-store.md`),
`IEconomyLeaderboardService` (`economy.md`) — and depend on interfaces only (SOLID; no concrete service, no raw
`DbContext`). No new registration is added to any other spec's block.

---

## 8. Dependencies (from the stack doc)

- **`ITwitchHelixClient`** (`twitch-helix.md`) — `ChatAssets.GetChattersAsync`, `Channels.GetChannelFollowersAsync`/
  `GetChannelInformationAsync`, `Moderators.GetVipsAsync`/`GetModeratorsAsync`, `Streams.GetStreamAsync`,
  `Subscriptions.GetBroadcasterSubscriptionsAsync`/`GetSubscriberCountAsync` — the Twitch leg of the provider fan-out;
  the Kick and YouTube provider clients (`platform-identity.md`) are the target's other legs, merged under one viewer identity (Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.).
  Live platform reads only (no seed data). Scope and rate-limit failures propagate as `Result.Failure(ErrorCode)`.
- **`IViewerAnalyticsService` / `IChannelAnalyticsService`** (`analytics.md`) — `ViewerProfileDto` (M.1) for
  viewer detail; `ChannelAnalyticsSummaryDto` (M.8) and `TopViewerDto` for the dashboard today/top-viewer blocks.
- **`ICommunityStandingService` / `IRoleResolver`** (`roles-permissions.md`) — `CommunityStanding` (B.2) and
  `ResolvedAccessDto`/`ManagementRole` (B.1) for the viewer detail + list enrichment.
- **`IEventJournal`** (`event-store.md`) — `QueryAsync(EventJournalQuery)` → `PagedList<EventRecord>` for the
  recent-activity feeds (viewer-scoped via `ActorUserId`, channel-wide via `BroadcasterId`). Read-only; this
  subsystem never appends.
- **`IEconomyLeaderboardService`** (`economy.md`) — `GetRankingAsync` → `LeaderboardEntryDto` for the
  top-earners widget.
- **`IActionAuthorizationService` / `IChannelAccessService`** (`roles-permissions.md`) — Gate-1 + Gate-2.
- **`TimeProvider`** — channel-local "today" boundary for the dashboard daily stats. Never
  `DateTimeOffset.UtcNow`.

**Net new dependency for this subsystem: zero** — it adds two read services that compose already-registered
interfaces.

---

## 9. Decisions (resolved)

1. **Both controllers are aggregators that own nothing persistent** — no schema, no persisted writes, no domain events, no
   pipeline actions, no DI adapter pairs. (The one action, activity replay, is presentation-only: §3.5.) They give the existing `CommunityController`/`DashboardController`
   shells a typed service layer (`ICommunityService`/`IDashboardService`) over read models owned by their proper
   specs, replacing the legacy ad-hoc Helix/`DbContext` calls.
2. **Community lists are live provider truth, enriched by left-join — never seeded.** **Twitch leg only today; Kick/YouTube fan-out tracked as S-COMMUNITY-MULTIPLATFORM.** The list endpoints fan out
   across the channel's platform connections (target: Twitch Helix + Kick + YouTube), merge the real
   chatter/follower/subscriber/VIP/moderator data under one viewer identity, and decorate it with local
   standing/role where it exists; a provider scope/rate failure surfaces as an error code, never a fabricated list (the hard "no fake
   community data" rule). This also closes the legacy "subscriber count always 0" silent-empty behavior by
   propagating `missing_scope`.
3. **Viewer detail is a composite of owned read models** — `ViewerProfileDto` (analytics M.1) +
   `CommunityStanding` (B.2) + `ManagementRole`/`ResolvedAccessDto` (B.1) + recent `EventJournal` activity. Each
   block is the owner spec's type, referenced not redefined.
4. **Dashboard snapshot is best-effort per section** — five independent read legs, each degrading to a null
   section + typed `Degraded` note rather than failing the whole page; only a tenant/authorization fault fails
   the call. The dedicated community-list endpoints, by contrast, fail hard with the Helix error code (they have
   no fallback to degrade into).
5. **Recent-activity feed is journal-sourced and display-safe** — projected from `EventRecord` to a thin
   `ActivityItemDto`; raw payloads and `[PII-hash]`/encrypted fields are never surfaced through these read
   endpoints.
6. **Active health signals are derived, not stored** — `DashboardHealthSignalDto` composes existing connection-health and
   projection-checkpoint signals on the fly; no health-signal table is introduced.
7. **Three action keys, all `management` / Moderator(10)** — `community:read` and `dashboard:read` (Low,
   grantable), seeded in `roles-permissions.md` §7.1 (§7 deltas), and `dashboard:replay` for the presentation-only
   activity replay (§3.5), seeded by `ActionDefinitionSeeder`. Read-only dashboard data sits at the Moderator
   floor like every other read key in the management plane; replay sits at the same floor because it has no
   currency, loyalty or reward side effect.
8. **Activity replay re-runs the full event response and nothing else.** It replays chat + TTS + overlay through
   the alert handler's presentation half, including a gift bomb's whole chain, and never runs currency, loyalty or
   reward services, never publishes the event, and never writes an activity or journal row.

---
