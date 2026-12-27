# Identity, Access and Deployment Profile

Auth, roles and permissions, login scopes, OIDC federation, SaaS flow, deployment profile, resolved decisions.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

Round 4 cut: interface and DTO listings that repeat code are now pointers to the source file. The code wins over any older sentence here.

## identity-auth

**Scope:** Users, Channels (tenant root: the streamer's ONE channel across platforms; each platform presence is a `PlatformConnection`, `platform-identity.md` §0/§9.4), BotAccounts, OAuth token vault (per-tenant/per-subject DEK envelope crypto, crypto-shred), AuthSessions + RefreshTokens, JWT issuance, and the login / callback / refresh / logout HTTP surface. IPC dev-mode keys. Schema is authoritative in `2026-06-16-database-schema.md`.

### Conventions (binding)

- `Result<T>` over exceptions/null. Repository + `IUnitOfWork`; no raw `DbContext` in controllers. DI via typed interfaces, no MediatR, no Roslyn.
- Surrogate PKs are `Guid`; new entities use `Guid.CreateVersion7()` (app-side). Twitch ids are indexed attribute columns (`string(50)`), never keys or FKs.
- Tenant key `BroadcasterId` is `Guid` everywhere (`ITenantScoped`, `DomainEvent`, `ICurrentTenantService`).
- Soft delete via `IsDeleted`/`DeletedAt` + EF10 named global query filter. Append-only tables carry `CreatedAt` only.
- App JSON is Newtonsoft. Responses: `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers: `[ApiVersion("1.0")]`, `api/v{version:apiVersion}/...`.
- Token-at-rest crypto is consumed from `gdpr-crypto.md` (`ISubjectKeyService`, `IFieldCipher`, `ITokenProtector`, `IKeyVault`). One AEAD primitive platform-wide; the legacy AES-CBC `IEncryptionService` is deleted.

### 1. Entities

Defined in `2026-06-16-database-schema.md`; each has a `DbSet` and an `IEntityTypeConfiguration<T>` in Infrastructure. Only the rules that are not obvious from the code:

| Entity (schema id) | Rules |
|---|---|
| `User` (A.1) | `Id Guid`; `TwitchUserId` unique attribute; `IsPlatformPrincipal` (was `IsAdmin`); email in `EmailCipher` (shred); `SubjectKeyId` FK to CryptoKey. |
| `UserIdentity` (A.6) | One proven external account per provider per user; exactly one primary; unique `(Provider, ProviderUserId)` and `(UserId, Provider)`. GLOBAL. Tokens never live here: `ConnectionId` points to the login connection in the vault. |
| `Channel` (A.2) | `Id` = tenant id; `OwnerUserId` unique (one Channel per owner); platforms attach as `PlatformConnection` rows (A.7), so `TwitchChannelId` is a nullable projection of the `twitch` connection. |
| `AuthSession` (A.3) / `RefreshToken` (A.4) | Live login per device; refresh tokens hashed, single-use, rotating, index `(UserId, RevokedAt)`. |
| `IpcDevModeKey` (A.5) | Opt-in local-IPC gate; off by default, never remote. GLOBAL. |
| `IntegrationConnection` (E.1) / `IntegrationToken` (E.2) | Replace the flat-token `Service` entity. Unique `(BroadcasterId, Provider, ProviderAccountId)` and `(ConnectionId, TokenType)`. Ciphertext is `[PII-shred]`. `BroadcasterId` null = platform/global. |
| `BotAccount` (E.3) / `ChannelBotAuthorization` (E.4) | One shared platform bot plus optional per-channel custom. Authorization unique `(BroadcasterId, BotAccountId)`. |
| `CryptoKey` (Q.1) | Co-owned with `gdpr-crypto.md`: this subsystem owns the vault read/write/shred surface, GDPR owns erasure orchestration. |

`Pronoun` and `UserPreferences` belong to the lookups/preferences subsystem.

**Enum value sets** (text-stored, `[VC:enum]`): `Platform` = `twitch|kick|youtube`; `LoginProvider` = Platform plus login-only `twitter`; `Channel.Status` = `active|suspended|churned|platform_banned`; `Channel.DeploymentMode` = `saas|self_host_lite|self_host_full`; `AuthSession.ClientType` = `web|desktop|mobile|ipc_dev`; `RefreshToken.RevokedReason` = `logout|rotation|reuse_detected|erasure|admin`; `IntegrationConnection.Provider` = `twitch|spotify|discord|youtube|kick|kick_bot|patreon|shopify|treatstream|azure_tts|elevenlabs|marketplace` (a channel's own Twitch bot is `twitch_bot`); `Status` = `connected|expired|revoked|needs_reauth|pending`; `TokenType` = `access|refresh|app`; `BotAccount.IdentityType` = `shared|custom`; `CryptoKey.KeyScope` = `tenant|subject|platform`, `Provider` = `kms_envelope|local_aes`.

### 2. Domain events

Namespace `NomNomzBot.Domain.Events`. Each is a `sealed record` on `DomainEventBase` (`platform-conventions.md` §2.0) and must not redeclare `EventId`/`OccurredAt`/`BroadcasterId`. Platform-scoped events (shared bot) carry `BroadcasterId = Guid.Empty`, not null. Published through `IEventBus`.

Events: `UserRegistered`, `UserLoggedIn`, `UserLoggedOut`, `ChannelOnboarded`, `ChannelSuspended`, `ChannelReinstated`, `IntegrationConnected`, `IntegrationDisconnected`, `IntegrationTokenRefreshed`, `IntegrationNeedsReauth`, `BotAccountAuthorized`, `BotAccountDisconnected`, `RefreshTokenReuseDetected`, `CryptoKeyShredded`, `ScopesDropped(Provider, DroppedScopes, DisabledFeatures)`. Payload fields: `server/src/NomNomzBot.Domain/Events` (git ls-files).

### 3. Service interfaces (all in `NomNomzBot.Application`)

Source files: `Identity/Services/IAuthService.cs`, `ISessionService.cs`, `IIntegrationTokenVault.cs`, `IScopeGrantService.cs`, `IUserIdentityService.cs`; `Abstractions/Auth/IJwtTokenService.cs`, `ICurrentTenantService.cs`, `ISessionRevocationService.cs`, `ITwitchAuthService.cs`. Signatures live there. The behavior rules:

**`IAuthService`** is Twitch-specific: OAuth redirect and device-code user login, the platform-shared bot, the per-channel custom bot, refresh and logout.
- Callback upserts `User` through `IUserIdentityService.ResolveUserAsync`, `Channel` (onboarded on first login) and its `twitch` `PlatformConnection`; vaults the user's tokens; opens an `AuthSession`; issues JWT plus rotating refresh token. Emits `UserRegistered`, `ChannelOnboarded`, `UserLoggedIn`.
- Device login status: `pending | slow_down | authorized | expired | denied | error`. On `authorized` the poll opens a session like the callback.
- Provider-generic login (D2) is not on `IAuthService`. `AuthController` uses `ILoginProviderRegistry` (unknown provider 404 `UNKNOWN_PROVIDER`, disabled 403 `PROVIDER_DISABLED`), `ILoginIdentityProvider` (device grant), `IAuthCodeLoginProvider` (code + PKCE) and `IExternalLoginService.LoginAsync(proof, context)`, which resolves or creates the `User` + primary `UserIdentity`, links the vaulted login connection and opens a tenant-less session (a new non-Twitch user lands on the channel picker). `provider=twitch` on the generic routes delegates to `IAuthService`.
- Refresh: single-use rotation; reuse of a consumed or revoked token revokes the whole lineage and emits `RefreshTokenReuseDetected`.
- Logout revokes the session, its refresh tokens and its `sid`; logout-all revokes every session. Vault untouched.
- Shared bot: exchanges code, upserts the shared `BotAccount`, vaults tokens under a platform connection. Custom bot: gated on `IBillingTierService.AllowsCustomBotName`; the check runs BEFORE Twitch is polled, so no token is issued to a channel without the entitlement (`NOT_ENTITLED`).

**`IJwtTokenService`**: claims `tenant`, `sid`, `act`, `idp`; lifetime `Jwt:ExpiryMinutes` (default 60), clamped by `maxExpiresAt`; signing from `Jwt:Algorithm` (HS256 default, RS256/ES256 asymmetric) behind the same interface. Refresh tokens are opaque random values hashed into `RefreshTokens`, never JWTs. Handler is still `JwtSecurityTokenHandler`; S-JWT-HANDLER moves it to `JsonWebTokenHandler` (open in the plan).

**`ISessionService`** owns the session and refresh lifecycle. Raw refresh token is returned once; only the hash is stored. `PeekSessionAsync` resolves a live token's session without consuming it (used where only the HttpOnly cookie arrives: scope-widening redirect, logout while acting). Lifetimes: access 1 hour, refresh 30 days, session 30 days.

**`IIntegrationTokenVault`**: upsert connection (no secrets), store tokens (AES-256-GCM, AAD `tenantId||provider||tokenType||keyVersion`, via `ITokenProtector`; calls `IScopeGrantService.ReconcileGrantedScopesAsync` when scopes are given), get access/refresh token (fails when the DEK is destroyed), `MarkRefreshFailureAsync` (at threshold sets `needs_reauth` and emits `IntegrationNeedsReauth`), revoke (soft-deletes tokens; does not destroy the DEK), list (never returns ciphertext). No auto-refresh in the vault: refresh is the provider service's job.

**`IScopeGrantService`** (progressive scopes, grant-aware): enabling a feature triggers no OAuth when `RequiredScopesFor(feature)` is already a subset of the connection's `Scopes`; otherwise it returns an authorize URL for `Scopes ∪ required` (Twitch skips the consent screen for already-granted scopes). `ReconcileGrantedScopesAsync` runs on every token store/refresh with the authoritative scope set; a dropped scope emits `ScopesDropped`, disables the features that needed it and shows a "reconnect to restore X" prompt. Twitch has no per-scope revoke; a full disconnect flows through refresh failure to `needs_reauth`.

**`ICurrentUserService`/`ICurrentTenantService`**: `IsPlatformPrincipal` comes from the JWT `admin` role, set from `User.IsPlatformPrincipal` at login. `Impersonation` (`ImpersonationContext(OperatorUserId, SubjectUserId, SessionId)`) is non-null only on an act-as token, so every journalled write attributes both actors.

**Act-as tokens (impersonation = full identity swap).** An operator with an open support-access grant (an `IamRoleAssignment`) acts as a channel member. `ImpersonationTokenMinter` mints with the target's identity and roles (plus `admin` only if the target is a platform principal), `tenant` = the target's oldest channel, `sid` = the grant id, `act` = operator id (never a role), `maxExpiresAt` = grant expiry. Access-only, no refresh token.
- Validation: JwtBearer `OnTokenValidated` rejects an act-as token unless its grant is open (`IImpersonationSessionService.IsActiveAsync`).
- Transport: web uses an httpOnly `nnz_act_as` cookie (`SameSite=Strict`, `Path=/api/v1/auth`); native uses `RefreshTokenRequest.ActAsToken`.
- Refresh re-mints under the same grant only while it is open and the subject is still a member; otherwise `IMPERSONATION_ENDED`.
- Exit (`POST auth/impersonation/exit`) ends the support session, clears the cookie and hands back the operator's own session. Logout while acting affects the operator only.

**`sid` revocation (PRODUCT-ALIGNMENT D10).** `ISessionRevocationService` (singleton) records revoked `sid`s in `ICacheService` behind a short per-process cache. `SessionRevocationCheck` rejects a token with a revoked `sid`. Logout, logout-all and support-session end revoke the `sid`.

**Linked identities.** `IUserIdentityService`: `ListAsync`, `ResolveUserAsync`, `LinkAsync`, `UnlinkAsync`, `SetPrimaryAsync`, `MergeIdentitiesAsync`. Self-scoped routes key on the JWT `sub` (no tenant, no Gate-2). Code + PKCE providers (kick, twitter) return an authorize URL from `identities/{provider}/link` and the shared callback finishes the link; device providers (youtube) poll `identities/{provider}/link/poll`, which never mints a session. Twitch is not linkable here. Errors: `IDENTITY_NOT_FOUND` 404; `PRIMARY_IDENTITY`, `LAST_IDENTITY`, `IDENTITY_ALREADY_LINKED`, `PROVIDER_ALREADY_LINKED` 409.

**Refresh custody.** Decided by what the request carries, never a `?client=` flag on refresh (S098c). Web: the refresh token lives only in the `nnz_refresh_token` HttpOnly cookie (`SameSite=Lax`, `Path=/api/v1/auth`, 30 days, `Secure` on HTTPS), is stripped from the JSON body, and a cookie-borne refresh needs an allowed `Origin`. A valueless `nnz_session` cookie (`Path=/`) marks a returning visitor; the root route does not read it. Native clients keep the token in the body or their own vault. Logout deletes both cookies with their original `Path`. The refresh token is never in `localStorage`.

### 4. DTOs

`Application/Identity/Dtos/AuthDtos.cs`, `DeviceLoginDtos.cs`, `IntegrationDtos.cs`. `RefreshTokenRequest(string? RefreshToken, string? ActAsToken)`: `RefreshToken` null when the web cookie carries it. `ITwitchAuthService` stays the low-level Twitch HTTP exchange; `broadcasterId` is `Guid?` (null = shared-bot row) and tokens go through `IIntegrationTokenVault`.

### 5. Controller endpoints

`AuthController` and `ChannelBotController` (`server/src/NomNomzBot.Api/Controllers/V1/`). The route list is the controller; rules that matter:

- Two planes, one per route. **Management plane (Gate-2):** Gate-1 = `[Authorize]` + tenant resolution (entry, not permission); Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` against seeded `ActionDefinition`s (403 below the floor; a broadcaster may raise a floor via `ChannelActionOverride`, never lower it). **Platform plane (Plane-C):** `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey)` against seeded `IamPermission`s; the `[Authorize(Policy=...)]` name is the key verbatim; no overrides.
- `[AllowAnonymous]` rows are the OAuth handshake (neither gate). Rate limits: `auth` on start/exchange/refresh/self-scoped routes, `device-poll` on device polls.
- Self-scoped (`auth/me`, `auth/identities*`, `auth/logout`, `auth/logout/all`): JWT `sub` only. `auth/providers` is anonymous (login screen, `platform-identity.md` §5).
- Twitch: `auth/twitch` (302; `client=web` returns tokens in the URL fragment plus HttpOnly cookie; a live web session widens the scope set), `auth/twitch/callback` (GET 302/JSON, POST for SPA/mobile; single-use state nonce), `auth/twitch/device[/poll]`. Generic: `auth/{provider}/device[/poll]`, `auth/{provider}/authorize` (code + PKCE; verifier stashed server-side under a single-use state), `auth/{provider}/callback`.
- `auth/refresh`: web reads the cookies and blanks the body token; native sends them in the body. `auth/impersonation/exit`: only with an act-as token, else `INVALID_STATE`.
- Shared bot (`auth/twitch/bot`, `/status`, DELETE): platform plane `iam:manage`. Bot device routes are `[AllowAnonymous]` only during the first-run setup window, admin (403) afterwards.
- Channel bot: `auth/twitch/channels/{channelId:guid}/bot/device[/poll]` needs `integration:write`; no `AllowsCustomBotName` gives `403 NOT_ENTITLED` on start and a terminal `error` status (HTTP 200) on poll, never a token. `ChannelBotController` (`api/v1/channels/{channelId}`): `scopes`, `bot/connect`, `bot/status`, DELETE `bot` with `channelbot:read|connect|disconnect` at Broadcaster floor; connect fails `403 NOT_ENTITLED` unless the resolved tier allows it (self-host always allows).
- Bot redirect callbacks have no route of their own; they finish through `auth/twitch/callback`, whose state records the flow (`bot` / `channel_bot`).
- Tenant comes from the JWT `tenant` claim via `TenantResolutionMiddleware`, never request input; the route `broadcasterId` must equal it or 403.

### 6. Pipeline actions

None.

### 7. DI registration

`DependencyInjection.cs` (Infrastructure); single-implementation `I<X>Service` types are picked up by convention scan as Scoped. Exceptions: `JwtTokenService` and `SessionRevocationService` are Singleton; `IEventBus` is in-memory (lite) or Redis (SaaS); `IUnitOfWork` DB provider is Npgsql (SaaS) or Sqlite (lite). Crypto types are registered by `gdpr-crypto.md` §7, not here. Tenant-scoped entities implement `ITenantScoped` (`AuthSession`, `IntegrationConnection`, `IntegrationToken`, `ChannelBotAuthorization`, tenant-scope `CryptoKey`); `IpcDevModeKey`, `BotAccount`, platform connection and platform `CryptoKey` are GLOBAL (no filter).

### 8. Dependencies

Versions: `server/Directory.Packages.props`. JwtBearer (runs the `sid` and act-as checks), `System.IdentityModel.Tokens.Jwt`, `Microsoft.AspNetCore.DataProtection` (DB-backed key ring), EF Core 10 with Npgsql / Sqlite, Newtonsoft.Json, `Microsoft.Extensions.Http.Resilience`. OpenIddict and OpenIdConnect client belong to the federation/SSO path and are not referenced today.

### 9. Decisions

- Decision: HS256 on basic self-host, RS256/ES256 plus JWKS on federation/SSO, same `IJwtTokenService` (decisions doc #4).
- Decision: O(1) DEK-destroy crypto-shred covers the token vault; row scrub and multi-subject keying belong to `gdpr-crypto.md` (decisions #10).
- Decision: custom bot identity is an entitlement (`AllowsCustomBotName`), never a tier-key string compare; every channel defaults to the shared bot.

## roles-permissions

**Sources:** `2026-06-16-database-schema.md` (Domain B `ChannelMemberships`, `ChannelCommunityStandings`, `ActionDefinitions`, `ChannelActionOverrides`, `PermitGrants`; Domain C `Iam*`; O.9 `IamAuditLog`), `2026-06-16-decisions-resolved.md`.

### 0. Scope, planes, gates

Three authorization planes and two gates:

| Plane | Axis | Gates | Ladder |
|---|---|---|---|
| A Community standing | chat badges | Gate-2 on `community` actions | `Everyone(0) < Subscriber(2) < Vip(4) < Artist(6) < Moderator(10)` |
| B Channel management | administer the channel | Gate-1 (entry) + Gate-2 on `management` actions | `Moderator(10) < LeadModerator(20) < Editor(30) < Broadcaster(40)` |
| C Platform IAM | NoMercy Labs operators + service accounts | cross-tenant platform ops, audited | named permission bundles, default-deny |

One unified ladder spans A+B for the per-action gate (`PermissionLevel`, `Domain/Identity/Enums/PermissionLevel.cs`, values 0/2/4/6/10/20/30/40 via `ToLevelValue`). The number is internal: never in a DTO, API response, chat reply or UI. Outward surfaces name the rung (PRODUCT-ALIGNMENT glossary).

- **Gate-1 = pure entry; entry is not permission** (decided 2026-07-04). Any authenticated caller may resolve tenant context for a channel that exists. Fails closed only on a malformed id or missing channel. No role floor here, or every viewer would get 403 before their Everyone-floored actions reach Gate-2.
- **Gate-2 = per action:** resolved level at or above the action's effective required level for the channel. Universal Gate-2 coverage is a hard invariant: every tenant-scoped controller action carries `[RequireAction]` (or a documented exemption), enforced by a reflection test.
- **`!permit`:** effective level = MAX(Twitch-badge role, bot-role grants, individual capability grants). Guardrails: no escalation above the grantor's own level; default-deny (only `IsGrantableViaPermit` actions). The Broadcaster is fully trusted and may grant Critical-tier capabilities; there are no paternalistic caps on the owner.
- **Dangerous capabilities go to a named person, never a role tier (§0.2).** A Critical or ToS capability is delegated by a `PermitGrant` (`GrantType=Capability`) naming one `UserId`, never by lowering a whole tier through `ChannelActionOverride`. Example: "one of my mods runs my stream deck" gets `!permit @user obs:control:broadcast`, not every Editor. A non-grantable Critical action (`roles:manage`) cannot be delegated per user. `SetActionOverrideAsync` rejects a level below `FloorLevel` (`VALIDATION_FAILED`).

#### 0.3 OBS control and the Bot manager role (decided 2026-10-19)

Owner words are in `dashboard-owner-words.md`.
- **OBS writes** need Editor by default; a plain Moderator is refused. The Broadcaster can lower `obs:control` to Moderator for the tier (its floor) or grant it to one named user (`PermitGrant`, revocable, optional expiry). `obs:control` is the one Critical key whose floor sits below its default (owner exception to §0.2, 2026-10-19, Stoney: "obs is a new thing, editor with lowering options to mods and individuals"). Broadcast start/stop is its own key `obs:control:broadcast` (Broadcaster floor, named grant only). Reads: `obs:scene:read` (Moderator), `obs:config:read` (Broadcaster); `obs:config:write` is Broadcaster and non-grantable.
- **Bot manager** is a capability bundle on its own axis, not a ladder rung: additive with any role, never changes the level. The Broadcaster grants key `bot:manager:author` (Critical, permit-grantable, Broadcaster floor) to a named user (`!permit @user bot:manager:author`). `IActionAuthorizationService` and `IRoleResolver.HasCapabilityAsync` treat a live grant as satisfying every key in `server/src/NomNomzBot.Domain/Identity/BotManagerBundle.cs` (the key list lives there). The bundle covers authoring surfaces (commands, pipelines, event responses, triggers, polls, timers, widgets, sounds, quotes, `sdk:read`, `code:script:author`), bundle read/export/import (not publish), and TTS/music authoring. It never includes moderation, channel-editor power (`obs:*`, `live-ops:*`, `integration:*`, `webhooks:*`), roles/permits, credentials or billing. Extending it is a seed-catalogue change, never a per-channel edit.
- Scripts, pipelines and overlays run as the streamer (decided 2026-11-29): editing defaults to Editor, the broadcaster may lower each key to Moderator, and no per-action check runs at save or run time.

**Surface access matrix** (default floors; the seeder is the source of truth for exact keys):

| Surface | Read | Write | Grant override |
|---|---|---|---|
| OBS scenes and sources | Moderator | Editor | Lower to Moderator or named grant; Bot manager does not apply |
| OBS settings and credentials | Broadcaster | Broadcaster | None |
| OBS broadcast start/stop | Moderator | Broadcaster | Named grant |
| Scripts, overlays, widgets, pipelines | Moderator | Editor | Lower to Moderator, Bot manager, or named grant |
| Commands, event responses, triggers, timers, sounds | Moderator | Moderator | Bot manager or named grant |
| Quotes | Vip | Vip | Bot manager or named grant |
| Bundles export/import | Moderator | Editor | Bot manager or named grant; publish Broadcaster only |
| TTS config / music config | Moderator (playlists: `music:library:read`) | Moderator / Editor (`music:library:write` Moderator) | Bot manager or named grant |
| Moderation | Moderator | Moderator and up | Bot manager does not apply |
| Roles, permits, settings, integrations | per seed | Broadcaster or Editor per key | Bot manager does not apply |

#### 0.1 Migration note

The old generic `Permission` entity and `IPermissionService` string methods are replaced by `ActionDefinitions` + `ChannelActionOverrides` + `PermitGrants` and the typed services below. `IPermissionService` and the legacy `PermissionsController` are dead legacy (no authorization path calls them) and are deleted by S-RETIRE-LEGACY; do not grow or call them. `IChannelAccessService` keeps `string` ids (JWT `sub` and tenant key, parsed inside); its contract is `platform-conventions.md` §3.2 and has both `CanResolveTenantAsync` and `ResolveOwnChannelAsync` (returns `Guid.Empty` for no channel).

### 1. Entities (locked schema, not redefined here)

Tables: `ChannelMemberships` (B.1, unique `(BroadcasterId, UserId)`), `ChannelCommunityStandings` (B.2, same unique), `ActionDefinitions` (B.3, GLOBAL seed, `ActionKey` unique, `DefaultLevel`, `FloorLevel`, `FloorTier`, `IsGrantableViaPermit`), `ChannelActionOverrides` (B.4, unique `(BroadcasterId, ActionDefinitionId)`), `PermitGrants` (B.5, index `(BroadcasterId, UserId)`, `RevokedAt`, `ExpiresAt`), `IamPermissions` (C.1), `IamRoles` (C.2), `IamRolePermissions` (C.3), `IamPrincipals` (C.4), `IamRoleAssignments` (C.5, null `ScopeChannelId` = platform-wide), `IamAuditLog` (O.9, append-only, `SourceIpCipher` is `[PII-shred]`). Read-only dependencies: `Users`, `Channels`, `CryptoKey`, `ModerationAuditLog` (O.8).

Enums (`Domain/Identity/Enums/`): `ManagementRole {Moderator, LeadModerator, Editor, Broadcaster}`, `CommunityStanding {Everyone, Subscriber, Vip, Artist, Moderator}`, `AuthPlane {Community, Management}`, `DangerTier {Critical, Tos, Low}`, `MembershipSource {TwitchBadge, HelixEditors, BotGrant, Owner}`, `StandingSource {ChatTags, EventSubBadge, HelixSeed}`, `PermitGrantType {Role, Capability}`, `IamCategory {Tenant, Billing, Audit, Iam, FeatureFlag, Content}`, `IamPrincipalType {Employee, ServiceAccount}`, `IamOutcome {Allowed, Denied}`. The level-20 rung is `LeadModerator` everywhere.

### 2. Domain events

`Domain/Identity/Events/AuthorizationEvents.cs`: sealed classes on `DomainEventBase`: `ManagementRoleChanged`, `CommunityStandingChanged`, `ActionLevelOverridden`, `PermitGranted`, `PermitRevoked` (reason `unpermit` or `expired`), `AuthorizationDenied` (gate1 or gate2), `IamAccessEvaluated` (also persists `IamAuditLog`).

### 3. Service interfaces

Contracts in `Application/Contracts/Authorization/` (`IRoleResolver`, `IActionAuthorizationService`, `IMembershipService`, `ICommunityStandingService`, `IPermitService`, `IPlatformIamService`); `IChannelAccessService` in `Application/Identity/Services/`; implementations in `Infrastructure/Identity/`. Mutating methods publish the §2 events and save before returning. Behavior rules:

- **`IRoleResolver`**: effective level = MAX(community standing, management role, active permit role grant). `HasCapabilityAsync` is the one "can this user do this action" rule behind both chat gating and HTTP Gate-2. `IsNetworkBlockedAsync`: a platform-wide network block denies every Gate-2 action in every channel.
- **`IActionAuthorizationService`**: allow iff resolved level >= `clamp(override ?? default, floor, Broadcaster)` OR a direct per-user capability grant for that exact action (bounded: only `IsGrantableViaPermit` actions can have one). Emits `AuthorizationDenied`; fails closed on an unknown key. Override below floor is `VALIDATION_FAILED`.
- **`IMembershipService`**: no granting a role above the grantor's level; the Owner (`Source=Owner`) cannot be removed; `SyncManagementFromTwitchAsync` prunes only the sources the snapshot is authoritative for and leaves `bot_grant`/`owner` rows alone.
- **`ICommunityStandingService`**: hot-path upsert; `ReconcileTwitchStandingsAsync` only raises on a partial read, downgrades Helix-seeded Subscriber/Vip on a fully authoritative read, never clobbers an Artist or Moderator standing.
- **`IPermitService`**: role grant needs role at most Broadcaster (the owner is never grantable) and no escalation; capability grant needs `IsGrantableViaPermit`, the grantor authorized for the action, and is always per user (§0.2). Revoke soft-deletes; `ExpireDueGrantsAsync` sweeps expired grants from a `BackgroundService`.
- **`IPlatformIamService`**: ONE `PlatformIamService` on every profile; branches on deployment mode from `DeploymentContext` (`IsSaasDeploymentAsync`), never on a swapped adapter or principal count. Self-host: allow, no audit (owner = full). SaaS: default-deny, always appends `IamAuditLog` and emits `IamAccessEvaluated`. The Plane-C policy handler must not probe with a sentinel id on SaaS (FK to `IamPrincipals`). Create/assign/revoke/deactivate/reactivate need `iam:principal:create` or `iam:manage`; a principal cannot deactivate itself (lockout guard).

### 4. DTOs

`Application/Contracts/Authorization/`. Role NAMES only on the wire: `ResolvedAccessDto` carries `EffectiveRung` (a `PermissionLevel` name) and `WinningSource` (`community|management|permit`), never a number. Others: `ChannelMembershipDto`, `ActionPermissionDto`, `PermitGrantDto`, `IamPrincipalDto`, `IamRoleAssignmentDto`, `TwitchManagementMember`, and the request records.

### 5. Controller endpoints

`RolesController` (`channels/{channelId}/roles`), `ActionPermissionsController` (`.../action-permissions`, replaces the generic permissions surface), `PermitsController` (`.../permits`), `PlatformIamController` (`platform/iam`), all in `Api/Controllers/V1/`. Same gate model as §5 above. Rules that are not obvious from the code:

- `GET roles/effective/me` is Gate-1 only (a pure viewer must be able to learn they hold no management role).
- Reads `roles:read` at Moderator; writes (`roles:manage`, `permit:issue`) at Broadcaster; `permit:issue` is configurable and lowerable to Editor.
- Chat `!permit`/`!unpermit` enter through `ChatMessageHandler` to `IPermitService`, gated by `permit:issue`; the HTTP controller is the dashboard equivalent.
- `PlatformIamController` (decided 2026-07-17) is the full management surface of the admin IAM screen; policy name = `IamPermission.Key`, handled by `PlatformIamAuthorizationHandler`. Creating an EMPLOYEE principal sets `User.IsPlatformPrincipal = true` (the `admin` claim mints on the next token refresh, no re-login); deactivate clears it; reactivate restores it. Service-account key is returned ONCE. Permission reads are manager-only (`iam:manage`).
- Privileged tenant, support, impersonation, limits and erasure routes live in `PlatformAdminController` (`stream-admin.md` §3.2/§5), each gated by `[Authorize(Policy="<IamPermission.Key>")]`; feature flags in `FeatureFlagAdminController`.

### 6. Pipeline actions

`PermitAction` (`permit`) and `UnpermitAction` (`unpermit`) in `Infrastructure/Identity/PipelineActions/`, implementing `ICommandAction` (auto-discovered). Gate-2 is re-asserted inside the action: the invoking user (`ctx.TriggeredByUserId`) must hold `permit:issue` via `HasCapabilityAsync`, so the no-escalation and default-deny guardrails apply to the real caller from any pipeline. Fail-closed on an unresolved invoker, target or token. A blank `role_or_capability` on unpermit revokes all active grants for the user.

### 7. DI registration and seeding

`IRoleResolver` is explicit; the rest are picked up by the `I<X>Service` convention scan (scoped); pipeline actions and seeders by `AddImplementationsOf`. `ActionDefinitionSeeder` (Order 5) and `IamCatalogSeeder` (Order 6) seed the `[GLOBAL, seed]` rows (idempotent upsert by natural key; the catalogue is authoritative). No separate self-host adapter.

**Bootstrap (first platform super-admin)** happens at login, not startup. `AuthService` calls `AdminBootstrap.ShouldPromote(...)`: promote when the Twitch id equals `App:InitialAdminTwitchId` (any deployment), or on self-host only when the user is the first account to onboard and no platform principal exists. SaaS never auto-promotes. `PlatformOwnerPrincipalMinter` creates the `Employee` principal in `platform-super-admin` plus a `system-bootstrap` service account that is the acting principal for bootstrap-time IAM writes (nothing is attributed to `Guid.Empty`). Idempotent; the only principal not created via `CreatePrincipalAsync`.

### 7.1 Seed catalogue

The tables of 222 management keys, 25 community keys, 27 `IamPermission`s and the `IamRole` bundles were generated from the seeders and are cut here: read `server/src/NomNomzBot.Infrastructure/Content/Identity/ActionDefinitionSeeder.cs` and `IamCatalogSeeder.cs` (tests: `ActionDefinitionSeederTests.cs`, `IamCatalogSeederTests.cs`). Rules that stay:
- Unless a key has an explicit `Default X, Floor Y`, `DefaultLevel = FloorLevel`. `DefaultLevel` is the out-of-the-box level (the action's Twitch base role); a VIP or Sub gets nothing extra by default.
- `FloorLevel` is the lowest a broadcaster may set. Overrides clamp to `[FloorLevel, Broadcaster]`. A floor sits below the default only where abuse cannot cause irreversible or serious harm (non-destructive reads, reversible writes). Destructive, irreversible, Twitch-mutating, currency, role and IAM actions keep `Floor = Default`; Critical-tier rows are not lowerable (one exception: `obs:control`, Default Editor, Floor Moderator).
- Moderator default for bot-internal tooling (commands, pipelines, event responses, timers, widgets, scripts, feature toggles) is intentional (commit 609ae0fc2).
- Community-plane keys default to Everyone (`economy:account:read` floors at Moderator: participants read their own wallet via `/accounts/me`).
- A §5 route whose action key is absent from the seeder is a seed bug.
- `iam:audit:read` and `audit:read` are one key. `platform-super-admin` is the bootstrap role and is NOT "all keys": `network:block:manage` (`platform-network-block`) and `platform:bot:manage` (`platform-bot-admin`) have their own narrow roles so a dangerous capability reaches a named operator. `user:impersonate` is only in `platform-super-admin`, not `platform-support`. Other roles: `platform-content-author`, `platform-support`, `platform-trust-safety`, `platform-billing`, `platform-iam-admin`, `platform-analyst`.

### 8. Dependencies

EF Core 10, Newtonsoft.Json, in-box validation, `Asp.Versioning.Mvc`, JwtBearer, `BackgroundService` + `PeriodicTimer` for the permit sweep (multi-node guarded by `IRunOnceGuard`). `IamAuditLog`/`ModerationAuditLog` use a global identity `bigint` PK, not `TenantSequences`. No new third-party dependency.

### 9. Decisions

- Decision: `PermissionLevel` is the one 8-rung ladder; no parallel `AuthLevel` (`PermissionLevel.cs`).
- Decision: self-host Plane-C is owner = full inside the one `PlatformIamService`; no adapter swap, no profile branching in controllers.

## role-login-scopes

Owner, verbatim (2026-10-11): "We need a login as user, login as moderator and login as broadcaster for all platforms and require only the permissions needed at login time to execute on behalf of their role within the bot"

**Built for Twitch** (proof: `Application/Identity/Dtos/TwitchLoginRole.cs`, `Infrastructure/Identity/TwitchLoginScopes.cs`, `dashboard/src/views/site/login/LoginView.vue:131-148`). Sign-in shows Broadcaster, Moderator and Viewer, then the platform buttons. The scope table per role is `TwitchLoginScopes`:
- Viewer: chat read/write and emotes (the composer), no email scope.
- Moderator: moderated-channels list, chat write, emotes, and the `moderator:*` scopes the `*AsOperator` calls use; every moderation call runs on the operator's own token (`ITwitchModerationApi`).
- Broadcaster: minimal chat + moderated-channels set; a returning broadcaster widens to held plus recorded-missing scopes, and features widen it through `Identity/FeatureScopeMap.cs`.
- Decision: the Broadcaster login asks the minimal set, with a prompt per feature for the rest (the code above; Stoney's open question is settled by it). A scope upgrade is an in-app prompt through the redirect flow, never a logout (rule never-logout-for-scope-or-schema-changes).
- The role choice limits scopes asked from the platform. It does not grant bot permissions; those stay with the role ladder. A Moderator who moderates no channel sees an empty state with that reason.

**Still open** (`SHORTCOMINGS-EXECUTION-PLAN.md`, S-ROLE-LOGIN-TOKEN and S-ROLE-SCOPE-UPGRADE): Kick, YouTube and X have no role split (Kick login scope `user:read`, `Identity/Login/KickLoginProvider.cs:35`; Google `openid profile`; X `users.read tweet.read offline.access`); scope sets come from each platform's live docs, checked before writing. Where a platform has no third-party moderator scope, the Moderator choice says so and acts through the broadcaster's connection. Viewer and moderator tokens being kept without creating a channel is S-ROLE-LOGIN-TOKEN.

### View as (built)

Owner, verbatim (2026-10-16): "I can access it, but do i need a dedicated view as viewer action? I have my full bot ui so I can't test what a normal user sees"

Proof: `Infrastructure/Platform/Auth/HttpViewAsScope.cs`, `Application/Abstractions/Auth/IViewAsScope.cs`, `dashboard/src/api/viewAs.ts`, `dashboard/src/layouts/dashboard/ViewAsBanner.vue`.
- The channel owner picks Moderator or Viewer in the profile menu (owner of the open channel only). It is truthful, not cosmetic: the server applies it to every request.
- It only LOWERS the level (header `X-View-As: moderator|viewer`, ceiling 10 or 0; anything else is ignored). `RoleResolver` caps at `MIN(level, ceiling)` and drops direct capability grants while it is on. `GET roles/effective/me` reports the lowered set, so the nav follows the same answer. The owner-only chat color write refuses the owner while on.
- A "Viewing as <role>" banner with Exit shows; the choice is kept in the tab (`nnz.viewAs`). It is not impersonation: no token minted, nothing journalled as another person.
- Not covered by design: chat commands and background work (no header) keep the real role; the realtime hub keeps the real role for push events.

## federation-oidc

AuthN federates. AuthZ stays local. Federation is feature-gated: every registration below sits behind the `federation` (or `multi_user_sso`) flag.

**Built** (contracts in `Application/Contracts/Federation/`, routes in `FederationController.cs` and `ChannelFederationController.cs`):
- Peer directory: `IFederationPeerService` plus the peer routes.
- Signer: `IFederationEventSigner` plus a config-backed key provider.
- Opt-in: `IFederationOptInService` plus the channel opt-in routes.
- Translator and handler registry: `IFederationInboundTranslator`, `IFederationInboundHandler`.
- Inbound gateway: `IFederationInboundGateway`.

**Not built (open target design):**
- `IFederationHandshakeService`.
- `IRemoteEventBus` outbound and subscribe legs, and both transport adapters (Redis pub/sub on SaaS, `ClientWebSocket` on self-host).
- Routes `/federation/handshake`, `/federation/inbound`, `/.well-known/federation-descriptor`.
- OpenIddict OIDC issuer (`/connect/authorize|token|jwks`) and the per-peer OIDC client schemes (`fed:{InstanceId}`, callback `/signin-fed/{InstanceId}`, registered at runtime by `IFederationSchemeRegistrar`, rehydrated by a warm-up hosted service).
- mTLS certificate scheme for handshake and inbound.
- `FederationOutboundDispatcher` (reads `EventJournal` past checkpoint `federation.outbound`, single-fire via `IRunOnceGuard`).
- Packages not yet referenced: `OpenIddict.*`, `Authentication.OpenIdConnect`, `Authentication.Certificate`.

### Binding rules

- Decision: the OIDC issuer is OpenIddict, stood up only when `federation` or `multi_user_sso` is on. Single-user self-host is JWT resource-server only (decisions-resolved #3).
- Decision: asymmetric (RS256/ES256) signing with a published JWKS is a hard prerequisite of federation (decisions-resolved #4). Token code today uses `JwtSecurityTokenHandler`.
- Decision: envelope signing is `rsa-sha256` only, with in-box `System.Security.Cryptography`. An `ed25519` key may be stored but is never accepted (`algorithm_unsupported`). `TrustPeerAsync` needs an active `rsa-sha256` key. Not used: NSec, BouncyCastle, Duende, MassTransit.
- Decision: inbound translation is an assembly-scanned handler registry, not a switch. The registered `FederatedEventType` set is the closed accept-set. Unknown types fail closed with `schema_invalid`. Federation never references a subsystem payload type.
- Decision: cross-instance identity uses stable external ids (Twitch ids, `InstanceId`), never a peer's local `Guid`.
- Federation tables are global, except `ChannelFederationOptIns`. No new tables beyond the locked schema. `EventJournal.Source = federation`.
- Default-deny and opt-in. Opt-in changes are gated at LeadModerator. Trust changes need `iam:manage`. Erasure reuses crypto-shred.
- Cross-instance apply uses `Origin=federation`; same-instance Twitch-native uses `Origin=shared_chat`.

### Events and rejection reasons

Sealed records: `FederationPeerTrusted`, `FederationPeerRevoked`, `FederationOptInChanged`, `FederationEventReceived`, `FederationEventDispatched`, `FederationEventRejected`. Rejection reasons: `signature_invalid`, `algorithm_unsupported`, `peer_untrusted`, `no_opt_in`, `replay`, `schema_invalid`, `key_unknown`.

### Inbound gateway: gate order

1. Signature.
2. Peer binding (peer trusted and `InstanceId` equals `OriginInstanceId`).
3. Accept-set (a handler is registered for the type).
4. Replay (the journal `EventId` is the dedupe key; no `IdempotencyKey` row).
5. Opt-in (directed envelopes only).
6. Journal append.
7. Translate and apply.

Recognized types: `moderation.ban.shared` is real (to `SharedChatBanIssuedEvent`). Three are reserved: `moderation.banlist.entry` (`shared_ban_list`), `trust.list.updated` (`shared_trust_list`), `savings.contribution` (`shared_savings`).

Target resolution: directed or broadcast fan-out. Zero matches is an accepted no-op. The origin channel is opaque and used for audit only. `ApplyInboundSharedBanAsync` checks the shared-ban precondition itself (a verified federation trust relationship, not an active Twitch shared-chat session).

DTOs: `Application/DTOs/Federation` and `Contracts/Federation`.

### Routes

Platform peer reads need `audit:read`. Peer writes (trust, revoke, key changes) need `iam:manage`. Channel opt-in routes sit at LeadModerator with `federation:optin:read|write|delete`.

### Handshake and signed transport (WP-XTR-12)

Status: server side built (origin routes, handshake client, inbound endpoint, outbound sender, their tests). Not built yet: the three dashboard routes, the well-known descriptor route, manual import, and the federation page. Owner decision 2026-12-21, verbatim: "i think the saas can function as origin for the handshakes just like it does for the streamdeck plugin".
So the hosted server is the meeting place for two servers. The model is the Stream Deck device pairing in `AutomationPairingService` (`integrations.md`, D2 and P3).

**Words.**
- *Origin*: the hosted server (`https://nomnomz.bot`). It only passes the two offers between the servers.
- *Server A*: the server that starts the handshake. *Server B*: the server that accepts it.
- *Descriptor*: what a server says about itself: `InstanceId`, `DisplayName`, `BaseUrl`, `DeploymentMode`, `KeyId`, `Algorithm` (`rsa-sha256`), `PublicKeyPem`, and the key fingerprint.
- *Fingerprint*: SHA-256 of the public key bytes, shown as 8 groups of 4 hex characters. People compare it by eye.

**Decision: the signature is the proof, not mTLS.** Every envelope carries an `rsa-sha256` signature from a key the receiver has trusted. Self-hosted servers sit behind tunnels and proxies that end TLS, so a client certificate does not reach the bot. The "mTLS thumbprint" line in the `IFederationInboundGateway` comment and the mTLS item in *Not built* are replaced by this rule. TLS stays on for every call (HTTPS only).

**Handshake steps.** Each step is refused unless the `federation` flag is on.
1. The owner of server A (`iam:manage`) presses *Connect a server* on the federation page.
2. Server A sends its descriptor to the origin: `POST /federation/v1/handshake/init`. The body also carries a nonce, an issue time, and a signature over these fields made with the key in the descriptor (proof that A holds the private key).
3. The origin checks that signature and the issue time (no older than 2 minutes). It stores the offer in `ICacheService` for 10 minutes: `fedhs:{handshakeCode}` holds the offer, `fedhs:code:{userCode}` points to it. It answers with a `userCode` (8 characters, the pairing alphabet) and a secret `handshakeCode` (32 random bytes, only for server A).
4. Server A shows the `userCode` and its own fingerprint. The owner of A gives both to the owner of B by any channel (chat, Discord, voice).
5. The owner of server B (`iam:manage`) types the `userCode` on B's federation page. Server B sends `POST /federation/v1/handshake/accept` with the code and B's own signed descriptor.
6. The origin applies the same rate limits as pairing (5 tries per client per minute, 30 in total per minute). It checks B's signature, attaches B's descriptor to the offer, deletes the `userCode` entry (single use), and returns A's descriptor to B.
7. Server A polls `POST /federation/v1/handshake/poll` with its `handshakeCode` every 3 seconds. It gets B's descriptor once; the origin then deletes the offer.
8. Each server checks the signature on the other's descriptor again. Then it stores the other server as a peer with `TrustState = Pending` and stores its key. Each server shows the other's fingerprint.
9. The two owners compare the fingerprints. Each owner presses *Trust* (`TrustPeerAsync`, `iam:manage`). Trust is never set by the handshake itself.

**What each side stores.**
- Origin: only the two cache entries, for at most 10 minutes. No table rows, no keys kept after step 7.
- Server A and B: one `FederationPeers` row for the other server (`InstanceId`, `DisplayName`, `BaseUrl`, `DeploymentMode`, `TrustState`, `FirstSeenAt`, `LastHandshakeAt`) and one `FederationPeerKeys` row (`KeyId`, `Algorithm`, `PublicKey`, `ValidFrom`, `IsActive`). Both columns already exist, including `BaseUrl`. No migration is needed.
- Each server keeps its own private key in config (`Federation:SigningKeyId`, `Federation:SigningKeyPem`, `FederationSigningKeyProvider`). The private key never leaves the server.

**How trust is proven.**
- At handshake: the descriptor signature proves the sender holds the key. The fingerprint check by the two owners proves the origin did not swap a key.
- On every request: the sender signs the envelope; the receiver checks it with the stored key of a trusted peer (gate order above).

**How trust is taken back.**
- *Revoke* on the peer (`RevokePeerAsync`, `iam:manage`) sets `TrustState = Revoked`. Gate 2 then refuses every envelope from that server with `peer_untrusted`. Nothing is journaled.
- *Deactivate key* (`DeactivatePeerKeyAsync`) refuses envelopes signed with that key (`key_unknown`).
- The other server sees `403 peer_untrusted` on its next send. Its sender stops sending to that peer and shows the reason on the federation page.
- Key rotation: run the handshake again. The new key arrives as a second key on the existing peer (matched by `InstanceId`). It is not used until the owner trusts it after the fingerprint check.

**A self-hosted server without the origin.**
- Config `Federation:HandshakeOrigin`, default `https://nomnomz.bot`. Empty means: no origin, manual exchange only.
- Each server publishes its descriptor at `GET /.well-known/federation-descriptor` (public data only).
- Manual exchange: the owner types the other server's address. The server fetches the descriptor, checks its signature, and stores the peer as `Pending`. The owners compare fingerprints and press *Trust*. With no network path, the owner can paste the descriptor JSON instead.
- The origin role runs only on the hosted deployment (`IsSaasDeploymentAsync`). On any other server the three `/federation/v1/handshake/*` routes answer `404`.

**Signed transport.**
- Inbound: `POST /api/v1/federation/inbound`. No user login (peers have no user token). Headers: `X-Federation-Instance`, `X-Federation-Key-Id`, `X-Federation-Algorithm`, `X-Federation-Signature`. Body: the `FederationEventEnvelope` JSON, at most 64 KB.
- The controller finds the peer by `X-Federation-Instance`. It refuses before the gateway when the peer is unknown or a signature header is missing. Then it calls `ReceiveInboundAsync`. Nothing is journaled on any refusal.
- Answers: `202` applied or accepted no-op; `401` for `signature_invalid`, `algorithm_unsupported`, `key_unknown`, or a missing header; `403` for `peer_untrusted` and `no_opt_in`; `409` for `replay`; `422` for `schema_invalid`. The body carries the reason code only.
- Freshness: an envelope whose `OccurredAt` is more than 10 minutes old or more than 2 minutes in the future is refused as `replay`. The journal `EventId` dedupe covers the rest.
- Rate limit per peer, through `IRateLimiterPartitionStore`.
- Outbound: `IFederationOutboundSender.SendAsync(peerId, envelope)`. It sends only to a `Trusted` peer with a `BaseUrl`. It signs every envelope with `SignAsync`; a signing failure means nothing is sent. It posts to `{BaseUrl}/api/v1/federation/inbound` with the four headers, through a named `HttpClient` ("federation") with the standard resilience handler. The later `FederationOutboundDispatcher` uses this sender; it is not part of WP-XTR-12.

**Threat list.**
- Forged request from a stranger: no trusted key, refused at gate 1 or 2.
- Tampered body in transit: the signature no longer matches, `signature_invalid`.
- Replayed old request: `EventId` dedupe and the freshness window, `replay`.
- Origin swaps a key during the handshake: the fingerprint check by the two owners catches it; trust stays `Pending`.
- Stolen `userCode`: it is single use, valid 10 minutes, rate limited, and only creates a `Pending` peer. Trust still needs the owner.
- Stolen `handshakeCode`: the attacker learns B's public descriptor only; no secret is in it.
- Flood of inbound requests: per-peer rate limit, body size cap, refusal before any database write.
- Unknown event type: `schema_invalid`, the closed accept-set.
- Stolen private key: the owner of the other server revokes the peer or deactivates the key; the owner of the leaking server rotates the key and runs the handshake again.
- Revoked peer keeps sending: refused at gate 2, nothing stored.

**Endpoints a builder adds.**
- Origin (hosted only): `POST /federation/v1/handshake/init`, `POST /federation/v1/handshake/accept`, `POST /federation/v1/handshake/poll`.
- Every server: `POST /api/v1/federation/inbound`, `GET /.well-known/federation-descriptor`.
- Dashboard API (`iam:manage`): `POST /api/v1/federation/handshake/start` (server A asks the origin), `POST /api/v1/federation/handshake/join` (server B types the code), `POST /api/v1/federation/peers/import` (manual exchange by address or pasted descriptor).

**Files a builder needs.**
- `Application/Contracts/Federation/IFederationHandshakeService.cs`, `IFederationOutboundSender.cs`, `FederationDescriptor.cs` (record plus fingerprint).
- `Infrastructure/Federation/FederationHandshakeOriginService.cs` (the origin cache steps), `FederationHandshakeClient.cs` (server A and B calls to the origin), `FederationOutboundSender.cs`, `FederationDescriptorSigner.cs` (reuses the canonical-bytes style of `FederationEventSigner`).
- `Api/Controllers/V1/FederationInboundController.cs`, `Api/Controllers/FederationHandshakeOriginController.cs`, `Api/Controllers/WellKnownFederationController.cs`; the dashboard routes go on `FederationController.cs`.
- `Infrastructure/DependencyInjection.cs`: the new services and the named `HttpClient`.
- `server/openapi/v1.json` and `dashboard/src/api/schema.d.ts`, made again from the code.
- Dashboard federation page: *Connect a server*, *Join with a code*, fingerprint display. New words in `en.json` and `nl.json`.
- Tests: `Infrastructure.Tests/Federation/FederationHandshakeTests.cs` (two servers exchange keys through one origin, both end with a `Pending` peer and the other's key; a second accept with the same code fails), `FederationOutboundSenderTests.cs` (every sent request carries a signature that `VerifyAsync` accepts; an untrusted peer gets nothing), `Api.Tests/Federation/FederationInboundControllerTests.cs` (unsigned, tampered, and revoked-peer requests answer 401 or 403 and leave the journal empty; a signed one returns 202 and adds one journal row).

## 2026-06-17-saas-architecture-flow

Derived from `spec/scaling-qos.md`, `spec/event-store.md`, `spec/twitch-eventsub.md`. The diagrams are cut. The load-bearing properties stay.

- **Only the delivery differs.** SaaS: Twitch conduit webhook, then nginx, then a webhook controller in some instance (HMAC verify). Self-host: one WebSocket receive loop. Both build the same `EventSubNotification` and call the same `INotificationDispatcher`. Everything below is identical code: dedupe (UUIDv5 of message id), store, publish, route by type, outcomes.
- **ACK is webhook-only.** The controller returns 200 after the durable store (store-then-ack). A WebSocket has no per-event ack. The SaaS webhook transport is not built (see Deployment profile).
- **Stateless, identical instances.** Any instance serves any tenant. Durable state lives in Postgres and Redis. One conduit is shared by N instances. One instance at a time manages it (`IRunOnceGuard`). Self-host is the one-instance case.
- **Hot path = one bounded append.** The edge writes a `CommandLogEntry` and ACKs. Real work runs on the worker tier: per-tenant fair scheduler, 3 lanes (critical chat and moderation never shed, background sheds first).
- **`EventJournal` is the source of truth.** Events are journaled in the same transaction as the state write. Projections pull from a checkpoint and are rebuildable. The bus only notifies live, so a bus outage loses nothing.
- **Swaps for self-host:** SQLite for Postgres; in-memory for Redis; OS vault for KMS (KEK). The compute path is the same.

## 2026-06-16-deployment-profile

- **Three profiles, one codebase:** `self_host_lite` (SQLite, in-memory cache, no Docker), `self_host_full` (Postgres + Redis, single tenant), `saas` (Postgres + Redis, multi-tenant). `saas` is RESTRICTED: you may not earn money with NomNomzBot: no selling it, and no paid hosting or paid service built on it. That right is reserved to NoMercy Labs.
- **Selection:** auto-detect (Docker/Postgres/Redis reachable gives full, else lite) plus override `App__DeploymentMode`.
- **First run:** a host probe (CPU, memory) sizes worker pools and limits; an explicit `Scaling:*` value wins (`spec/scaling-qos.md` §9). The wizard asks Simple or Advanced with no silent default: Simple = `novice`, Advanced = `expert`, stored as `DeploymentProfile.DefaultGuidanceLevel`. A bypassed setup falls back to `novice`. The live value is per-user `UserPreferences.GuidanceLevel`.
- **Data layer:** one provider-agnostic EF model (no Postgres-only column types), two migration sets that stay in sync (Postgres and `NomNomzBot.Migrations.Sqlite`). Postgres RLS is SaaS-only; self-host uses app-level tenant filters.
- **One boot-time switch** picks: DB provider, cache and pub/sub (Redis or in-memory), code executor (Wasmtime or Jint), token vault (envelope KMS or local AES), exposure model, and bot identity (custom per channel on hosted Pro+, shared bot on hosted base; self-host always custom).
- EventSub transport is not profile-selected: per-owner WebSocket runs on every profile. Conduit mode is the opt-in `EventSub:Conduits:Enabled` (default false).

## 2026-06-16-decisions-resolved

Binding. Items 1, 2, 3, 6, 9 came from the owner.

1. Rate limiting: one `IRateLimiterPartitionStore`, Redis adapter (SaaS) and in-memory adapter (self-host). Tiers: PRODUCT-ALIGNMENT D11.
2. Scripts: Jint is not a security boundary, so lite is single-trusted-operator only. Jint (self-host) and Wasmtime x86_64-Cranelift (SaaS) sit behind one `IScriptExecutor`. A multi-user lite must move to Wasmtime plus per-tenant process isolation.
3. OIDC issuer: OpenIddict, feature-gated (see federation-oidc).
4. Signing: HS256 to RS256/ES256 with JWKS is a hard dependency of federation and SSO.
5. StackExchange.Redis stays pinned at 2.13.17. A 3.x bump needs a reply-shape audit first (RESP3 default).
6. Wasmtime: an advisory subscription and fast-patch SLA are mandatory for the SaaS edge. x86_64-Cranelift only, never Winch or aarch64-Cranelift. Keep the host-call budget, wall-clock watchdog, WIT value-in/value-out, fail-closed unknown action/condition, and SSRF egress allowlist.
7. Logging: Serilog stays. Lite uses console output.
8. Multi-instance: `IRunOnceGuard` (no-op on lite, `pg_try_advisory_lock` on SaaS) is a hard dependency of any multi-instance deploy.
9. DataProtection (CVE-2026-40372): pin 10.0.7 or later on all profiles. Persist the key ring to the database and rotate it on every deploy (mandatory on SaaS-on-Linux).
10. Crypto-shred: O(1) DEK destroy is the committed erasure for `[PII-shred]` ciphertext. Row-level scrub plus a one-subject-per-event invariant gates only plaintext (`[PII-scrub]`) and multi-subject (gift sub, raid) paths.

**Seams, one owner each:** DEK lifecycle `gdpr-crypto.md`; Plane-C authorization `IPlatformIamService.AuthorizePlatformAsync` (here; `IIamAuditWriter` is the internal sink only); `IScriptExecutor` `custom-code.md`; `TtsApprovalQueueEntry` `tts.md`; `Channels.SongRequestPageToken` `music-sr.md`; `ICommandAction` `commands-pipelines.md` §3.13.

**Owner gaps, one shape each:**
- `IamPrincipal` is created only through `IPlatformIamService.CreatePrincipalAsync`.
- Twitch diagnostics authorization: `AuthorizeActionAsync("twitch:diagnostics:read")` in the service body (management, Moderator, read-only).
- Two enums: `EventSubTransportKind { WebSocket, Conduit, Webhook }` (wire) and `EventSubTransportMode { WebSocket, ConduitWebhook }` (deployment selector).
- Journal append goes through `IEventJournal.AppendAsync` plus `ITenantSequenceAllocator`.
- `BuiltinCommandContext(Guid BroadcasterId, Guid TriggeringUserId, CommunityRole TriggeringUserRole, ...)` binds every built-in `ExecuteAsync`.
- custom-code events inherit `DomainEventBase`; `BroadcasterId` comes from the base.
- `code:script:author`: management plane, floor Broadcaster, tier Critical.
- TTS dispatch: `IOverlayClient.TtsSpeak(TtsSpeakPayload)`; the utterance carries the bot-synthesized `AudioUrl`. No browser voice.
- `IFederationInboundTranslator.TranslateAndApplyAsync` maps `PayloadJson` by `FederatedEventType` and fails closed on unknown type or schema.
