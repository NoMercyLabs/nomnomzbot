# Spec: identity, auth, roles and onboarding

> Merged on 2026-12-13 from 9 files. Identity, login, roles, permissions, federation, integration OAuth and onboarding specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/identity-auth.md` (2026-09-30)
- `design/spec/platform-identity.md` (2026-10-16)
- `design/spec/role-login-scopes.md` (2026-10-16)
- `design/spec/roles-permissions.md` (2026-11-29)
- `design/spec/federation-oidc.md` (2026-09-30)
- `design/spec/integrations-oauth.md` (2026-09-30)
- `design/spec/onboarding-setup.md` (2026-08-22)
- `design/2026-06-16-roles-and-permissions.md` (2026-09-30)
- `design/2026-06-16-onboarding.md` (2026-09-30)

<!-- merged-from: design/spec/identity-auth.md | last change 2026-09-30 -->

# Identity-Auth — Interface Specification

**Status:** Implementable. Code from this directly. Grounded against the LOCKED schema
(`2026-06-16-database-schema.md`), onboarding / GDPR / deployment-profile / stack / decisions docs, and
the existing `server/src` code (extends, never duplicates or renames).

**Subsystem scope:** Users, Channels (tenant root — the streamer's ONE channel spanning platforms; each platform's presence is a `PlatformConnection` under it, `platform-identity.md` §0/§9.4), BotAccounts, OAuth token vault (per-tenant/per-subject
DEK envelope crypto, crypto-shred), AuthSessions + RefreshTokens, JWT issuance, and the
login / callback / refresh / logout HTTP surface. IPC dev-mode keys.

## Conventions (binding, applied throughout)

- Namespace `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way
  (never `.Result`/`.Wait()`). `Result<T>` over exceptions/null. Repository + `IUnitOfWork`, no raw
  `DbContext` in controllers. DI via typed interfaces, no MediatR, no Roslyn.
- Surrogate PKs are `Guid`; new entities use `Guid.CreateVersion7()` (app-side, never DB-default). Some legacy `Guid.NewGuid()` calls remain (e.g. `Service.Id`, `Channel.OverlayToken`, a few Infrastructure id generators).
  Twitch ids are indexed attribute columns (`string(50)`), never keys/FKs.
- **Tenant key `BroadcasterId` is `Guid`.** This widens the existing `ITenantScoped.BroadcasterId`
  (`string` → `Guid`) and `DomainEvent.BroadcasterId` / `IDomainEvent.BroadcasterId` / `ICurrentTenantService`
  (`string?` → `Guid?`) — the one-time rebuild change locked by schema §1.1 (owner decision #1). All
  signatures below assume the widened types.
- Soft-delete via `IsDeleted`/`DeletedAt` + EF10 named global query filter. Append-only tables carry
  `CreatedAt` only.
- App JSON: **Newtonsoft.Json** (per task convention). Inbound API responses: `StatusResponseDto<T>` /
  `PaginatedResponse<T>`. Controllers: `[ApiVersion("1.0")]` `[Route("api/v{version:apiVersion}/...")]`.

> **Migration note (extends existing code).** This subsystem replaces three live shapes:
> the flat-token `Service` entity → `IntegrationConnections` + `IntegrationTokens` (Domain E vault);
> the `string`-keyed `User`/`Channel` with raw-Twitch-id PKs → `Guid` surrogate PKs + `TwitchUserId`/
> `TwitchChannelId` attribute columns; the `int`-keyed `ChannelBotAuthorization` → `Guid`-keyed
> `ChannelBotAuthorizations` (E.4) + `BotAccounts` (E.3). The existing `IAuthService` /
> `ITwitchAuthService` / `IJwtTokenService` interfaces are **extended in place**
> (same files, same names) per the signatures here — not forked. **Token-at-rest crypto** (DEK lifecycle +
> field AEAD) is **not** redefined here: it is consumed from `gdpr-crypto.md` (`ISubjectKeyService` +
> `IFieldCipher`); the legacy `IEncryptionService` no longer exists (see §3.5).

---

## 1. Entities (owned by this subsystem)

Defined authoritatively in `2026-06-16-database-schema.md`; referenced here, not redefined. Each owns its
`DbSet` and an EF `IEntityTypeConfiguration<T>` in Infrastructure.

| Entity | Schema | Base | Key fields (type) | Notes |
|---|---|---|---|---|
| `User` | A.1 | `SoftDeletableEntity` | `Id Guid` PK; `TwitchUserId string(50)` uniq idx; `Platform string(20)`; `Username/UsernameNormalized string(255)`; `DisplayName/NickName string(255)?`; `EmailCipher string(512)?`; `SubjectKeyId Guid?` FK→CryptoKey; `PronounId int?` / `AltPronounId int?` FK→Pronouns; `IsPlatformPrincipal/IsBot/IsAnonymized/Enabled bool`; `LastSeenAt DateTime?` | **Rebuild:** `Id` `string`→`Guid`; raw Twitch id → `TwitchUserId`. `IsAdmin` bool → `IsPlatformPrincipal`. Email moves to `EmailCipher` (shred). |
| `UserIdentity` | A.6 | `SoftDeletableEntity` | `Id Guid` PK (UUIDv7); `UserId Guid` FK→User; `Provider string(20)`; `ProviderUserId string(100)`; `ProviderUsername string(255)`; `ProviderDisplayName string(255)?`; `ProviderAvatarUrl string(2048)?`; `IsPrimary bool`; `ConnectionId Guid?` FK→IntegrationConnection; `LinkedAt DateTime`; `LastLoginAt DateTime?` | One proven external account linked to a `User` (see §3.7). GLOBAL. Uniq `(Provider, ProviderUserId)` and `(UserId, Provider)`; exactly one primary per user. Tokens never live here — `ConnectionId` points at the user-level login connection in the vault. |
| `Channel` | A.2 | `SoftDeletableEntity` | `Id Guid` PK (= tenant id); `OwnerUserId Guid` uniq FK→User; `TwitchChannelId string(50)` uniq idx; `Name/NameNormalized string(25)`; `Status string(20)`; `SuspendedAt DateTime?`; `SuspendedReason string(500)?`; `DeploymentMode string(20)`; `BillingTierKey string(20)`; `OverlayToken string(36)` uniq; `IsOnboarded/IsLive/Enabled bool` | **Rebuild:** `Id` `string`→`Guid`; `OwnerUserId` FK replaces the `[ForeignKey(nameof(Id))]` shared-PK hack. `OwnerUserId` stays **unique**: one Channel per owner; platforms attach as `PlatformConnection` rows (A.7, `platform-identity.md` §1), so `TwitchChannelId` is a nullable projection of the `twitch` connection. |
| `AuthSession` | A.3 | `BaseEntity` | `Id Guid` PK; `UserId Guid` FK→User; `BroadcasterId Guid?` FK→Channel; `ClientType string(20)`; `IpAddressCipher string(255)?`; `UserAgent string(512)?`; `LastSeenAt/ExpiresAt DateTime`; `RevokedAt DateTime?` | New. Live login per device; parent of refresh tokens. Tenant-scoped (`ITenantScoped`). |
| `RefreshToken` | A.4 | `BaseEntity` | `Id Guid` PK; `SessionId Guid` FK→AuthSession; `UserId Guid` FK→User; `TokenHash string(64)` uniq; `PreviousTokenHash string(64)?`; `IssuedAt/ExpiresAt DateTime`; `ConsumedAt/RevokedAt DateTime?`; `RevokedReason string(30)?` | New. Hashed, single-use, rotating. Idx `(UserId, RevokedAt)`. |
| `IpcDevModeKey` | A.5 | `SoftDeletableEntity` | `Id Guid` PK; `KeyHash string(64)` uniq; `Label string(100)?`; `IsEnabled bool`; `CreatedByUserId Guid?` FK→User; `ExpiresAt DateTime?` | New. Opt-in local-IPC gate (off by default, never remote). GLOBAL. |
| `IntegrationConnection` | E.1 | `SoftDeletableEntity` | `Id Guid` PK; `BroadcasterId Guid?` FK→Channel (null=platform/global); `Provider string(20)`; `ProviderAccountId string(255)?`; `ProviderAccountName string(255)?`; `Status string(20)`; `Scopes text` [VC:JSON `List<string>`]; `ClientId string(512)?`; `IsByok bool`; `Settings text?` [VC:JSON]; `ConnectedByUserId Guid?`; `ConnectedAt/LastRefreshedAt/LastErrorAt DateTime?`; `ConsecutiveFailureCount int` | **Replaces** `Service`. Uniq `(BroadcasterId, Provider, ProviderAccountId)`. |
| `IntegrationToken` | E.2 | `SoftDeletableEntity` | `Id Guid` PK; `ConnectionId Guid` FK→IntegrationConnection; `BroadcasterId Guid?` FK→Channel (denorm RLS); `TokenType string(10)` (`access`/`refresh`/`app`); `CipherText text`; `Nonce string(64)?`; `EncryptionKeyId Guid` FK→CryptoKey; `ExpiresAt/RotatedAt DateTime?` | **Replaces** `Service.AccessToken/RefreshToken`. Uniq `(ConnectionId, TokenType)`. Ciphertext = `[PII-shred]`. |
| `BotAccount` | E.3 | `SoftDeletableEntity` | `Id Guid` PK; `IdentityType string(10)` (`shared`/`custom`); `Platform string(20)`; `BotUserId string(50)` uniq; `BotUsername string(255)`; `ConnectionId Guid?` FK→IntegrationConnection; `IsActive bool` | New. GLOBAL. Idx `(Platform, IdentityType)`. One shared + optional per-channel custom. |
| `ChannelBotAuthorization` | E.4 | `SoftDeletableEntity` | `Id Guid` PK (was `int`); `BroadcasterId Guid` FK→Channel; `BotAccountId Guid` FK→BotAccount; `AuthorizedAt DateTime`; `AuthorizedByUserId Guid?`; `BotJoinedAt DateTime?`; `IsActive bool` | **Replaces** the `int`-keyed entity. Uniq `(BroadcasterId, BotAccountId)`. |
| `CryptoKey` | Q.1 | `BaseEntity` | `Id Guid` PK; `KeyScope string(20)` (`tenant`/`subject`/`platform`); `BroadcasterId Guid?` FK→Channel; `SubjectIdHash string(64)?`; `WrappedKeyMaterial text?`; `KekReference string(255)?`; `Provider string(20)` (`kms_envelope`/`local_aes`); `Algorithm string(30)`; `Status string(20)` (`active`/`rotating`/`destroyed`); `DestroyedAt DateTime?`; `ErasureRequestId Guid?`; `RotatedFromKeyId Guid?` FK→CryptoKey | **Co-owned with crypto/GDPR subsystem.** This subsystem owns the *vault read/write/shred* surface; the GDPR subsystem owns erasure orchestration. Mixed scope (platform rows have no `BroadcasterId`). |

`Pronoun` (R.1) and `UserPreferences` (R.2) are referenced (FK target / per-user prefs) but owned by the
lookups/preferences subsystem — not redefined here.

**Enum value sets (stored as `string`, [VC:enum]):**
`Platform` (`AuthEnums.Platform`, streaming platforms) = `twitch|kick|youtube`. `LoginProvider` (`AuthEnums.LoginProvider`, ranges over `UserIdentity.Provider`) = the `Platform` set plus login-only `twitter`. `Channel.Status` = `active|suspended|churned|platform_banned`.
`Channel.DeploymentMode` = `saas|self_host_lite|self_host_full`. `AuthSession.ClientType` =
`web|desktop|mobile|ipc_dev`. `RefreshToken.RevokedReason` = `logout|rotation|reuse_detected|erasure|admin`.
`IntegrationConnection.Provider` (`AuthEnums.IntegrationProvider`) = `twitch|spotify|discord|youtube|kick|kick_bot|patreon|shopify|treatstream|azure_tts|elevenlabs|marketplace` (a channel's own Twitch bot connection is stored as `twitch_bot`).
`IntegrationConnection.Status` = `connected|expired|revoked|needs_reauth|pending`.
`IntegrationToken.TokenType` = `access|refresh|app`. `BotAccount.IdentityType` = `shared|custom`.
`CryptoKey.KeyScope` = `tenant|subject|platform`. `CryptoKey.Provider` = `kms_envelope|local_aes`.

---

## 2. Domain events

Namespace `NomNomzBot.Domain.Events`. Every event is a `sealed record` inheriting the canonical
`DomainEventBase` (`platform-conventions.md` §2.0): `Guid EventId` (UUIDv7), `DateTimeOffset OccurredAt`,
`Guid BroadcasterId`. Events **inherit** `EventId` / `OccurredAt` / `BroadcasterId` from the base and **must
NOT redeclare them** (the inherited `init` properties are set by the publisher); each record adds only its own
payload fields. Published via `IEventBus`. **Tenant-scoped events** set the inherited `BroadcasterId` to the
owning channel; **platform-scoped events** leave it at `Guid.Empty` — the canonical platform-level sentinel per
`DomainEventBase`, **not `null`**. The platform-bot events below (`BotAccountAuthorizedEvent` for the shared
bot, etc.) carry `Guid.Empty`.

```csharp
public sealed record UserRegisteredEvent(Guid UserId, string TwitchUserId, string Username, string Platform) : DomainEventBase;
public sealed record UserLoggedInEvent(Guid UserId, Guid SessionId, string ClientType) : DomainEventBase;
public sealed record UserLoggedOutEvent(Guid UserId, Guid SessionId, string Reason) : DomainEventBase;

public sealed record ChannelOnboardedEvent(Guid OwnerUserId, string TwitchChannelId, string Name) : DomainEventBase;
public sealed record ChannelSuspendedEvent(string Status, string? Reason, Guid? ActorUserId) : DomainEventBase;
public sealed record ChannelReinstatedEvent(Guid? ActorUserId) : DomainEventBase;

public sealed record IntegrationConnectedEvent(Guid ConnectionId, string Provider, string ProviderAccountId) : DomainEventBase;
public sealed record IntegrationDisconnectedEvent(Guid ConnectionId, string Provider, string Reason) : DomainEventBase;
public sealed record IntegrationTokenRefreshedEvent(Guid ConnectionId, string Provider, DateTime ExpiresAt) : DomainEventBase;
public sealed record IntegrationNeedsReauthEvent(Guid ConnectionId, string Provider, int ConsecutiveFailureCount) : DomainEventBase;

public sealed record BotAccountAuthorizedEvent(Guid BotAccountId, string IdentityType, string BotUsername) : DomainEventBase;
public sealed record BotAccountDisconnectedEvent(Guid BotAccountId, string Reason) : DomainEventBase;

public sealed record RefreshTokenReuseDetectedEvent(Guid UserId, Guid SessionId, string TokenHash) : DomainEventBase;
public sealed record CryptoKeyShreddedEvent(Guid CryptoKeyId, string KeyScope, Guid? ErasureRequestId) : DomainEventBase;
```

> `IntegrationConnectedEvent` / `IntegrationDisconnectedEvent` already exist (live, `string`-keyed). Widen
> their fields to the shapes above; do not create parallel records.

---

## 3. Service interfaces

All in `NomNomzBot.Application`. One responsibility per interface. Constructor-injected, called directly.

### 3.1 `IAuthService` — `Application/Identity/Services/IAuthService.cs`

As built, `IAuthService` is **Twitch-specific**: the Twitch user login (OAuth + device code), the platform-shared bot, the per-channel custom bot, and refresh/logout. Ids are `Guid`; every method returns `Result<T>`.

The **provider-generic login (D2) is not on `IAuthService`.** `AuthController` orchestrates it through the login seams: `ILoginProviderRegistry` (descriptors + `EnabledAsync`; unknown provider → 404 `UNKNOWN_PROVIDER`, disabled → 403 `PROVIDER_DISABLED`), `ILoginIdentityProvider` (device grant: `StartDeviceAsync` / `PollDeviceAsync` → `ExternalIdentityProof`), `IAuthCodeLoginProvider` (auth-code + PKCE: `BuildAuthorizeUrlAsync` / `ExchangeCodeAsync` → `ExternalIdentityProof`), and `IExternalLoginService.LoginAsync(proof, context)`, which resolves or creates the `User` + primary `UserIdentity` through `IUserIdentityService`, links the vaulted login connection, and opens a **tenant-less** `AuthSession` (a brand-new non-Twitch user has no channel yet; they land on the channel picker). Twitch keeps its own richer path (`IAuthService` below), which also onboards the owner's `Channel` + `twitch` `PlatformConnection`. `provider=twitch` on the generic routes delegates to the `IAuthService` methods.

```csharp
namespace NomNomzBot.Application.Identity.Services;

public interface IAuthService
{
    // ── User OAuth (redirect flow) ────────────────────────────────────────────
    Task<Result<string>> GetTwitchOAuthUrl(string? state = null, string? baseUrl = null, Guid? broadcasterHint = null, CancellationToken cancellationToken = default);
    // Behavior: builds the Twitch authorize URL with progressive streamer scopes; `broadcasterHint` widens the scope set for a returning operator. No state change.

    Task<Result<AuthResultDto>> HandleTwitchCallbackAsync(OAuthCallbackDto callback, AuthContextDto context, CancellationToken cancellationToken = default);
    // Behavior: exchanges code→Twitch tokens; upserts User via IUserIdentityService.ResolveUserAsync("twitch", providerUserId, getOrCreate: true)
    // + Channel (tenant root, IsOnboarded on first login) + its `twitch` PlatformConnection; vaults the user's Twitch tokens via IIntegrationTokenVault;
    // opens an AuthSession; issues JWT + rotating RefreshToken. Emits UserRegisteredEvent (first time), ChannelOnboardedEvent (first onboarding), UserLoggedInEvent.

    // ── Device Code Flow login (no client secret; NomNomzBot's shipped public client id) ──
    Task<Result<DeviceCodeStartDto>> StartTwitchDeviceLoginAsync(CancellationToken cancellationToken = default);
    Task<Result<DeviceCodeStartDto>> StartTwitchDeviceLoginForScopesAsync(IReadOnlyList<string> scopes, CancellationToken cancellationToken = default);
    Task<Result<DeviceLoginPollDto>> PollTwitchDeviceLoginAsync(string deviceCode, AuthContextDto context, CancellationToken cancellationToken = default);
    // Behavior: the operator approves a short user code at twitch.tv/activate; the client polls. Status is pending | slow_down | authorized | expired | denied | error
    // (DeviceLoginStatus). On authorized the poll opens a session exactly like the callback path.

    // ── Refresh / logout ──────────────────────────────────────────────────────
    Task<Result<AuthResultDto>> RefreshTokenAsync(string refreshToken, AuthContextDto context, CancellationToken cancellationToken = default);
    // Behavior: validates+consumes the presented refresh token (single-use rotation); on reuse of a consumed/revoked token,
    // revokes the whole session lineage and emits RefreshTokenReuseDetectedEvent. On success issues a new JWT + RefreshToken.

    Task<Result> LogoutAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);
    // Behavior: revokes the AuthSession + all its refresh tokens (RevokedReason=logout) and the session's `sid` (§3.7). Emits UserLoggedOutEvent. Vault untouched.

    Task<Result<int>> LogoutAllAsync(Guid userId, CancellationToken cancellationToken = default);
    // Behavior: revokes every active session of the user; returns the count.

    // ── Platform bot (NomNomzBot) — platform plane, BroadcasterId=null ────────
    Task<Result<string>> GetTwitchBotOAuthUrl(string? state = null, string? baseUrl = null, CancellationToken cancellationToken = default);
    Task<Result<BotStatusDto>> HandleTwitchBotCallbackAsync(OAuthCallbackDto callback, CancellationToken cancellationToken = default);
    // Behavior: exchanges code; upserts the shared BotAccount (IdentityType=shared); vaults its tokens under a platform IntegrationConnection (BroadcasterId=null).
    // Emits BotAccountAuthorizedEvent (BroadcasterId=Guid.Empty/platform sentinel).
    Task<Result<DeviceCodeStartDto>> StartBotDeviceLoginAsync(CancellationToken cancellationToken = default);
    Task<Result<DeviceBotPollDto>> PollBotDeviceLoginAsync(string deviceCode, CancellationToken cancellationToken = default);
    Task<Result<BotStatusDto>> GetBotStatusAsync(CancellationToken cancellationToken = default);
    Task<Result> DisconnectBotAsync(CancellationToken cancellationToken = default);
    // Behavior: marks the shared BotAccount inactive; revokes vaulted bot tokens. Emits BotAccountDisconnectedEvent.

    // ── Custom (white-label) bot — per-channel, BroadcasterId=channelId. The shared platform BotAccount is the default for every
    //    channel; a custom bot identity is gated on IBillingTierService.AllowsCustomBotName (tier N.1) and fails NOT_ENTITLED otherwise. ──
    Task<Result<string>> GetTwitchChannelBotOAuthUrl(Guid broadcasterId, string? state = null, string? baseUrl = null, CancellationToken cancellationToken = default);
    Task<Result<BotStatusDto>> HandleTwitchChannelBotCallbackAsync(Guid broadcasterId, OAuthCallbackDto callback, CancellationToken cancellationToken = default);
    Task<Result<DeviceCodeStartDto>> StartChannelBotDeviceLoginAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task<Result<DeviceBotPollDto>> PollChannelBotDeviceLoginAsync(Guid broadcasterId, string deviceCode, CancellationToken cancellationToken = default);
    // Behavior: exchanges code / polls; upserts a custom BotAccount + a ChannelBotAuthorization (BroadcasterId, BotAccountId); vaults tokens.
    // The entitlement is checked BEFORE Twitch is polled, so no token is ever issued to a channel whose plan lacks its own bot. Emits BotAccountAuthorizedEvent.
    Task<Result<BotStatusDto>> GetChannelBotStatusAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    Task<Result> DisconnectChannelBotAsync(Guid broadcasterId, CancellationToken cancellationToken = default);
    // Behavior: deactivates the ChannelBotAuthorization; revokes that bot's vaulted tokens. Emits BotAccountDisconnectedEvent.
}
```

### 3.2 `IJwtTokenService` — `Application/Abstractions/Auth/IJwtTokenService.cs`

Widens `userId` to `Guid`; adds the resolved tenant + session to the issued claims, plus the login provider and the act-as claims (§3.7). Signing is config-selected (`Jwt:Algorithm`: HS256 default, RS256/ES256 asymmetric; decisions doc #4) behind the unchanged interface. Claim names: `tenant`, `sid`, `act` (constants on `JwtTokenService`).

```csharp
namespace NomNomzBot.Application.Abstractions.Auth;

public interface IJwtTokenService
{
    string GenerateAccessToken(
        Guid userId, string username, Guid? broadcasterId, Guid sessionId,
        IEnumerable<string>? roles = null, string? idp = null,
        string? actorUserId = null, DateTime? maxExpiresAt = null);
    // Behavior: mints a short-lived access JWT (sub=userId, tenant=broadcasterId, sid=sessionId, idp=login provider, act=actorUserId when acting as someone).
    // Lifetime = Jwt:ExpiryMinutes (default 60), clamped to `maxExpiresAt` when given (an act-as token never outlives its support grant). No persistence. Pure.

    string GenerateRefreshTokenValue();
    // Behavior: returns a cryptographically-random opaque refresh token string (RNG). The CALLER hashes+persists it; the JWT layer never stores it.

    ClaimsPrincipal? ValidateAccessToken(string token);
    // Behavior: validates signature+lifetime+issuer/audience with the pinned algorithm; returns the principal or null. No state change.

    TokenValidationParameters GetValidationParameters();
    // Behavior: the same parameters JwtBearer uses; consumers that must inspect an expired token clone it and switch lifetime validation off.
}
```

> `GenerateRefreshToken(userId, username)` (legacy) is **removed** — refresh tokens are opaque random values hashed into `RefreshTokens`, not self-describing JWTs. `GenerateToken` → `GenerateAccessToken`. The implementation still uses `JwtSecurityTokenHandler` (`System.IdentityModel.Tokens.Jwt`); that handler stays until **S-JWT-HANDLER** moves it to `JsonWebTokenHandler`.

### 3.3 `ISessionService` — `Application/Identity/Services/ISessionService.cs`

Owns the `AuthSessions` + `RefreshTokens` lifecycle (extracted from `IAuthService` for single
responsibility; `IAuthService` calls it).

```csharp
namespace NomNomzBot.Application.Identity.Services;

public interface ISessionService
{
    Task<Result<SessionTokensDto>> CreateSessionAsync(Guid userId, Guid? broadcasterId, AuthContextDto context, CancellationToken ct = default);
    // Behavior: inserts an AuthSession + an initial hashed RefreshToken; returns the access JWT + raw refresh token (raw value returned once, only the hash persisted).

    Task<Result<SessionTokensDto>> RotateAsync(string rawRefreshToken, AuthContextDto context, CancellationToken ct = default);
    // Behavior: looks up by TokenHash; if already ConsumedAt/RevokedAt → reuse: revoke the lineage, emit RefreshTokenReuseDetectedEvent, return failure.
    // Else marks it ConsumedAt, inserts a successor (PreviousTokenHash set), returns fresh tokens. Single-use chain.

    Task<Result> RevokeSessionAsync(Guid sessionId, string reason, CancellationToken ct = default);
    // Behavior: sets AuthSession.RevokedAt and revokes all its non-revoked RefreshTokens with the reason.

    Task<Result<int>> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken ct = default);
    // Behavior: revokes every active session + refresh token for the user (used by logout-all and erasure). Returns count revoked. Uses the (UserId, RevokedAt) index.

    Task<Result<AuthSessionDto>> ValidateSessionAsync(Guid sessionId, CancellationToken ct = default);
    // Behavior: returns the session if not revoked/expired; updates LastSeenAt. Failure if revoked/expired/missing.

    Task<Result<AuthSessionDto>> PeekSessionAsync(string rawRefreshToken, CancellationToken ct = default);
    // Behavior: read-only — resolves the session a LIVE raw refresh token belongs to WITHOUT consuming or rotating it (no LastSeenAt write, never counts as reuse, never revokes).
    // Used where a browser navigation carries only the HttpOnly refresh cookie, e.g. the streamer authorize redirect widening its scope set for a returning operator,
    // and logout-while-acting resolving the operator's own session. Fails for a consumed, revoked, expired or unknown token.
}
```

Lifetimes as built: access token 1 hour (`Jwt:ExpiryMinutes`), refresh token 30 days, session 30 days.

### 3.4 `IIntegrationTokenVault` — `Application/Identity/Services/IIntegrationTokenVault.cs`

The crypto-shred-ready OAuth token vault (Domain E + Q). **Replaces** all direct
`Service.AccessToken`/`RefreshToken` access. Sits over the canonical crypto primitives owned by
`gdpr-crypto.md` — `IFieldCipher` (AES-256-GCM AEAD) + `ISubjectKeyService` (DEK lifecycle), composed by `ITokenProtector`; see §3.5.

```csharp
namespace NomNomzBot.Application.Identity.Services;

public interface IIntegrationTokenVault
{
    Task<Result<IntegrationConnectionDto>> UpsertConnectionAsync(UpsertConnectionDto request, CancellationToken ct = default);
    // Behavior: upserts an IntegrationConnection (by BroadcasterId+Provider+ProviderAccountId); does NOT store secrets. Emits IntegrationConnectedEvent on first connect.

    Task<Result> StoreTokensAsync(Guid connectionId, StoreTokensDto tokens, IReadOnlyList<string>? grantedScopes = null, CancellationToken ct = default);
    // Behavior: AES-256-GCM-encrypts access/refresh/app tokens (AAD = tenantId‖provider‖tokenType‖keyVersion) via ITokenProtector (IFieldCipher under the connection's tenant/subject DEK,
    // created via ISubjectKeyService if absent — see gdpr-crypto.md §3.4); when `grantedScopes` is given, calls IScopeGrantService.ReconcileGrantedScopesAsync (§3.4a); upserts IntegrationTokens rows; sets Status=connected, resets ConsecutiveFailureCount. Emits IntegrationTokenRefreshedEvent.

    Task<Result<DecryptedTokenDto>> GetAccessTokenAsync(Guid connectionId, CancellationToken ct = default);
    // Behavior: decrypts the access token; if expired and a refresh token exists, returns the stored (still-encrypted-at-rest) value without auto-refresh (refresh is the provider service's job). Failure if the DEK is destroyed (crypto-shredded).

    Task<Result<DecryptedTokenDto>> GetRefreshTokenAsync(Guid connectionId, CancellationToken ct = default);
    // Behavior: decrypts the refresh token for a provider-side refresh call. Same shred-failure semantics.

    Task<Result> MarkRefreshFailureAsync(Guid connectionId, string error, CancellationToken ct = default);
    // Behavior: increments ConsecutiveFailureCount, stamps LastErrorAt; at threshold sets Status=needs_reauth and emits IntegrationNeedsReauthEvent (drives backoff/re-auth UI).

    Task<Result> RevokeConnectionAsync(Guid connectionId, string reason, CancellationToken ct = default);
    // Behavior: soft-deletes IntegrationTokens, sets Status=revoked; best-effort provider-side token revoke. Emits IntegrationDisconnectedEvent. Does NOT destroy the DEK (other rows may share it).

    Task<Result<IReadOnlyList<IntegrationConnectionDto>>> ListConnectionsAsync(Guid? broadcasterId, CancellationToken ct = default);
    // Behavior: lists connections for a tenant (or platform/global when null). Read-only; never returns ciphertext.
}
```

### 3.4a `IScopeGrantService` — progressive scopes: grant-aware enable + drop detection

Progressive scopes are **grant-aware**: enabling a feature triggers **no OAuth** when the scopes it needs are already on the connection, and a **dropped** scope degrades only the features that needed it — never a blind re-auth. `IntegrationConnection.Scopes` is the stored grant set; this service keeps it truthful and gates feature enablement on it.

```csharp
namespace NomNomzBot.Application.Identity.Services;

public interface IScopeGrantService
{
    // The Twitch scopes a feature requires (static FeatureScopeMap registry). Pure lookup.
    IReadOnlyList<string> RequiredScopesFor(string featureKey);

    // Decides whether enabling `featureKey` needs user interaction.
    //  • RequiredScopesFor(feature) ⊆ connection.Scopes  → AlreadyGranted=true, no URL: caller enables now, ZERO OAuth.
    //  • otherwise → AlreadyGranted=false + an authorize URL requesting (connection.Scopes ∪ required), so the user
    //    consents once to just the delta. Twitch skips the consent screen when all requested scopes are already
    //    authorized (force_verify defaults to false), so the common path is silent even here.
    Task<Result<ScopeGrantState>> EnsureFeatureScopesAsync(Guid broadcasterId, string featureKey, string? baseUrl = null, CancellationToken ct = default);

    // Reconciles stored Scopes to the AUTHORITATIVE granted set from a token response or
    // GET id.twitch.tv/oauth2/validate. Called on EVERY token store/refresh (and an optional periodic validate
    // sweep to catch out-of-band changes between refreshes).
    //  dropped = previousScopes \ actualScopes; if non-empty → emits ScopesDroppedEvent and disables every feature
    //  whose RequiredScopesFor is no longer satisfied (a removed scope silently degrades, never silently keeps
    //  calling a now-forbidden endpoint). Returns the dropped scopes. Distinct from MarkRefreshFailureAsync →
    //  needs_reauth (token unusable); this is a still-valid token that simply lost a scope.
    Task<Result<IReadOnlyList<string>>> ReconcileGrantedScopesAsync(Guid connectionId, IReadOnlyList<string> actualScopes, CancellationToken ct = default);
}

public sealed record ScopeGrantState(bool AlreadyGranted, string? IncrementalAuthorizeUrl, IReadOnlyList<string> MissingScopes);
```

**Wiring (binding):** `IIntegrationTokenVault.StoreTokensAsync` calls `ReconcileGrantedScopesAsync` with the token's `scope` set (the `grantedScopes` argument) on every store/refresh, so `Scopes` is never stale. `ScopesDroppedEvent(Guid BroadcasterId, string Provider, IReadOnlyList<string> DroppedScopes, IReadOnlyList<string> DisabledFeatures)` joins the §2 domain-event catalogue (handlers: disable the affected feature toggles + surface a "reconnect to restore X" prompt in the dashboard). Twitch exposes **no per-scope revoke** — a full app disconnect invalidates the token and flows through the refresh-failure → `needs_reauth` path; a partial scope loss arises only from re-authorizing with a narrower set or a Twitch scope deprecation, both caught by reconciliation.

### 3.5 DEK lifecycle + field AEAD — **consumed, not redefined** (owner: `gdpr-crypto.md`)

> **Single owner: `gdpr-crypto.md` §3.** The per-subject/tenant DEK lifecycle (`CryptoKey`) and the AEAD
> data-plane primitive are authored there; this subsystem **consumes** them and does not redefine a parallel
> interface. The canonical types as built:
> - **`ISubjectKeyService`** (`NomNomzBot.Application.Services`) — per-subject/tenant DEK create/get/rotate/destroy
>   lifecycle over `CryptoKey` + `KeyUsageBinding`. Members: `GetOrCreateSubjectKeyAsync`,
>   `GetOrCreateTenantKeyAsync`, `GetOrCreatePlatformKeyAsync`, `ProtectAsync`/`UnprotectAsync`, `RotateKeyAsync`,
>   `ResolveSubjectKeysAsync`, **`DestroyKeyAsync(Guid cryptoKeyId, Guid erasureRequestId, …)`** (the O(1) crypto-shred).
> - **`IFieldCipher`**, **`IKeyVault`** (`local_aes` / `kms_envelope` KEK custody), **`ISubjectKeyStore`** (the DEK
>   registry, persisted in `CryptoKey`) and **`ITokenProtector`** (the token-sealing facade over the three) — all in
>   `NomNomzBot.Application.Common.Interfaces.Crypto`. `IFieldCipher` is AES-256-GCM AEAD with AAD =
>   `tenantId‖provider‖tokenType‖keyVersion`; it is the single AEAD primitive.
>
> `IIntegrationTokenVault` (§3.4) seals through `ITokenProtector`; there is **one** AEAD primitive across the
> platform. The legacy AES-CBC `IEncryptionService` (no MAC, no AAD) has been deleted, and no `IKdf` interface exists.

### 3.6 `ICurrentTenantService` / `ICurrentUserService` — `Application/Abstractions/Auth/`

```csharp
public interface ICurrentTenantService
{
    Guid? BroadcasterId { get; }
    bool HasTenant { get; }
    void SetTenant(Guid broadcasterId);
    void Clear();   // drops tenant context so a background service can be reused across tenants
}

public interface ICurrentUserService
{
    string? UserId { get; }            // the JWT `sub`, as a string (callers parse to Guid)
    string? Username { get; }
    bool IsAuthenticated { get; }
    bool IsPlatformPrincipal { get; }  // JWT `admin` role claim, sourced from User.IsPlatformPrincipal at login
    ImpersonationContext? Impersonation { get; }   // non-null only on an act-as token (§3.7)
}

public sealed record ImpersonationContext(Guid OperatorUserId, Guid SubjectUserId, Guid SessionId);
```

Tenant id widened `string?`→`Guid?`; `IsPlatformPrincipal` replaces the old `IsAdmin` read; `Impersonation` surfaces the true operator + session ambiently so every journalled write during an act-as request attributes both actors.

### 3.7 Act-as tokens, `sid` revocation, linked identities, refresh custody

**Act-as tokens (impersonation = full identity swap).** An operator with an open support-access grant (an `IamRoleAssignment`) acts as a channel member. `ImpersonationTokenMinter` calls `IJwtTokenService.GenerateAccessToken` with the **target's** identity and roles (`user`, plus `admin` only if the target is a platform principal), `tenant` = the target's own oldest channel (null for a moderator or viewer), `sid` = the **grant id**, `act` = the operator's user id (non-authoritative; never a role), and `maxExpiresAt` = the grant's expiry. It is access-only — no refresh token — and never outlives the grant.
- *Validation.* JwtBearer `OnTokenValidated` rejects an act-as token unless its grant is still open (`ImpersonationSessionCheck` → `IImpersonationSessionService.IsActiveAsync` = grant not revoked, not expired, and `sid` not revoked). Ending the grant any way — operator Exit, ending the support session, an IAM revoke, the expiry job — stops the token at once.
- *Transport.* Web: an httpOnly `nnz_act_as` cookie (`SameSite=Strict`, `Path=/api/v1/auth`, `Secure` when the public origin is HTTPS). Native: `RefreshTokenRequest.ActAsToken` in the body.
- *Refresh.* `POST auth/refresh` with an act-as token calls `IImpersonationSessionService.RefreshAsync`, which re-mints the same subject under the same grant only while the grant is open, the token names the grant's operator, and the subject is still a member of the scope channel; the response carries `impersonation { sessionId, expiresAt }` and no refresh token. Otherwise it fails `IMPERSONATION_ENDED`, the cookie is cleared, and the operator's own refresh runs.
- *Exit.* `POST auth/impersonation/exit` ends the support session (audited, `sid` revocation, owner notice), clears `nnz_act_as`, and hands back the **operator's own** session (web via the refresh cookie, native via a body refresh token). Logout / logout-all while acting affect the operator only — never the impersonated user's sessions. Only Exit shows the admin; the swap is total (`ICurrentUserService.Impersonation` is the one place both actors are visible).

**`sid` revocation (PRODUCT-ALIGNMENT D10).** Access tokens stay 60 minutes; an in-flight token must still stop authenticating the moment its session ends. `ISessionRevocationService` (`RevokeAsync(sid)` / `IsRevokedAsync(sid)`, singleton) records revoked `sid`s in the durable `ICacheService` (Redis where configured, in-process otherwise) behind a short per-process cache. JwtBearer `OnTokenValidated` (`SessionRevocationCheck`) rejects a token whose `sid` is revoked; a missing or unparsable `sid` is not treated as revoked here (it fails elsewhere). Logout, logout-all and support-session end revoke the `sid`.

**Linked identities.** A user has 1..n `UserIdentity` rows (§1), at most one per provider, exactly one primary; any of them can log the user in. `IUserIdentityService` = `ListAsync` / `ResolveUserAsync` / `LinkAsync` / `UnlinkAsync` / `SetPrimaryAsync` / `MergeIdentitiesAsync`. The self-scoped routes (§5) key on the JWT `sub` — no tenant, no Gate-2. Auth-code + PKCE providers (kick, twitter) return the provider's authorize URL from `identities/{provider}/link`, and the shared `{provider}/callback` finishes the link because the server-side state carries the caller's id; device-grant providers (youtube) return the device start and the client polls `identities/{provider}/link/poll` (authenticated; it attaches the proven identity and never mints a session). Twitch is the primary sign-in and is not linkable through these routes. Errors: `IDENTITY_NOT_FOUND`→404; `PRIMARY_IDENTITY`, `LAST_IDENTITY`, `IDENTITY_ALREADY_LINKED`, `PROVIDER_ALREADY_LINKED`→409.

**Refresh custody.** Custody is decided by what the request itself carries, never by a caller-controlled `?client=` flag on refresh (S098c). Web: the refresh token lives only in the `nnz_refresh_token` HttpOnly cookie (`SameSite=Lax`, `Path=/api/v1/auth`, 30 days, `Secure` when the public origin is HTTPS) and is stripped from the JSON body; the device-poll and callback routes set it (`?client=web`). A valueless companion `nnz_session` cookie (`Path=/`, presence only) exists purely so the root route can tell a returning visitor from a new one — real authentication still runs on the refresh token. A cookie-borne refresh additionally requires an allowed `Origin` (`SameSite=Lax` alone still lets a top-level cross-site navigation attach the cookie). Native clients keep the token in the response body / their own vault (no browser XSS surface) and send it in `RefreshTokenRequest.RefreshToken`. Logout deletes both cookies with the same `Path` they were set with. The refresh token is **never** in `localStorage`. Rotation is single-use; reuse of a consumed token revokes the whole lineage (§3.3).

---

## 4. DTOs / contracts

`AuthDtos.cs` / `DeviceLoginDtos.cs` (`NomNomzBot.Application.Identity.Dtos`) — extend existing:

```csharp
public sealed record AuthResultDto(string AccessToken, string RefreshToken, DateTime ExpiresAt, UserDto User);          // existing — User.Id now Guid-as-string
public sealed record OAuthCallbackDto { public required string Code { get; init; } public string? State { get; init; } public string? RedirectUri { get; init; } } // existing
public sealed record RefreshTokenRequest(string? RefreshToken, string? ActAsToken = null);                              // existing — RefreshToken null when the web cookie carries it; ActAsToken = native act-as session (§3.7)

public sealed record AuthContextDto(string ClientType, string? IpAddress, string? UserAgent);                          // new — request fingerprint for the session
public sealed record SessionTokensDto(string AccessToken, string RawRefreshToken, DateTime AccessExpiresAt, DateTime RefreshExpiresAt, Guid SessionId);
public sealed record AuthSessionDto(Guid Id, Guid UserId, Guid? BroadcasterId, string ClientType, DateTime LastSeenAt, DateTime ExpiresAt, bool IsRevoked);
public sealed record BotStatusDto(bool Connected, string? Login, string? DisplayName, string? ProfileImageUrl);        // existing (already in IAuthService.cs)
```

`IntegrationDtos.cs` (`NomNomzBot.Application.Identity.Dtos`) — new:

```csharp
public sealed record UpsertConnectionDto(Guid? BroadcasterId, string Provider, string? ProviderAccountId, string? ProviderAccountName, IReadOnlyList<string> Scopes, string? ClientId, bool IsByok, Guid? ConnectedByUserId, string? SettingsJson);
public sealed record StoreTokensDto(string AccessToken, string? RefreshToken, string? AppToken, DateTime? AccessExpiresAt);
public sealed record DecryptedTokenDto(string Value, string TokenType, DateTime? ExpiresAt, bool IsExpired);
public sealed record IntegrationConnectionDto(Guid Id, Guid? BroadcasterId, string Provider, string? ProviderAccountId, string? ProviderAccountName, string Status, IReadOnlyList<string> Scopes, bool IsByok, DateTime? ConnectedAt, DateTime? LastRefreshedAt, int ConsecutiveFailureCount);
```

`ITwitchAuthService` (`Application/Abstractions/Auth/ITwitchAuthService.cs`) — keep as the low-level Twitch HTTP exchange; widen
`broadcasterId` to `Guid?` (null = the platform/shared-bot row) and route token storage through `IIntegrationTokenVault` instead of
`Service.AccessToken`:

```csharp
public interface ITwitchAuthService
{
    Task<TokenResult?> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct = default);
    Task<TokenResult?> RefreshTokenAsync(Guid? broadcasterId, string serviceName, CancellationToken ct = default);
    Task RefreshExpiringTokensAsync(CancellationToken ct = default);
    Task RevokeTokenAsync(Guid? broadcasterId, string serviceName, CancellationToken ct = default);
}
public record TokenResult(string AccessToken, string RefreshToken, DateTime ExpiresAt, string[] Scopes); // existing
```

---

## 5. Controller endpoints

`AuthController` (`api/v1/auth`, `[ApiVersion("1.0")]`, `: BaseController`) — extends the existing
controller. Auth plane = **platform JWT**; the per-action floor is in the gate column.

**Role gate.** Two distinct authorization planes; a row uses exactly one.

- **Management plane (Gate-2 — `ActionDefinitions`).** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 = `IActionAuthorizationService.AuthorizeActionAsync(userId,
  broadcasterId, actionKey)` enforces the per-route floor named in the gate column before the service call
  (403 FORBIDDEN when below). The `actionKey`s are seeded global **`ActionDefinition`s** (schema B.3); a
  broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`.
- **Platform plane (Plane-C — `IamPermissions`).** Plane-C rows gate on
  `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, …)`, where `permissionKey` is a
  seeded global **`IamPermission`** (schema C.1) — a different table and key namespace from `ActionDefinitions`.
  The ASP.NET `[Authorize(Policy="<key>")]` policy-name IS that `IamPermission.Key` verbatim. No
  `ChannelActionOverride`/`FloorLevel` applies (platform scope, not tenant).

`[AllowAnonymous]` rows are the OAuth handshake (neither gate). Rate limits: `auth` on every start/exchange/refresh/self-scoped route, `device-poll` on every device poll.

| Route | Verb | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `auth/me` | GET | — | `StatusResponseDto<CurrentUserDto>` | — (any authenticated user, own session) |
| `auth/identities` | GET | — | `StatusResponseDto<IReadOnlyList<UserIdentityDto>>` | — (self-scoped: JWT `sub`, primary first; §3.7) |
| `auth/identities/{provider}/link` | POST | — | `StatusResponseDto<…>` (authorize URL for kick/twitter, device start for youtube) | — (self-scoped; Twitch not linkable here) |
| `auth/identities/{provider}/link/poll` | POST | `DevicePollRequest` | `StatusResponseDto<…>` (loop status / linked identity) | — (self-scoped, authenticated, never mints a session; `device-poll`) |
| `auth/identities/{identityId:guid}` | DELETE | — | `StatusResponseDto<object>` | — (self-scoped unlink; 404 `IDENTITY_NOT_FOUND`, 409 `PRIMARY_IDENTITY`/`LAST_IDENTITY`) |
| `auth/identities/{identityId:guid}/primary` | POST | — | `StatusResponseDto<UserIdentityDto>` | — (self-scoped set-primary) |
| `auth/providers` | GET | — | `StatusResponseDto<IReadOnlyList<LoginProviderDto>>` | `[AllowAnonymous]` (login screen; `platform-identity.md` §5) |
| `auth/twitch` | GET | `?redirect_uri&client&return_to&return_route` | 302 → Twitch | — (OAuth handshake; `client=web` returns tokens in the URL fragment + HttpOnly cookie; a live web session widens the scope set) |
| `auth/twitch/callback` | GET | `?code&state` | 302 (served-web) / JSON tokens+user | — (OAuth handshake; single-use state nonce) |
| `auth/twitch/callback` | POST | `OAuthCallbackDto` | `StatusResponseDto<object>` (tokens+user) | — (OAuth handshake, SPA/mobile code exchange) |
| `auth/twitch/device` | POST | — | `StatusResponseDto<DeviceCodeStartDto>` | — (OAuth handshake; the `provider=twitch` case of the generic route, same handler) |
| `auth/twitch/device/poll` | POST | `DevicePollRequest`, `?client` | `StatusResponseDto<DeviceLoginPollDto>` | — (OAuth handshake; `client=web` sets the refresh cookie and blanks the body token) |
| `auth/{provider}/device` | POST | — | `StatusResponseDto<DeviceCodeStartDto>` | — (OAuth handshake; `provider` ∈ `ILoginProviderRegistry.EnabledAsync`, else 404 `UNKNOWN_PROVIDER` / 403 `PROVIDER_DISABLED`; no impl yet → 501) |
| `auth/{provider}/device/poll` | POST | `DevicePollRequest`, `?client` | `StatusResponseDto<DeviceLoginPollDto>` | — (OAuth handshake; non-Twitch → `ILoginIdentityProvider.PollDeviceAsync` → `IExternalLoginService.LoginAsync`, tenant-less session) |
| `auth/{provider}/authorize` | GET | `?redirect_uri&client&return_to` | 302 → provider | — (auth-code + PKCE providers kick/twitter; verifier + provider stashed server-side under a single-use state) |
| `auth/{provider}/callback` | GET | `?code&state` | 302 / JSON tokens+user | — (finishes an auth-code login, or a link when the state carries the caller's id) |
| `auth/refresh` | POST | `RefreshTokenRequest?` | `StatusResponseDto<object>` (rotated tokens+user; act-as → `impersonation`, no refresh token) | — (OAuth handshake). **Web reads the HttpOnly `nnz_refresh_token` cookie** (and `nnz_act_as` while acting), requires an allowed `Origin`, and blanks the body token; native sends `RefreshToken` / `ActAsToken` in the body (§3.7) |
| `auth/impersonation/exit` | POST | `RefreshTokenRequest?` | `StatusResponseDto<object>` (operator's own session) | — (any authenticated caller holding an act-as token; else `INVALID_STATE`) |
| `auth/logout` | POST | — (session from JWT) | `StatusResponseDto<object>` | — (any authenticated user, own session; revokes the `sid`, clears cookies) |
| `auth/logout/all` | POST | — | `StatusResponseDto<object>` | — (any authenticated user, revokes all own sessions) |
| `auth/twitch/bot` | GET | `?redirect_uri` | `StatusResponseDto<OAuthStartDto>` (authorize URL + state) | platform · `iam:manage` (platform-shared bot, `BroadcasterId=null`) |
| `auth/twitch/bot/status` | GET | — | `StatusResponseDto<BotStatusDto>` | platform · `iam:manage` (platform-shared bot) |
| `auth/twitch/bot` | DELETE | — | `StatusResponseDto<object>` | platform · `iam:manage` (platform-shared bot) |
| `auth/twitch/bot/device` | POST | — | `StatusResponseDto<DeviceCodeStartDto>` | `[AllowAnonymous]` only during the first-run setup window; admin (`403`) once setup is complete |
| `auth/twitch/bot/device/poll` | POST | `DevicePollRequest` | `StatusResponseDto<DeviceBotPollDto>` | same setup-window gate as the start route |
| `auth/twitch/channels/{channelId:guid}/bot/device` | POST | — | `StatusResponseDto<DeviceCodeStartDto>` | management · `integration:write` on the channel; `403 NOT_ENTITLED` when the plan lacks `AllowsCustomBotName` |
| `auth/twitch/channels/{channelId:guid}/bot/device/poll` | POST | `DevicePollRequest` | `StatusResponseDto<DeviceBotPollDto>` | management · `integration:write`; a non-entitled channel gets a terminal `error` status (HTTP 200), never a token |

The platform-bot and channel-bot **redirect** callbacks have no route of their own: they finish through the unified, nonce-validated `auth/twitch/callback`, whose state records the flow (`bot` / `channel_bot`).

`ChannelBotController` (`api/v1/channels`) — custom (white-label) bot, **tenant
plane** (Plane B management ladder). A custom per-channel bot identity is gated on the
**`IBillingTierService.AllowsCustomBotName`** entitlement (tier N.1; cross-reference `monetization.md`) — the
resolved tier flag, never a tier-key string compare. The shared platform bot is the **Base default** every
channel gets. The connect route therefore fails **`403 NOT_ENTITLED`** when
`AllowsCustomBotName` is false for the channel's resolved tier (self-host always allows it). Same Gate-1/Gate-2 mechanism as above; `{channelId}` is a route string parsed to `Guid` (`400` when malformed):

| Route | Verb | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `{channelId}/scopes` | GET | — | `StatusResponseDto<ScopesResponseDto>` (granted vs required bot chat scopes; falls back to the streamer's own `twitch` connection on self-host) | management / Broadcaster · `channelbot:read` |
| `{channelId}/bot/connect` | GET | — | `StatusResponseDto<OAuthStartDto>` (Twitch authorize URL, `force_verify`, + single-use state nonce `channel_bot`) | management / Broadcaster · `channelbot:connect`; `403 NOT_ENTITLED` |
| `{channelId}/bot/status` | GET | — | `StatusResponseDto<BotStatusDto>` | management / Broadcaster · `channelbot:read` |
| `{channelId}/bot` | DELETE | — | `StatusResponseDto<object>` | management / Broadcaster · `channelbot:disconnect` |

The OAuth callback completes through `auth/twitch/callback` (no `.../bot/callback` route); the device-code alternative is `auth/twitch/channels/{channelId:guid}/bot/device[/poll]` above.

> All ids in routes/bodies are now `Guid` (`{channelId:guid}` on `AuthController`; `{channelId}` string parsed to `Guid` on `ChannelBotController`). Tenant is resolved from the
> JWT `tenant` claim by `TenantResolutionMiddleware`, never from request input (closes the live cross-tenant
> IDOR — stack doc §Sandbox blocker). The route `broadcasterId` MUST equal the resolved tenant or 403.

---

## 6. Pipeline actions

**None.** Identity-auth owns no pipeline actions, conditions, or template variables.

---

## 7. DI registration

Registered in `DependencyInjection.cs` (Infrastructure); single-implementation `I<X>Service` types are picked up by the convention scan as Scoped.
Lifetimes match the existing convention (request-scoped services, singleton crypto primitive).

| Interface | Implementation | Lifetime | Profile adapter |
|---|---|---|---|
| `IAuthService` | `AuthService` | Scoped | — |
| `ISessionService` | `SessionService` | Scoped | — |
| `ISessionRevocationService` | `SessionRevocationService` | Singleton | durable side = `ICacheService` (Redis / in-process memory) |
| `IImpersonationSessionService` | `ImpersonationSessionService` | Scoped | — |
| `IJwtTokenService` | `JwtTokenService` | Singleton | **profile:** signing key HS256 (single-user self-host) / RS256/ES256 (`Jwt:Algorithm`; JWKS on the federation/SSO path, decisions #4) — selected by config behind the unchanged interface |
| `ICurrentUserService` | `CurrentUserService` (HttpContext) | Scoped | — |
| `ICurrentTenantService` | `CurrentTenantService` | Scoped | — |
| `IIntegrationTokenVault` | `IntegrationTokenVault` | Scoped | consumes `ISubjectKeyService` + `IFieldCipher` (below) |
| `ISubjectKeyService` / `ITokenProtector` / `ISubjectKeyStore` / `IFieldCipher` / `IKeyVault` | **registered by `gdpr-crypto.md` §7** | Scoped (DEK service, token protector, DEK store) / Singleton (`IFieldCipher`, `IKeyVault`) | **Not registered here.** DEK lifecycle + AEAD + KEK custody (`local_aes` / `kms_envelope`, profile-selected) are owned by `gdpr-crypto.md`; this subsystem only consumes them. |
| `ITwitchAuthService` | `TwitchAuthService` | Scoped | — |
| `IUnitOfWork` | `UnitOfWork` (over `ApplicationDbContext`) | Scoped | **profile:** DB provider Npgsql (Postgres/SaaS) / Sqlite (lite) selected in the DbContext registration |
| `IEventBus` | `EventBus` **or** `RedisEventBus` | Singleton | **profile:** in-memory (lite) / Redis (SaaS) |

EF: each owned entity gets an `IEntityTypeConfiguration<T>` (keys, indexes, uniques, `[VC:JSON]`/`[VC:enum]`
converters, soft-delete + tenant named query filters). `User`, `Channel`, `IntegrationConnection`,
`BotAccount`, `ChannelBotAuthorization`, `IntegrationToken`, `IpcDevModeKey`, `CryptoKey` get
`UsernameNormalized`/`NameNormalized`/`*Hash` unique indexes per schema. Tenant-scoped entities implement
`ITenantScoped` (`AuthSession`, `IntegrationConnection`, `IntegrationToken`, `ChannelBotAuthorization`,
tenant-scope `CryptoKey`); `IpcDevModeKey`, `BotAccount`, platform `IntegrationConnection`, platform
`CryptoKey` are GLOBAL (no filter).

---

## 8. Dependencies (from the stack doc)

Versions are **not** stated here — `server/Directory.Packages.props` is the single source of truth (central package management).

- **`Microsoft.AspNetCore.Authentication.JwtBearer`** — inbound JWT resource-server validation (`OnTokenValidated` runs the `sid` and act-as checks, §3.7).
- **`System.IdentityModel.Tokens.Jwt`** + **`Microsoft.IdentityModel.Tokens`** — JWT create/validate via `JwtSecurityTokenHandler`. The handler stays until **S-JWT-HANDLER** moves it to `JsonWebTokenHandler`.
- **`System.Security.Cryptography`**, **`System.Security.Cryptography.ProtectedData`** (DPAPI KEK-at-rest, Windows) — the AEAD/DEK/KEK primitives are owned and
  registered by `gdpr-crypto.md` (`IFieldCipher`/`IKeyVault`/`ISubjectKeyService`/`ITokenProtector`); this subsystem
  consumes them and does not pull these packages itself. (No Azure Key Vault package is referenced today; the `kms_envelope` KEK adapter is the SaaS profile variant.)
- **`Microsoft.AspNetCore.DataProtection`** — cookie/token protection (DB-backed key ring, rotate on deploy for Linux/SaaS — decisions #9).
- **EF Core 10** (`Microsoft.EntityFrameworkCore`) + **`Npgsql.EntityFrameworkCore.PostgreSQL`**
  (SaaS) / **`Microsoft.EntityFrameworkCore.Sqlite`** (lite) — named query filters for soft-delete +
  tenant; hand-rolled `ValueConverter`+`ValueComparer` for `[VC:JSON]`/`[VC:enum]`.
- **Newtonsoft.Json** — app JSON serialization of `[VC:JSON]` columns and DTO payloads (per task convention).
- **`Microsoft.Extensions.Http.Resilience`** — retry/breaker on the Twitch token-exchange `HttpClient`
  (via `ITwitchAuthService`).
- **OpenIddict** (OIDC issuer) and **`Microsoft.AspNetCore.Authentication.OpenIdConnect`** (OIDC client) belong to the federation/multi-user-SSO path (decisions #3) and are **not referenced in `Directory.Packages.props` today**; they are absent from the basic single-user self-host path, which runs JWT resource-server validation with no issuer.

---

## 9. Decisions (resolved)

- **JWT signing algorithm.** This subsystem ships HS256 signing on the basic single-user self-host path and
  uses RS256/ES256 on the federation/SSO path (decisions #4). The `IJwtTokenService` signature is
  signing-algorithm-agnostic, so the asymmetric path is selected by impl/config behind the same interface —
  no signature change. Asymmetric signing (RS256/ES256 + published JWKS) is a build dependency of the
  federation/SSO subsystem (`federation-oidc.md`) and is in place before federation runs; that ordering is a
  dependency, owned by the task board, not a property of this surface.
- **Crypto-shred scope.** This subsystem's vault uses O(1) DEK-destroy crypto-shred for `[PII-shred]`
  ciphertext, which fully covers its surface (the OAuth token vault — §3.4). Row-level scrub of `[PII-scrub]`
  snapshots and multi-subject-event keying are owned by the GDPR subsystem (`gdpr-crypto.md` §3.5/§3.7), not
  this one (decisions #10); this subsystem depends on that subsystem's `ISubjectKeyService.DestroyKeyAsync`
  for the shred call.
- **Custom bot identity is an entitlement, gated by `AllowsCustomBotName` (binding).** Every channel runs on
  the **shared platform `BotAccount`** (`IdentityType=shared`) by default (the Base tier identity). A **custom
  per-channel (white-label) bot** is gated on **`IBillingTierService.AllowsCustomBotName`** (the resolved tier
  flag, `BillingTier` N.1; cross-referenced to `monetization.md` for the tier matrix) — **not** a hard-coded
  "Pro+" tier-key string comparison. `ChannelBotController` connect (§5) is the gated surface; when
  `AllowsCustomBotName` is false it returns `403 FORBIDDEN`.

---

<!-- merged-from: design/spec/platform-identity.md | last change 2026-10-16 -->

# Platform Identity — Interface Specification

**Status:** Implementable. Code from this directly.
**Sources (authoritative):** `identity-auth.md` (auth surface this extends), `2026-06-16-database-schema.md` (Domain A), the multi-platform readiness audit (2026-07-04), `roles-permissions.md` (planes/gates), `federation-oidc.md` (SSO — a *different* concern: operator/enterprise SSO into the platform, not streamer platform identity).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]`; surrogate PK `guid` via `Guid.CreateVersion7()`; soft-delete global filter; Newtonsoft.Json.

**Goal.** Login and account identity are **platform-agnostic**: a provider is a registered descriptor, and any platform can be the first login (`PRODUCT-ALIGNMENT.md` D2). The identity table (`UserIdentity`) and the generic seams (`IUserIdentityService`, `ILoginProviderRegistry`, and the two provider seams `ILoginIdentityProvider` for device flow and `IAuthCodeLoginProvider` for auth-code + PKCE) exist; Twitch, Kick, YouTube and X are all shipped login providers (§3.2). `User.TwitchUserId` / `Channel.TwitchChannelId` remain maintained projections for the Helix hot paths.

---

## 0. Model

- A **User** is the internal person (UUIDv7 `Id`, the only FK target). A user has **1..n linked external identities**, at most one per provider.
- A **UserIdentity** is one proven external account (`(Provider, ProviderUserId)` unique across the system). Any linked identity can log the user in. Exactly one identity is **primary** (display/default; seeds `User.Username`/avatar refresh).
- A **Channel** is the streamer's ONE channel = the tenant (`BroadcasterId`), spanning platforms. Each platform presence is a **`PlatformConnection`** row under it (`ChannelId`, `Provider`, `ExternalChannelId`, …). A streamer live on Twitch **and** YouTube has one Channel and two PlatformConnections — one set of commands/timers/settings/economy fanning out to every connected platform (decided §9.4, `PRODUCT-ALIGNMENT.md` D1). Vocabulary: **channel** = the tenant; **platform connection** = one platform's presence under it.
- **Tokens never live on the identity.** The vault (`IntegrationConnection` + `IntegrationToken`, identity-auth §3.4) stays the single token store; `UserIdentity.ConnectionId` points at the login connection (`BroadcasterId = null` = user-level, the existing global shape).
- **Denormalized projections stay.** `User.TwitchUserId` and `Channel.TwitchChannelId` are hot-path projections of the Twitch identity/channel rows — maintained by this subsystem, **nullable** once the identity table lands (a YouTube-only user has none). `User.Platform` = the primary identity's provider.

## 1. Entities

| Entity | Schema | Base | Key fields (type) | Notes |
|---|---|---|---|---|
| `UserIdentity` | A.6 (new) | `SoftDeletableEntity` | `Id Guid` PK; `UserId Guid` FK→User; `Provider string(20)` [VC:enum `Platform` = `twitch\|kick\|youtube\|twitter`]; `ProviderUserId string(100)`; `ProviderUsername string(255)`; `ProviderDisplayName string(255)?`; `ProviderAvatarUrl string(2048)?`; `IsPrimary bool`; `ConnectionId Guid?` FK→IntegrationConnection; `LinkedAt DateTime`; `LastLoginAt DateTime?` | **Unique** `(Provider, ProviderUserId)`; **unique** `(UserId, Provider)` (one identity per provider per user; a second account of the same provider is refused, §3.1). GLOBAL (not tenant-scoped). |
| `User` (extend) | A.1 | — | `TwitchUserId` → **nullable**; `Platform` = primary identity's provider (projection) | Backfill migration §8. No other column changes. |
| `Channel` (extend) | A.2 | — | `TwitchChannelId` → **nullable** projection (filled iff a `twitch` PlatformConnection exists); `OwnerUserId` stays **unique** (one Channel per owner) | The tenant. Platforms attach as `PlatformConnection` rows. **As built** the entity still carries `Provider` and `ExternalChannelId` (backfilled `twitch`); removing them is the target (S019-remaining). **Open owner question:** does `Channel.Provider` stay as a projection of the primary connection, or is it removed? Invariant (TARGET, not enforced yet): `OwnerUserId` holds a `UserIdentity` for every `PlatformConnection.Provider` (enforced at connect and at unlink §3.1). |
| `PlatformConnection` | A.7 (new) | `SoftDeletableEntity` | `Id Guid` PK; `ChannelId Guid` FK→Channel (= `BroadcasterId`, Index); `Provider string(20)` [VC:enum `Platform` = `twitch\|kick\|youtube\|twitter`]; `ExternalChannelId string(100)`; `DisplayName string(255)` (the platform-side channel name); `IsPrimary bool` (display/default target); `IsLive bool`. **TARGET, not built:** `ConnectionId Guid?` FK→IntegrationConnection (the platform's streamer token) and `ConnectedAt DateTime`. | **Unique** `(Provider, ExternalChannelId)` (built); **unique** `(ChannelId, Provider)` (one presence per platform per channel) is TARGET — as built `ChannelId` carries a plain index. Tenant-scoped (`BroadcasterId = ChannelId`). As built the Twitch login provisioner stamps one primary row for a brand-new channel (S019b); attaching a second platform to an existing channel is S019-remaining. The target: every per-platform subsystem (chat ingest, EventSub/webhooks, API actor, moderation fan-out, SR item `Provider`) keys its platform leg on this row; all tenant scoping stays on the one Channel. |
| `EventJournal` (extend) | O.x | — | `ActorTwitchUserId` → **`ActorExternalUserId string(100)?`** + new `ActorProvider string(20)?` | Same migration; writers also resolve and store internal `ActorUserId` where they already do — raw external id+provider are kept for audit fidelity. |

## 2. Domain events

Sealed records on `DomainEventBase` (platform-conventions §2.0); user-level events carry `BroadcasterId = Guid.Empty` (platform sentinel).

```csharp
public sealed record UserIdentityLinkedEvent(Guid UserId, string Provider, string ProviderUserId, string ProviderUsername) : DomainEventBase;
public sealed record UserIdentityUnlinkedEvent(Guid UserId, string Provider, string ProviderUserId, string Reason) : DomainEventBase;
public sealed record PrimaryIdentityChangedEvent(Guid UserId, string Provider) : DomainEventBase;
public sealed record ViewerRowAbsorbedEvent(Guid AbsorbedUserId, Guid IntoUserId, string Provider, string ProviderUserId) : DomainEventBase;
```

## 3. Service interfaces

### 3.1 `IUserIdentityService` — new, Application `Abstractions/Identity/`

```csharp
public interface IUserIdentityService
{
    // All identities of a user, primary first.
    Task<Result<IReadOnlyList<UserIdentityDto>>> ListAsync(Guid userId, CancellationToken ct = default);

    // Resolve an external (provider, providerUserId) to the internal user — the ONE lookup every
    // ingest path (chat, EventSub, roster/standing sync, journal attribution) routes through.
    // getOrCreate=true applies the viewer-identity rule (a chatter IS a User row): creates the
    // User + UserIdentity pair when unseen; false + unseen => IDENTITY_NOT_FOUND.
    Task<Result<Guid>> ResolveUserAsync(string provider, string providerUserId, bool getOrCreate, CancellationToken ct = default);

    // AS BUILT: attach a proven external identity to the CALLER's account as a NON-primary identity (called by the
    // link flow AFTER the OAuth proof; the provider comes from proof.Provider). Idempotent when the identity is
    // already this user's. Identity bound to a DIFFERENT user -> IDENTITY_ALREADY_LINKED; this user already holds
    // an identity for that provider -> PROVIDER_ALREADY_LINKED (both 409). Publishes UserIdentityLinkedEvent.
    // TARGET (S024): an identity bound to a BARE VIEWER row is absorbed (§3.1a) instead of refused; a real
    // account keeps returning a conflict (IDENTITY_IN_USE, §9.2).
    Task<Result<UserIdentityDto>> LinkAsync(Guid userId, ExternalIdentityProof proof, CancellationToken ct = default);

    // AS BUILT: unlinks by identity id (not provider key). Refuses the primary identity (PRIMARY_IDENTITY — set
    // another primary first), the user's last identity (LAST_IDENTITY) and an id that is not the caller's
    // (IDENTITY_NOT_FOUND). Soft-deletes the row, frees both unique slots, publishes UserIdentityUnlinkedEvent.
    // TARGET, not built: refuse the provider of a non-suspended owned channel (CHANNEL_DEPENDS_ON_IDENTITY — the
    // channel's API actor would vanish); revoke the login connection's tokens via the vault; audit-log.
    Task<Result> UnlinkAsync(Guid userId, Guid identityId, CancellationToken ct = default);

    // AS BUILT: moves the single IsPrimary marker to identityId and points User.Platform at its provider;
    // returns the new primary. Publishes PrimaryIdentityChangedEvent. TARGET: also refresh User.Username/
    // DisplayName/avatar from the new primary.
    Task<Result<UserIdentityDto>> SetPrimaryAsync(Guid userId, Guid identityId, CancellationToken ct = default);

    // AS BUILT (identity-table half of absorption, §3.1a): re-parents the absorbed user's identities onto the
    // survivor as non-primary, drops any whose provider the survivor already holds, guarantees exactly one primary.
    Task<Result> MergeIdentitiesAsync(Guid survivingUserId, Guid absorbedUserId, CancellationToken ct = default);
}
```

`ExternalIdentityProof` = `sealed record (string Provider, string ProviderUserId, string Username, string? DisplayName, string? AvatarUrl, Guid? ConnectionId)` — produced only by the OAuth handlers (device poll / code callback), never from client input.

### 3.1a Viewer-row absorption (the only merge that exists) — TARGET, not built (S024)

**As built:** `LinkAsync` never absorbs — an identity bound to any other user returns `IDENTITY_ALREADY_LINKED`. `MergeIdentitiesAsync` (§3.1) moves the identity rows only. The `ViewerRowAbsorbedEvent` type is defined but nothing publishes it, and `IViewerMergeParticipant` does not exist yet.

**Target:** when `LinkAsync` finds the identity bound to another `User` that is a **bare viewer row** — owns no `Channel`, has no `ChannelMembership`, `IsPlatformPrincipal == false`, `IsBot == false` — the row is **absorbed** in one `IUnitOfWork` transaction: every domain that stores per-viewer state re-keys `AbsorbedUserId → IntoUserId`, the husk row is soft-deleted (`IsAnonymized` untouched), `ViewerRowAbsorbedEvent` is published, and the identity moves. Re-keying is decentralized: each owning domain registers an

```csharp
public interface IViewerMergeParticipant   // auto-discovered like SeedOnOnboarding handlers
{
    // Re-key all rows owned by this domain from absorbed -> into. Idempotent; unique-collision
    // rule: when `into` already has a row for the same (BroadcasterId, ...) key, KEEP `into`'s row
    // and fold counters/balances additively where the domain defines addition (currency balances,
    // watch minutes); otherwise drop the absorbed duplicate.
    Task MergeAsync(Guid absorbedUserId, Guid intoUserId, CancellationToken ct);
}
```

Required participant set (each in its owning module; the build is S024): community standings, viewer restrictions (`ChannelViewerRestriction`, moderation.md J.12), currency accounts + ledger, per-viewer data store, quotes authorship, analytics viewer aggregates, TTS voice prefs, pronoun choice, permit grants, song-request history/trust, giveaway entries. A **real** account (owns a channel / has memberships / principal / bot) is **never** merged — `IDENTITY_IN_USE`; the user must unlink from that account first (§9.2).

### 3.2 `ILoginProviderRegistry` + descriptors — new

Same descriptor pattern as integration OAuth (a provider is data, not a fork):

```csharp
public sealed record LoginProviderDescriptor(
    string Key,                       // "twitch" | "youtube" | "kick" | "twitter"
    string DisplayName,               // "Twitch" | "YouTube" | "Kick" | "X"
    LoginFlows SupportedFlows,        // [Flags] DeviceCode | AuthCodePkce | AuthCode
    string FeatureFlagKey,            // operator kill-switch per deployment ("" = always on; EVERY shipped provider ships "", PRODUCT-ALIGNMENT D2)
    IReadOnlyList<string> LoginScopes // minimal identify scopes for a LOGIN (not streamer scopes)
);

public interface ILoginProviderRegistry
{
    IReadOnlyList<LoginProviderDescriptor> All { get; }
    // Enabled = descriptor registered AND (FeatureFlagKey == "" OR that flag resolves true) AND the provider's OAuth
    // client id is configured. The client-id check is a SEPARATE hide rule, not a shipping flag: a provider with no
    // client id would answer 503 on its authorize/device call, so it is reported enabled=false and the login screen
    // shows no dead button. Twitch's client id is a required boot credential, so it is never hidden.
    Task<IReadOnlyList<LoginProviderDescriptor>> EnabledAsync(CancellationToken ct = default);
    Result<LoginProviderDescriptor> Get(string key);
}

public interface ILoginIdentityProvider    // device-flow providers, one per descriptor, keyed by Key
{
    string Key { get; }
    // Device-code pair (twitch via the established AuthService flow; youtube via the Google device flow).
    Task<Result<DeviceCodeStartDto>> StartDeviceAsync(CancellationToken ct = default);
    Task<Result<ExternalIdentityProof>> PollDeviceAsync(string deviceCode, CancellationToken ct = default);
}

public interface IAuthCodeLoginProvider    // auth-code + PKCE providers (kick, twitter), one per descriptor
{
    string Key { get; }
    Task<Result<Uri>> BuildAuthorizeUrlAsync(string state, string redirectUri, string codeChallenge, CancellationToken ct = default);
    Task<Result<ExternalIdentityProof>> ExchangeCodeAsync(string code, string redirectUri, string codeVerifier, CancellationToken ct = default);
}
```

Shipped registrations (all always on, flag `""` — `PRODUCT-ALIGNMENT.md` D2): **twitch** (`DeviceCode | AuthCode`), **youtube** (`DeviceCode | AuthCode`), **kick** (`AuthCodePkce`), **twitter** (`AuthCodePkce`, display "X"). As built the implementations are `GoogleYouTubeLoginProvider` (`ILoginIdentityProvider`), `KickLoginProvider` and `TwitterLoginProvider` (`IAuthCodeLoginProvider`); Twitch device login runs through `IAuthService.StartTwitchDeviceLoginAsync`, not a provider class. The login screen renders the providers `GET auth/providers` reports with `enabled = true`. `FeatureFlagKey` remains on the descriptor as an operator kill-switch per deployment, never a shipping gate. **Delta to close:** `LoginProviderRegistry` still registers youtube, kick and twitter with `use_youtube_login` / `use_kick_login` / `use_twitter_login`; D2 says they ship `""`, and the client-id presence check alone decides whether their button shows. **Adding a login provider = implement `ILoginIdentityProvider` (device) or `IAuthCodeLoginProvider` (auth-code + PKCE), register it and its descriptor in DI.**

### 3.3 `IAuthService` (extend — do not fork)

`AuthenticateWithDeviceAsync`/`callback` internals stop hard-coding Twitch: the OAuth proof resolves through `IUserIdentityService.ResolveUserAsync(provider, providerUserId, getOrCreate: true)` and then the existing session/JWT issuance runs unchanged. JWT gains an `idp` claim (login provider key). Everything else in `identity-auth.md` §3 stands.

## 4. DTOs

`UserIdentityDto` (`provider`, `providerUserId`, `providerUsername`, `providerDisplayName?`, `providerAvatarUrl?`, `isPrimary`, `linkedAt`, `lastLoginAt?`), `LoginProviderDto` (`key`, `displayName`, `flows`, `enabled`), `DeviceCodeStartDto` (existing twitch shape, reused verbatim). Register all in `ApiContractTest`; refresh `server/openapi/v1.json`.

## 5. Controller endpoints

`AuthController` extends in place. **Route generalization:** `auth/{provider}/device` + `auth/{provider}/device/poll` with `provider` validated against `ILoginProviderRegistry.EnabledAsync` (404 `UNKNOWN_PROVIDER` / 403 `PROVIDER_DISABLED`). The existing literal `auth/twitch/device[/poll]` routes ARE the `provider=twitch` case of the pattern — same handlers, zero client break. Identity routes are **platform-JWT self-scoped** (own account; no tenant, no Gate-2 key — same plane as `auth/me`), rate-limited `auth`.

| Route | Verb | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `auth/providers` | GET | — | `StatusResponseDto<IReadOnlyList<LoginProviderDto>>` (every registered descriptor, each with its `enabled` flag) | `[AllowAnonymous]` (login screen needs it pre-auth) |
| `auth/{provider}/device` | POST | — | `StatusResponseDto<DeviceCodeStartDto>` | — (OAuth handshake; enabled providers only) |
| `auth/{provider}/device/poll` | POST | `DevicePollRequest` | `StatusResponseDto<object>` (tokens+user) | — (OAuth handshake) |
| `auth/identities` | GET | — | `StatusResponseDto<IReadOnlyList<UserIdentityDto>>` | — (any authenticated user, own identities) |
| `auth/identities/{provider}/link` | POST | — | `StatusResponseDto<OAuthStartDto>` (kick / twitter: authorize URL + state) or `StatusResponseDto<DeviceCodeStartDto>` (youtube) | — (own account; starts the provider's link flow; `twitch` is refused — it is the primary sign-in) |
| `auth/identities/{provider}/link/poll` | POST | `DevicePollRequest` | `StatusResponseDto<object>` (`{ status, identity? }`; `identity` is the `UserIdentityDto` once authorized) | — (own account; device providers only; completes link, §3.1 conflict rules) |
| `auth/identities/{identityId:guid}/primary` | POST | — | `StatusResponseDto<UserIdentityDto>` | — (own account; keyed by identity id) |
| `auth/identities/{identityId:guid}` | DELETE | — | `StatusResponseDto<object>` | — (own account; §3.1 refusal rules; keyed by identity id) |
| `auth/{provider}/authorize` | GET | — | redirect to the provider | `[AllowAnonymous]` (auth-code + PKCE login start: kick, twitter) |
| `auth/{provider}/callback` | GET | — | redirect back to the client | `[AllowAnonymous]` (auth-code + PKCE callback; login, or link when the state carries a link user) |

Auth-code-flow providers (kick, twitter) finish a link on the shared `auth/{provider}/callback`: the server-side OAuth state is issued with kind `link` and the caller's `LinkUserId`, routed by the state registry (same mechanism as the existing `user`/`bot`/`channel_bot` state routing). Identity-write failures map to HTTP: `IDENTITY_NOT_FOUND` 404; `PRIMARY_IDENTITY`, `LAST_IDENTITY`, `IDENTITY_ALREADY_LINKED`, `PROVIDER_ALREADY_LINKED` 409.

## 6. Pipeline actions

**None.**

## 7. DI registration

```csharp
services.AddScoped<IUserIdentityService, UserIdentityService>();          // Infrastructure/Identity
services.AddSingleton<ILoginProviderRegistry, LoginProviderRegistry>();   // descriptors are data
services.AddScoped<ILoginIdentityProvider, GoogleYouTubeLoginProvider>(); // device flow; Twitch device login stays in IAuthService
services.AddScoped<IAuthCodeLoginProvider, KickLoginProvider>();           // auth-code + PKCE
services.AddScoped<IAuthCodeLoginProvider, TwitterLoginProvider>();        // auth-code + PKCE
// IViewerMergeParticipant implementations (TARGET, S024): auto-discovered by assembly scan (SeedOnOnboarding pattern).
```

## 8. Migration (additive, in-place — never regenerate Initial, never force logout)

One migration pair (SQLite + Postgres; new `DbSet`s break the `IApplicationDbContext` test fakes — update them in the same slice):
1. Create `UserIdentities`; backfill one `twitch` row per existing `User` from (`TwitchUserId`, `Username`, `DisplayName`, `ProfileImageUrl`) with `IsPrimary = true`.
2. `Users.TwitchUserId` → nullable (values kept; projection semantics from now on).
3. Create `PlatformConnections`; backfill one `twitch` row per existing `Channel` (`ExternalChannelId = TwitchChannelId`, `ExternalChannelName = Name`, `IsPrimary = true`, `ConnectionId` = the channel's streamer `IntegrationConnection`); `Channels.TwitchChannelId` → nullable projection; unique `(Provider, ExternalChannelId)` + `(ChannelId, Provider)`.
4. `EventJournal.ActorTwitchUserId` → rename `ActorExternalUserId` + add `ActorProvider` (backfill `'twitch'` where the old column was non-null).

As built, `PlatformConnections` carries only the unique `(Provider, ExternalChannelId)`, uses `DisplayName` for the channel name, and has no `ConnectionId` or `ConnectedAt` column (§1).

Sessions, JWTs, and refresh tokens are untouched — nobody is logged out.

## 9. Decisions (resolved)

1. **Identity table over widening `User`.** `(Provider, ProviderUserId)` unique rows; `User.TwitchUserId`/`Channel.TwitchChannelId` remain as maintained nullable projections for the Twitch-hot paths — no big-bang rewrite of Helix call sites.
2. **No full account merge.** Linking an identity owned by a *real* account (owns a channel / memberships / principal / bot) is refused (target code `IDENTITY_IN_USE`; as built every identity owned by another user returns `IDENTITY_ALREADY_LINKED`, because absorption is not built, S024) — re-pointing a tenant owner's FK graph is catastrophic-risk with zero current users to justify it. The supported path: unlink from the other account, then link. The **bare-viewer absorption** (§3.1a, TARGET, S024) covers the actual common case: you chatted somewhere as a viewer, later log in — your standing/currency/history follows you.
3. **One identity per provider per user.** `(UserId, Provider)` is unique: linking the same identity again is idempotent, and linking a different account of a provider the user already holds is refused (`PROVIDER_ALREADY_LINKED`) — unlink first. Users wanting two Twitch accounts have two NomNomzBot accounts — matching how the platforms themselves behave.
4. **One channel, many platforms (`PRODUCT-ALIGNMENT.md` D1).** `Channel` is the streamer's one channel = the tenant (`BroadcasterId`); each platform presence is a `PlatformConnection(ChannelId, Provider, ExternalChannelId, …)` under it. This replaces the earlier "two Channel rows = two tenants" model: there is no ChannelGroup and no sibling Channel rows per platform. All tenant scoping (`ITenantScoped`, RLS, Gate-1, every config domain) is the one Channel; config domains (commands, timers, event responses, settings, moderation, economy, SR, TTS) are managed once and fan out to every connected platform with per-platform targets; chat, mod queues and alerts fan in to the one channel feed. Per-viewer state (standing, balance, restrictions, bans, TTS voice, pronouns) keys on `Users.Id` — one human — with `UserIdentity` linking that human's platform accounts. The first platform connected creates the Channel (D2); further platforms attach as PlatformConnections (onboarding-setup.md §3 "connect additional platforms").
5. **Login providers are shipped descriptors** (twitch, youtube, kick, twitter — all on, `FeatureFlagKey ""`, D2; the key is an operator kill-switch only). A provider whose OAuth client id is not configured is hidden by a separate presence check (§3.2), never by a shipping flag. The login screen reads `GET auth/providers` — no hardcoded buttons.
6. **Tokens stay in the vault.** `UserIdentity` carries no secrets; `ConnectionId` links to the user-level `IntegrationConnection` (`BroadcasterId = null`), which already models per-provider scopes/status/refresh.
7. **Standing/actor attribution goes through `ResolveUserAsync`.** Every ingest path that today does a `TwitchUserId` lookup migrates to the one resolver (get-or-create per the viewer-identity rule); `EventJournal` keeps raw external id + provider for audit fidelity alongside the resolved internal id.
8. **Federation/OIDC is unrelated.** `federation-oidc.md` covers operator/enterprise SSO into the platform plane; this spec covers streamer/viewer platform identities. Neither replaces the other.

---

## 10. Provider OAuth surfaces + X (`twitter`) — platform + login (verified against live docs 2026-07-09)

The login-provider implementations (`ILoginIdentityProvider`, §3.2) plug these verified surfaces into the
registry seam. Endpoints/flows verified against each provider's live docs (verify-current-docs rule).

| Provider | Flow | Authorize / device | Token / poll | Identity (userinfo) | Login scopes |
|---|---|---|---|---|---|
| **twitch** | DeviceCode + AuthCode | `id.twitch.tv/oauth2/device` | `id.twitch.tv/oauth2/token` | Helix `GET /helix/users` | no email scope (see `role-login-scopes.md`) |
| **youtube** (Google) | DeviceCode | `oauth2.googleapis.com/device/code` | `oauth2.googleapis.com/token` (poll; `authorization_pending`/`slow_down`) | `openidconnect.googleapis.com/v1/userinfo` | `openid email profile` |
| **kick** | AuthCode + PKCE (S256) | `id.kick.com/oauth/authorize` | `id.kick.com/oauth/token` | Kick `GET /public/v1/users` (docs.kick.com) | `user:read` |
| **twitter / x** | AuthCode + PKCE (S256) | `twitter.com/i/oauth2/authorize` | `api.x.com/2/oauth2/token` | `api.x.com/2/users/me` | `users.read tweet.read offline.access` |

### Decisions (resolved 2026-07-09)

1. **X is a sibling streaming platform AND a login provider (`PRODUCT-ALIGNMENT.md` D3).** Enum key
   `twitter`, display name "X". X Live + its chat are a `PlatformConnection(Provider=twitter)` like
   Twitch/Kick/YouTube (TARGET, S031 — as built X is login-only and never owns a `Channel`), so one `Platform` key space (`twitch|kick|youtube|twitter`) serves
   `UserIdentity.Provider`, `LoginProviderDescriptor.Key` and `PlatformConnection.Provider` alike; an X
   identity can log in, create the channel as first login (D2), or attach to an existing channel. Posting
   tweets/clips is the **announcement targets** slice (S032): an outbound
   announcement-target capability per platform connection, not part of the login/identity seam.
2. **Google device flow needs a TV/limited-input client type;** the YouTube *login* uses only
   `openid email profile` (the broader `youtube.*` scopes belong to the music/channel integration, not login).
3. **Kick + Twitter are auth-code+PKCE only** (no device grant) — they reuse the existing state-registry
   callback (login / `link:{userId}` state variants), the same mechanism as the Twitch redirect flow.

### The provider seams (§3.2)

`Key`; `ILoginIdentityProvider.StartDeviceAsync`/`PollDeviceAsync` (device providers: twitch, youtube); `IAuthCodeLoginProvider.BuildAuthorizeUrlAsync`/
`ExchangeCodeAsync` (auth-code+PKCE providers: kick, twitter). Each returns an `ExternalIdentityProof`
`(Provider, ProviderUserId, Username, DisplayName?, AvatarUrl?, ConnectionId?)`; the generic login flow then
routes through `IUserIdentityService.ResolveUserAsync(getOrCreate)` → session/JWT. Creating or attaching a
`PlatformConnection` for a non-Twitch platform rides that platform's chat/API seam (`IChatPlatform`/`IPlatformApi`)
— S019-remaining (attach a further platform) and S031 (X Live).

---

<!-- merged-from: design/spec/role-login-scopes.md | last change 2026-10-16 -->

# Role-based login — one sign-in per role, only that role's scopes

Status: **draft, not settled.** Slice S-ROLE-LOGIN-SPEC in `SHORTCOMINGS-EXECUTION-PLAN.md`. No code until Stoney accepts this page.

Owner, verbatim (2026-10-11): "We need a login as user, login as moderator and login as broadcaster for all platforms and require only the permissions needed at login time to execute on behalf of their role within the bot"

## What the code does today (inventory, 2026-10-11)

| Platform | Login flow | Where | Scopes asked | Role choice |
|---|---|---|---|---|
| Twitch | Streamer login, redirect and device code | `Infrastructure/Identity/AuthService.cs:89-97` (`MinimalLoginScopes`) | `user:read:chat`, `user:write:chat`, `user:read:moderated_channels` (no email scope; we never store an email) | No — everyone gets the streamer set |
| Twitch | Re-auth and re-grant | `AuthService.cs:191-209`, `:545-580`; `TwitchDiagnosticsController.cs:106,115` | Minimal set + granted + recorded-missing scopes | No |
| Twitch | Bot account | `AuthService.cs:101-115` | `user:read:chat`, `user:write:chat`, `user:bot`, `chat:read`, `chat:edit`, `user:read:whispers` | n/a (bot) |
| Kick | Login (PKCE) | `Identity/Login/KickLoginProvider.cs:35` | `user:read` | No |
| Kick | Streamer and bot connect | `Integrations/OAuthProviderRegistry.cs:106-142` | `user:read`, `chat:write`, `moderation:ban`, `moderation:chat_message:manage`, `events:subscribe` | No |
| YouTube | Login (Google) | `Identity/Login/GoogleYouTubeLoginProvider.cs:35` | `openid`, `profile` (no email scope) | No |
| YouTube | Connect | `OAuthProviderRegistry.cs:231-236` | `youtube` + `youtube.force-ssl`, or `youtube.readonly` | Capability choice, not a role |
| X | Login (PKCE) | `Identity/Login/TwitterLoginProvider.cs:36` | `users.read`, `tweet.read`, `offline.access` | No |

The app knows only `OAuthFlow { Streamer, Bot }` (`app/.../core/connection/ConnectionProfile.kt:47-59`). There is no role picker.

Moderation already runs on the moderator's own token: the `*AsOperator` calls in `ITwitchModerationApi.cs:39-349` send `moderator_id` = the signed-in user. Today a moderator gets those scopes only later, through the progressive re-grant.

Gaps:
- A viewer who signs in on Twitch grants chat write and the moderated-channels list. That is more than a viewer uses.
- A moderator has to find the re-grant before moderation works.
- Kick, YouTube and X have no role choice at all.

## Proposal, not settled

### The sign-in screen
One screen, three choices, in the order of how many people use them: **Viewer**, **Moderator**, **Broadcaster**. Then the platform buttons (Twitch, Kick, YouTube, X). A returning client with a stored session skips this screen (rule auth-onboarding-vs-login-vs-remembered).

### Scope sets per role (Twitch)

| Role | Scopes | Why each one |
|---|---|---|
| Viewer | none beyond identity | The bot reads the viewer's id and name from the token. Viewer features (own TTS voice, own profile) run on the bot's side. |
| Moderator | `user:read:moderated_channels`, `user:read:chat`, `user:write:chat`, and the `moderator:*` scopes the `*AsOperator` calls use (ban/timeout, delete message, blocked terms, shield mode, unban requests, warnings, suspicious users, automod, announcements, chat settings) | Channel switcher; chat composer; every moderation action runs as the moderator |
| Broadcaster | today's minimal set + every channel scope the enabled features use (`Identity/FeatureScopeMap.cs`) | The bot acts for the channel: broadcast info, raids, polls, predictions, redemptions, VIPs, making the bot a moderator |

The exact `moderator:*` list is built from the code catalogue (`AuthService.cs:183`) at implementation time and checked against the live Twitch docs.

### Kick, YouTube, X
Each platform gets the same three choices. The scope sets come from the platform's live docs, checked before writing (rule verify-current-docs). Where a platform has no moderator scope for a third party, the moderator choice on that platform says so plainly and acts through the broadcaster's connection.

### Changing role later
A viewer made moderator, or a moderator who becomes a broadcaster, gets an in-app prompt. The prompt asks for only the extra scopes, by the redirect flow, in place. No logout (rule never-logout-for-scope-or-schema-changes).

### What the role choice does not do
The choice limits the scopes asked from the platform. It does not grant bot permissions: what a person may do in the bot stays with the channel's role ladder (`roles-permissions.md`). A user who picks Moderator but is not a moderator of any channel sees the empty state with that reason.

## View as — the owner sees the dashboard as a moderator or a viewer

Owner, verbatim (2026-10-16): "I can access it, but do i need a dedicated view as viewer action? I have my full bot ui so I can't test what a normal user sees"

### Decisions
- The channel owner can pick **Moderator** or **Viewer** in the profile menu. Only the owner of the open channel sees the entry.
- The choice is truthful, not cosmetic. The server applies it to every request, so pages, data and writes match what that role really gets.
- The choice can only LOWER the caller's level. It never raises it. A value other than `moderator` or `viewer` is ignored.
- A persistent banner "Viewing as <role>" with one Exit button shows while the choice is on. Exit restores the full role at once.
- The choice is remembered in the tab (`nnz.viewAs`, local storage) so a reload keeps it until Exit.
- It is not impersonation. The caller stays themselves; no token is minted and nothing is journalled as another person.

### Data flow
1. The dashboard stores the role and sends header `X-View-As: moderator|viewer` on every API request (`dashboard/src/api/client.ts` middleware).
2. `HttpViewAsScope` (Infrastructure) reads the header and maps it to a ceiling on the unified ladder: moderator = 10, viewer = 0.
3. `RoleResolver` caps the effective level at `MIN(level, ceiling)` and drops direct capability grants while the ceiling is on. Every Gate-2 check (`[RequireAction]`, `ActionAuthorizationService`) and `GET roles/effective/me` go through it, so the held action keys the dashboard reads are the lowered set.
4. The dashboard nav shows a page only when the caller holds that page's read action key, so the sidebar follows the same server answer.
5. The owner-only chat color write (`ChatIdentityController`) refuses the owner while the ceiling is on.

### What the server enforces
- Gate 2 for every endpoint with `[RequireAction]`: refused above the ceiling (403).
- `roles/effective/me`: reports the lowered level and held keys.
- Raise is impossible: `MIN` with the real level, and only two known values map to a ceiling.
- Not covered: chat commands and background work (no HTTP request, no header) — they keep the real role, as they should. The realtime hub keeps the real role for its push events; the data each page loads still goes through the lowered REST gate.

## Open for Stoney
- Broadcaster: all channel scopes of the enabled features at login (Arc's reading of "at login time"), or today's minimal set plus a prompt per feature?

---

<!-- merged-from: design/spec/roles-permissions.md | last change 2026-11-29 -->

# Interface Specification — Roles & Permissions Subsystem

**Status:** Implementable. Code from this directly.
**Sources (authoritative):** `2026-06-16-roles-and-permissions.md` (model), `2026-06-16-database-schema.md` (LOCKED schema — Domain B `ChannelMemberships`/`ChannelCommunityStandings`/`ActionDefinitions`/`ChannelActionOverrides`/`PermitGrants`; Domain C `Iam*`; O.9 `IamAuditLog`; O.8 `ModerationAuditLog`), `2026-06-16-stack-and-dependencies.md` (libs), `2026-06-16-decisions-resolved.md` (defaults).

**Binding conventions:** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/...")]`; surrogate PK `guid` via `Guid.CreateVersion7()`; tenant key `BroadcasterId` is `Guid`; soft-delete global filter; Newtonsoft.Json for app JSON.

---

## 0. Scope, planes, and the load-bearing migration

This subsystem owns **three authorization planes** and the **two gates** that read them:

| Plane | Axis | Gates | Ladder |
|---|---|---|---|
| **A — Community standing** | chat badges (earned/granted) | chat-command + cosmetics (Gate-2 on `community` actions) | `Everyone(0) < Subscriber(2) < Vip(4) < Artist(6) < Moderator(10)` |
| **B — Channel management** | administer the channel (dashboard/HTTP API) | **Gate-1** (entry) + **Gate-2** (per-action) on `management` actions | `Moderator(10) < LeadModerator(20) < Editor(30) < Broadcaster(40)` |
| **C — Platform IAM** | NoMercy Labs operators + service accounts (SaaS only) | cross-tenant/privileged platform ops, audited | named permission bundles (least-privilege, default-deny) |

**One unified ordered ladder** spans planes A+B for the per-action gate: `Everyone(0) < Subscriber(2) < Vip(4) < Artist(6) < Moderator(10) < LeadModerator(20) < Editor(30) < Broadcaster(40)`. The numeric `LevelValue` is the only thing compared — and it is **internal**: it lives in the entities (`LevelValue` columns) and the resolver, never in a DTO, API response, chat reply, or UI. Every outward surface names the rung (`ManagementRole` / `CommunityStanding` names, PRODUCT-ALIGNMENT glossary); a user never sees a level number.

- **Gate-1** = pure entry, **entry ≠ permission** (decided 2026-07-04): any authenticated caller may resolve tenant context for a channel that **exists** — community participant and channel manager alike. Fails closed only on a malformed id or a nonexistent channel. It carries **no** role floor: requiring management ≥ Moderator here would 403 every community-plane participant (viewer/sub/VIP) before their Everyone-floored actions ever reached Gate-2. All authorization — community AND management floors — is Gate-2's job, which makes **universal Gate-2 coverage a hard invariant**: every tenant-scoped controller action carries `[RequireAction]` (or a documented exemption), enforced by a reflection test.
- **Gate-2** = per-action: "is the caller's resolved level ≥ this action's effective required level for this channel?" New with this epic; replaces the "almost everything is just `[Authorize]`" gap.
- **`!permit`** — individual grants. **Effective level = MAX(Twitch-badge role, bot-role grants, individual capability grants)**, with two guardrails: **no escalation above the grantor's own level** (applies to every grantor), and **default-deny** (only capabilities whose `ActionDefinition.IsGrantableViaPermit == true` may be granted). The **Broadcaster (channel owner) is fully trusted and MAY grant Critical-tier capabilities** — paternalistic caps on what the owner can delegate do not exist; the owner is the sole authority over their channel. Critical grants are **always to a named individual user, never raised on a whole role tier** (§0.2), and the floor-tier guards that block a dangerous capability from being applied to a low *role* tier still hold.

### 0.2 Dangerous capabilities are delegated to a named individual, never raised on a role tier
A Critical- or ToS-tier capability is delegated by **granting it to a specific user** (a `PermitGrant` of `GrantType=Capability` naming one `UserId`), **never** by lowering the action's required level on a whole `ManagementRole` tier via a `ChannelActionOverride`. The override mechanism may **raise** a floor for everyone but must **not** be used to drop a dangerous capability onto an entire tier. The canonical case: *"one of my mods runs my stream deck and I want them to start and stop the broadcast."* The decision is to **grant that one person** the capability (`!permit @thatuser obs:control:broadcast`, owner-issued — a Critical-tier, permit-grantable key), **not** to make every Editor able to start and stop the stream. A Critical action that is **not** permit-grantable (for example `roles:manage`) cannot be delegated per user at all; its floor and a raise via `ChannelActionOverride` are the only levers. This keeps the blast radius of a dangerous capability to the exact individual the Broadcaster trusts, while the role tiers stay at their safe defaults. `SetActionOverrideAsync` rejects an override that would set a Critical-tier action's level below its `FloorLevel` (`VALIDATION_FAILED`); per-user reach into Critical capabilities is **only** via the Broadcaster-issued `PermitGrant` path.

### 0.3 OBS control and the Bot manager role (decided 2026-10-19, owner words in `dashboard-owner-words.md`)
**OBS.** Any OBS write (scene switch, source toggle or edit) needs **Editor (Channel editor) or higher by default**. A plain Moderator is refused by default. The Broadcaster has two ways to reach lower: **lower `obs:control` to Moderator** for the whole tier through a `ChannelActionOverride` (its floor is Moderator, so nothing below Moderator is accepted), or a **manual per-user grant**: the existing `PermitGrant` of `GrantType=Capability` for `obs:control` to one named user (`!permit @user obs:control`, or the dashboard permit dialog), revocable at any time (`!unpermit` / `RevokedAt`, optional `ExpiresAt`). `obs:control` is Critical-tier and permit-grantable. It is the one Critical key whose floor sits below its default, an owner exception to §0.2 (2026-10-19, Stoney: "obs is a new thing, editor with lowering options to mods and individuals"); a scene or source change is reversible, and the irreversible part, the broadcast start/stop, stays on its own Broadcaster key. The start/stop of the broadcast stays its own key (`obs:control:broadcast`, Broadcaster floor, same grant path). **OBS reads:** the live scene and source listing needs `obs:scene:read` (Moderator); the OBS connection settings and credentials need `obs:config:read` (Broadcaster, as before); `obs:config:write` stays Broadcaster and non-grantable.

**Bot manager.** A **Bot manager** is a named user the Broadcaster trusts to run the bot's authoring surfaces without any moderation or channel-admin power. It is a **capability bundle on its own axis**, not a rung of the ladder: it never changes `LevelValue`, it is not a `ManagementRole`, and it is **additive** with every other role (a user can be a Moderator and a Bot manager, a plain viewer and a Bot manager, or an Editor and a Bot manager). The Broadcaster assigns it by granting the bundle key `bot:manager:author` (Critical, permit-grantable, Broadcaster floor) to a named user through the same `PermitGrant` path (`!permit @user bot:manager:author`), and revokes it the same way. No role tier ever receives it by override (§0.2).

`IActionAuthorizationService.AuthorizeActionAsync` / `IRoleResolver.HasCapabilityAsync` treat a live (not revoked, not expired) `bot:manager:author` grant as satisfying every key in the **bot-manager bundle**. The bundle is a fixed set of action keys in `NomNomzBot.Domain/Identity/BotManagerBundle.cs` (no column, no schema change), exactly:
- Read and write of the authoring surfaces: `commands:*`, `pipelines:*`, `eventresponses:*`, `chattriggers:*`, `voicetriggers:*`, `chatpolls:*`, `timers:*`, `widget:*`, `sounds:*`, `quotes:*`, `sdk:read`, `code:script:author`.
- Bundles: `bundles:read`, `bundles:export`, `bundles:import` (not `bundles:publish`).
- Voice and music authoring: `tts:config:*`, `tts:voice:*`, `music:config:*`, `music:library:write`.

The bundle **never** includes: any moderation key (`moderation:*`, ban, timeout, delete, automod, `spam:*`, `trust:*`), any channel-editor power (channel settings, `obs:*`, `live-ops:*`, `integration:*`, `webhooks:*`, `automation:tokens:*`), role and permit management (`roles:*`, `permit:issue`), credentials and billing. Extending the bundle is a seed-catalogue change to `BotManagerBundle`, never a per-channel edit. Scripts, pipelines and overlays run as the streamer (decided 2026-11-29): editing them defaults to Editor, and the broadcaster may lower each key to Moderator. Whoever holds the edit key may use every action; no per-action check runs when the work is saved or when it runs. A Moderator keeps the other authoring defaults in the seed catalogue; the bundle exists so a user who is **not** a Moderator can hold them without a moderation badge.

#### Surface access matrix
`Read` and `Write` name the lowest role that passes by default (role names only, never numbers). `Grant override` names what else passes: **Bot manager** = holder of `bot:manager:author`; **named grant** = a Broadcaster-issued `PermitGrant` for that exact key.

| Surface | Read | Write | Grant override |
|---|---|---|---|
| OBS scenes and sources (listing) | Moderator (`obs:scene:read`) | Editor (`obs:control`) | Write: the Broadcaster may lower it to Moderator, or name one user for `obs:control`; Bot manager does not apply |
| OBS settings and credentials | Broadcaster (`obs:config:read`) | Broadcaster (`obs:config:write`) | None (not grantable for write) |
| OBS start and stop of the broadcast | Moderator (`obs:scene:read`) | Broadcaster (`obs:control:broadcast`) | Named grant for `obs:control:broadcast` |
| Scripts and code editor | Moderator (`sdk:read`) | Editor (`code:script:author`) | Lower to Moderator, Bot manager, or named grant |
| Overlays and widgets | Moderator (`widget:read`) | Editor (`widget:write`, `widget:compile`, `widget:rollback`, `widget:install`) | Lower to Moderator, Bot manager, or named grant |
| Pipelines | Moderator (`pipelines:read`) | Editor (`pipelines:write`) | Lower to Moderator, Bot manager, or named grant |
| Commands (custom and built-in) | Moderator (`commands:read`) | Moderator (`commands:write`, `commands:builtin:write`) | Bot manager, or named grant |
| Event responses | Moderator (`eventresponses:read`) | Moderator (`eventresponses:write`) | Bot manager, or named grant |
| Triggers (chat and voice) | Moderator (`chattriggers:read`, `voicetriggers:read`) | Moderator (`chattriggers:write`, `voicetriggers:write`) | Bot manager, or named grant |
| Timers | Moderator (`timers:read`) | Moderator (`timers:write`) | Bot manager, or named grant |
| Library: sounds | Moderator (`sounds:read`) | Moderator (`sounds:write`) | Bot manager, or named grant |
| Library: quotes | Vip (`quotes:read`) | Vip (`quotes:write`) | Bot manager, or named grant |
| Bundles and templates (export, import) | Moderator (`bundles:read`) | Editor (`bundles:export`, `bundles:import`) | Bot manager, or named grant; publish is Broadcaster only |
| TTS configuration and voices | Moderator (`tts:config:read`) | Moderator (`tts:config:write`) | Bot manager, or named grant |
| Music configuration and library | Moderator (`music:config:read`) | Editor (`music:config:write`); Moderator (`music:library:write`) | Bot manager, or named grant |
| Moderation (ban, timeout, delete, automod) | Moderator | Moderator and up | Bot manager does not apply |
| Roles, permits, channel settings, integrations | Per seed catalogue | Broadcaster or Editor per key | Bot manager does not apply |

### 0.1 Migration note (do NOT silently "fix")
The original code used `string BroadcasterId` / `string userId` (`ITenantScoped.BroadcasterId : string`, `Permission.Id : int`, `ChannelAccessService` string args). The LOCKED schema (§1.1/§1.2) **widens `ITenantScoped.BroadcasterId` `string → Guid`** and makes all PKs `guid`. This spec targets the **locked `Guid` shape** for entities and for the six authorization services below. **Exception:** `IChannelAccessService` keeps `string` ids (the JWT `sub` and the tenant key in string form, parsed inside the impl) — its authoritative contract is `platform-conventions.md` §3.2. The generic `Permission` entity and `IPermissionService` string-permission methods are **replaced** by `ActionDefinitions` + `ChannelActionOverrides` + `PermitGrants` and the typed services below (schema §B note: *"Replaces the current generic `Permission`"*). `IPermissionService` (`Application/Identity/Services/IPermissionService.cs`, `Infrastructure/Identity/PermissionService.cs`, and the legacy `PermissionsController`) is **dead legacy**: no authorization path calls it, it is superseded by `IActionAuthorizationService` + `IPermitService`, and it is **deleted by S-RETIRE-LEGACY**. Do not grow it and do not call it.

---

## 1. Entities (LOCKED schema — owned by this subsystem)

Do **not** redefine columns; the rows below name the table, its key fields, and the schema anchor. All implement `BaseEntity`/`SoftDeletableEntity` per the schema's per-table flag. `[VC:enum]` columns are stored as text via an EF `ValueConverter` (Newtonsoft.Json convention); enums live in `NomNomzBot.Domain.Enums`.

| Entity (table) | Schema | Key fields (type) | Tenant / Global |
|---|---|---|---|
| **`ChannelMembership`** (`ChannelMemberships`) `[soft-delete]` | B.1 | `Id guid` PK; `BroadcasterId guid` FK→Channels; `UserId guid` FK→Users; `ManagementRole string(20)` [VC:enum `ManagementRole`]; `LevelValue int`; `Source string(20)` [VC:enum `MembershipSource`]; `GrantedAt timestamp`; `GrantedByUserId guid?`; `LastSyncedAt timestamp?`. **Unique** `(BroadcasterId, UserId)`. | tenant |
| **`ChannelCommunityStanding`** (`ChannelCommunityStandings`) | B.2 | `Id guid` PK; `BroadcasterId guid` FK→Channels; `UserId guid` FK→Users; `Standing string(20)` [VC:enum `CommunityStanding`]; `LevelValue int`; `Source string(20)` [VC:enum `StandingSource`]; `SubTier string(8)?`; `LastSeenAt timestamp?`. **Unique** `(BroadcasterId, UserId)`. | tenant |
| **`ActionDefinition`** (`ActionDefinitions`) `[GLOBAL, seed]` | B.3 | `Id guid` PK; `ActionKey string(100)` Unique; `Plane string(20)` [VC:enum `AuthPlane`]; `DefaultLevel int`; `FloorLevel int`; `FloorTier string(20)` [VC:enum `DangerTier`]; `IsGrantableViaPermit bool`; `Description string(500)?`. | global |
| **`ChannelActionOverride`** (`ChannelActionOverrides`) `[soft-delete]` | B.4 | `Id guid` PK; `BroadcasterId guid` FK→Channels; `ActionDefinitionId guid` FK→ActionDefinitions; `OverrideLevel int`; `SetByUserId guid?`. **Unique** `(BroadcasterId, ActionDefinitionId)`. | tenant |
| **`PermitGrant`** (`PermitGrants`) `[soft-delete]` | B.5 | `Id guid` PK; `BroadcasterId guid` FK→Channels; `UserId guid` FK→Users; `GrantType string(20)` [VC:enum `PermitGrantType`]; `GrantedRole string(20)?` [VC:enum `ManagementRole`]; `ActionDefinitionId guid?` FK→ActionDefinitions; `GrantedByUserId guid` FK→Users; `ExpiresAt timestamp?`; `RevokedAt timestamp?`; `Reason string(500)?`. **Index** `(BroadcasterId, UserId)`. | tenant |
| **`IamPermission`** (`IamPermissions`) `[GLOBAL, seed]` | C.1 | `Id guid` PK; `Key string(60)` Unique; `Category string(20)` [VC:enum `IamCategory`]; `IsSensitive bool`; `Description string(500)?`. | global |
| **`IamRole`** (`IamRoles`) `[GLOBAL, soft-delete]` | C.2 | `Id guid` PK; `Name string(40)` Unique; `IsSystem bool`; `Description string(500)?`. | global |
| **`IamRolePermission`** (`IamRolePermissions`) | C.3 | `Id guid` PK; `RoleId guid` FK→IamRoles; `PermissionId guid` FK→IamPermissions. **Unique** `(RoleId, PermissionId)`. | global |
| **`IamPrincipal`** (`IamPrincipals`) `[GLOBAL, soft-delete]` | C.4 | `Id guid` PK; `PrincipalType string(20)` [VC:enum `IamPrincipalType`]; `UserId guid?` FK→Users; `Name string(100)`; `EmailCipher string(512)?`; `SubjectKeyId guid?` FK→CryptoKey; `ServiceAccountKeyHash string(128)?`; `IsActive bool`; `ExpiresAt timestamp?`. | global |
| **`IamRoleAssignment`** (`IamRoleAssignments`) | C.5 | `Id guid` PK; `PrincipalId guid` FK→IamPrincipals; `RoleId guid` FK→IamRoles; `ScopeChannelId guid?` FK→Channels (null = platform-wide); `AssignedByPrincipalId guid?`; `ExpiresAt timestamp?`; `RevokedAt timestamp?`; `Reason string(500)?`. **Unique** `(PrincipalId, RoleId, ScopeChannelId)`. | global |
| **`IamAuditLog`** (`IamAuditLog`) `[APPEND-ONLY]` | O.9 | `Id bigint` PK; `PrincipalId guid` FK→IamPrincipals; `PrincipalType string(20)` [VC:enum]; `Permission string(60)`; `TargetBroadcasterId guid?` FK→Channels; `TargetResource string(150)?`; `Justification text?`; `BreakGlass bool`; `Outcome string(20)` [VC:enum `IamOutcome`]; `SourceIpCipher string(255)?` **[PII-shred]**; `OccurredAt timestamp`. | global, append-only |

**Read-only dependency (not owned):** `Users` (A.1 — `Id`, `IsPlatformPrincipal`), `Channels` (A.2 — tenant root), `CryptoKey` (Q.1 — `IamPrincipal.SubjectKeyId`), `ModerationAuditLog` (O.8 — written by moderation subsystem; this subsystem reads `cross_tenant_access` rows only when correlating Plane-C access).

### 1.1 Enums (`NomNomzBot.Domain/Identity/Enums/`; `[VC:enum]` text-stored)
`ManagementRole { Moderator, LeadModerator, Editor, Broadcaster }` (values 10/20/30/40 via `[Display]`/extension `ToLevel()`).
`CommunityStanding { Everyone, Subscriber, Vip, Artist, Moderator }` (0/2/4/6/10).
`AuthPlane { Community, Management }`.
`DangerTier { Critical, Tos, Low }`.
`MembershipSource { TwitchBadge, HelixEditors, BotGrant, Owner }`.
`StandingSource { ChatTags, EventSubBadge, HelixSeed }` (`HelixSeed` = a Subscriber/Vip standing seeded from a Twitch snapshot by `ReconcileTwitchStandingsAsync`, §3.5).
`PermitGrantType { Role, Capability }`.
`IamCategory { Tenant, Billing, Audit, Iam, FeatureFlag, Content }` (`Content` = platform content authoring/propagation, platform-admin.md §4).
`IamPrincipalType { Employee, ServiceAccount }`.
`IamOutcome { Allowed, Denied }`.
**As-built:** `Domain/Identity/Enums/PermissionLevel.cs` is the one unified ladder (one ladder, no parallel `AuthLevel`): `Everyone, Subscriber, Vip, Artist, Moderator, LeadModerator, Editor, Broadcaster`, with `int ToLevelValue(this PermissionLevel)` returning 0/2/4/6/10/20/30/40 (`AuthorizationLadder`). `ChatMessageHandler.HasPermission` and command/trigger floors read this same enum. The level-20 rung is named `LeadModerator` everywhere (enum, seed catalogue, DTOs).

---

## 2. Domain events

Events inherit the canonical `DomainEventBase` (platform-conventions §2.0 — an **abstract class** providing `Guid EventId`, `Guid BroadcasterId`, `DateTimeOffset OccurredAt`; do **NOT** redeclare these). Published via `IEventBus`, placed in `NomNomzBot.Domain/Identity/Events/AuthorizationEvents.cs` (namespace `NomNomzBot.Domain.Identity.Events`). They are **sealed classes** (never records) with init-only required props; the publisher sets the inherited `Guid BroadcasterId` (tenant-scoped events) or leaves it `Guid.Empty` (platform-level).

```csharp
public sealed class ManagementRoleChangedEvent : DomainEventBase  // B.1 upsert/soft-delete
{
    public required Guid TargetUserId { get; init; }
    public required ManagementRole? OldRole { get; init; }          // null = newly added
    public required ManagementRole? NewRole { get; init; }          // null = removed
    public required MembershipSource Source { get; init; }
    public required Guid? ChangedByUserId { get; init; }            // null = Helix/badge sync
}

public sealed class CommunityStandingChangedEvent : DomainEventBase // B.2 upsert
{
    public required Guid TargetUserId { get; init; }
    public required CommunityStanding OldStanding { get; init; }
    public required CommunityStanding NewStanding { get; init; }
    public required StandingSource Source { get; init; }
}

public sealed class ActionLevelOverriddenEvent : DomainEventBase   // B.4 set/reset
{
    public required Guid ActionDefinitionId { get; init; }
    public required string ActionKey { get; init; }
    public required int? OldLevel { get; init; }                    // null = was default
    public required int NewEffectiveLevel { get; init; }            // floor-clamped result
    public required Guid SetByUserId { get; init; }
}

public sealed class PermitGrantedEvent : DomainEventBase          // B.5 create
{
    public required Guid GrantId { get; init; }
    public required Guid TargetUserId { get; init; }
    public required PermitGrantType GrantType { get; init; }
    public required ManagementRole? GrantedRole { get; init; }
    public required string? CapabilityActionKey { get; init; }
    public required Guid GrantedByUserId { get; init; }
    public required DateTime? ExpiresAt { get; init; }
}

public sealed class PermitRevokedEvent : DomainEventBase          // B.5 revoke/expire
{
    public required Guid GrantId { get; init; }
    public required Guid TargetUserId { get; init; }
    public required Guid? RevokedByUserId { get; init; }            // null = auto-expiry
    public required string Reason { get; init; }                   // "unpermit" | "expired"
}

public sealed class AuthorizationDeniedEvent : DomainEventBase    // Gate-1 or Gate-2 denial
{
    public required Guid CallerUserId { get; init; }
    public required string ActionKey { get; init; }                // "" for Gate-1 entry denial
    public required int RequiredLevel { get; init; }
    public required int CallerLevel { get; init; }
    public required string Gate { get; init; }                     // "gate1" | "gate2"
}

public sealed class IamAccessEvaluatedEvent : DomainEventBase     // Plane-C → also persists IamAuditLog
{
    public required Guid PrincipalId { get; init; }
    public required string Permission { get; init; }
    public required Guid? TargetBroadcasterId { get; init; }
    public required bool BreakGlass { get; init; }
    public required IamOutcome Outcome { get; init; }
}
```

---

## 3. Service interfaces

The six authorization contracts (`IRoleResolver`, `IActionAuthorizationService`, `IMembershipService`, `ICommunityStandingService`, `IPermitService`, `IPlatformIamService`) live in `NomNomzBot.Application/Contracts/Authorization/` (namespace `NomNomzBot.Application.Contracts.Authorization`); `IChannelAccessService` lives in `NomNomzBot.Application/Identity/Services/`. Implementations are in `NomNomzBot.Infrastructure/Identity/`. All read/write through `IApplicationDbContext` + `IUnitOfWork`; mutating methods publish the events in §2 and `await _uow.SaveChangesAsync(ct)` before returning.

### 3.1 `IChannelAccessService` — Gate-1 (EXTEND existing)
Existing interface kept; the Plane-C path (`IsPlatformPrincipal` / `IPlatformIamService`) replaces the `User.IsAdmin` check.

> **Single owner of the full surface:** `IChannelAccessService` is defined authoritatively in `platform-conventions.md` §3.2 (`Application/Identity/Services/IChannelAccessService.cs`), which carries **both** `CanResolveTenantAsync` *and* `ResolveOwnChannelAsync` (the owner-channel resolver the `TenantResolutionMiddleware`/`OBSRelayHub` IDOR fix needs). As-built, the ids stay `string` and `ResolveOwnChannelAsync` returns a bare `Guid` (`Guid.Empty` = no channel). Do not redeclare a narrower interface; the type has both methods.

```csharp
public interface IChannelAccessService
{
    // Gate-1 = pure entry (entry ≠ permission, §0): true iff userId parses as a Guid and channelId names an
    // existing, Active, non-soft-deleted channel. All floors are Gate-2's.
    Task<bool> CanResolveTenantAsync(string userId, string channelId, CancellationToken cancellationToken = default);

    // Owner-channel resolver — defined in platform-conventions.md §3.2; listed here so the surface is not truncated.
    Task<Guid> ResolveOwnChannelAsync(string userId, CancellationToken cancellationToken = default);
}
```

### 3.2 `IRoleResolver` — resolves the effective level (the MAX rule)
```csharp
public interface IRoleResolver
{
    // Computes the caller's effective unified-ladder level for a channel:
    // MAX(community standing, management role, active non-expired !permit role grant). Pure read; no writes.
    Task<Result<int>> ResolveEffectiveLevelAsync(Guid userId, Guid broadcasterId, CancellationToken cancellationToken = default);

    // Full breakdown for the permissions UI / debugging: each plane's contributing level + the winning source.
    Task<Result<ResolvedAccessDto>> ResolveAccessAsync(Guid userId, Guid broadcasterId, CancellationToken cancellationToken = default);

    // True if the caller holds (via role OR direct capability grant OR resolved level) the given action key.
    // The canonical "can this user do this action" rule — backs BOTH chat-command gating and HTTP Gate-2.
    Task<Result<bool>> HasCapabilityAsync(Guid userId, Guid broadcasterId, string actionKey, CancellationToken cancellationToken = default);

    // True when a platform-wide network block (active or partial, never lifted) stands against the user. Not
    // tenant-scoped: a blocked actor is denied every Gate-2 action in every channel, whatever their level there.
    Task<Result<bool>> IsNetworkBlockedAsync(Guid userId, CancellationToken cancellationToken = default);
}
```

### 3.3 `IActionAuthorizationService` — Gate-2 + per-action config (REPLACES generic `IPermissionService` authz)
```csharp
public interface IActionAuthorizationService
{
    // Gate-2: effectiveRequired = clamp(override ?? default, floor, Broadcaster); allow iff resolved caller level ≥ it
    // OR the caller holds a direct per-user capability grant for this exact action (the HTTP mirror of
    // HasCapabilityAsync — how a broadcaster delegates an above-floor, permit-grantable action such as
    // channel:title:write to a specific mod; the bot then acts on the broadcaster's own token). Bounded by
    // construction: a grant can only exist for an IsGrantableViaPermit action, so non-delegable Critical actions
    // stay locked. Emits AuthorizationDeniedEvent on deny. Fails closed if action key unknown.
    Task<Result<bool>> AuthorizeActionAsync(Guid userId, Guid broadcasterId, string actionKey, CancellationToken cancellationToken = default);

    // Resolved required level for one action in a channel (override clamped to floor). Read-only; drives UI + AuthorizeActionAsync.
    Task<Result<int>> GetEffectiveLevelAsync(Guid broadcasterId, string actionKey, CancellationToken cancellationToken = default);

    // Full per-channel action matrix (definition + default + floor + tier + current override + grantable flag) for the permissions screen.
    Task<Result<IReadOnlyList<ActionPermissionDto>>> GetActionMatrixAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    // Upsert ChannelActionOverride. Validates clamp to [floor, Broadcaster]; rejects below floor (VALIDATION_FAILED).
    // Emits ActionLevelOverriddenEvent. Returns the stored effective level.
    Task<Result<int>> SetActionOverrideAsync(Guid broadcasterId, string actionKey, int level, Guid setByUserId, CancellationToken cancellationToken = default);

    // Soft-delete the override → action reverts to its global default. Emits ActionLevelOverriddenEvent (NewEffectiveLevel = default).
    Task<Result> ResetActionOverrideAsync(Guid broadcasterId, string actionKey, Guid setByUserId, CancellationToken cancellationToken = default);
}
```

### 3.4 `IMembershipService` — Plane-B ladder writes + Helix/badge sync
```csharp
public interface IMembershipService
{
    // Upsert a management-ladder membership (moderator/lead-moderator/editor/broadcaster). Recomputes LevelValue.
    // Guardrail: grantedByUserId may not grant a role above their own resolved level (FORBIDDEN). Emits ManagementRoleChangedEvent.
    Task<Result<ChannelMembershipDto>> SetManagementRoleAsync(Guid broadcasterId, Guid userId, ManagementRole role, MembershipSource source, Guid? grantedByUserId, CancellationToken cancellationToken = default);

    // Soft-delete a membership (demote/remove). Owner (Source=Owner) is non-removable (VALIDATION_FAILED). Emits ManagementRoleChangedEvent(NewRole=null).
    Task<Result> RemoveManagementRoleAsync(Guid broadcasterId, Guid userId, Guid? removedByUserId, CancellationToken cancellationToken = default);

    // Reconcile twitch_badge + helix_editors-sourced memberships from a freshly-fetched snapshot (idempotent upsert + prune of stale synced rows;
    // bot_grant/owner rows untouched). Sets LastSyncedAt. Emits ManagementRoleChangedEvent per delta.
    // `authoritativeSources` names which MembershipSource values this snapshot is authoritative for (only those synced rows are pruned).
    Task<Result> SyncManagementFromTwitchAsync(Guid broadcasterId, IReadOnlyList<TwitchManagementMember> snapshot, IReadOnlySet<MembershipSource> authoritativeSources, CancellationToken cancellationToken = default);

    // Paginated membership list for the dashboard roles screen.
    Task<Result<PagedList<ChannelMembershipDto>>> ListMembershipsAsync(Guid broadcasterId, int page, int pageSize, CancellationToken cancellationToken = default);
}
```

### 3.5 `ICommunityStandingService` — Plane-A writes (chat-tag / EventSub badge sourced)
```csharp
public interface ICommunityStandingService
{
    // Upsert a viewer's community standing from chat tags or an EventSub badge. Recomputes LevelValue.
    // Emits CommunityStandingChangedEvent only on change. Hot-path friendly (single upsert).
    Task<Result> UpsertStandingAsync(Guid broadcasterId, Guid userId, CommunityStanding standing, StandingSource source, string? subTier, CancellationToken cancellationToken = default);

    // Read a viewer's current standing (Everyone if none recorded).
    Task<Result<CommunityStanding>> GetStandingAsync(Guid broadcasterId, Guid userId, CancellationToken cancellationToken = default);

    // Reconcile a channel's Plane-A standings against a freshly-read Twitch subscriber + VIP snapshot (StandingSource.HelixSeed):
    // raises every reported sub/VIP; on a FULLY authoritative read downgrades a Helix-seeded sub/VIP who no longer appears.
    // Prune-safe (a partial read only raises) and it manages only Helix-seeded Subscriber/Vip rows — an Artist or Moderator standing is never clobbered.
    Task<Result> ReconcileTwitchStandingsAsync(Guid broadcasterId, CommunityStandingSnapshot snapshot, CancellationToken cancellationToken = default);
}
```

### 3.6 `IPermitService` — `!permit` / `!unpermit` (REPLACES generic grant/revoke)
```csharp
public interface IPermitService
{
    // !permit @user <role>. Guardrails: (1) role ≤ Broadcaster (Owner is non-grantable — owner is sole, set at install, never via permit; else FORBIDDEN);
    // (2) no-escalation — granted role ≤ grantor's resolved level (else FORBIDDEN). Optional expiry. Emits PermitGrantedEvent.
    Task<Result<PermitGrantDto>> GrantRoleAsync(Guid broadcasterId, Guid targetUserId, ManagementRole role, Guid grantedByUserId, DateTime? expiresAt, string? reason, CancellationToken cancellationToken = default);

    // !permit @user <actionKey>. Always a per-user capability grant (§0.2 — never raised on a role tier). Guardrails:
    // (1) default-deny — ActionDefinition.IsGrantableViaPermit must be true (else FORBIDDEN);
    // (2) no-escalation — the grantor must themselves be authorized for the action (Critical-tier actions are thus
    //     grantable only by the Broadcaster, who is fully trusted and sits at/above every floor — §0, §0.2);
    // (3) tier guard — a Critical/ToS capability is delegated to this one named UserId, never dropped onto a role tier.
    // Optional expiry. Emits PermitGrantedEvent.
    Task<Result<PermitGrantDto>> GrantCapabilityAsync(Guid broadcasterId, Guid targetUserId, string actionKey, Guid grantedByUserId, DateTime? expiresAt, string? reason, CancellationToken cancellationToken = default);

    // !unpermit @user [actionKey|role]. Soft-deletes matching active grant(s); sets RevokedAt. Emits PermitRevokedEvent.
    Task<Result> RevokeAsync(Guid broadcasterId, Guid targetUserId, string? actionKeyOrRole, Guid revokedByUserId, CancellationToken cancellationToken = default);

    // Active (non-expired, non-revoked) grants for a channel — permissions UI + audit.
    Task<Result<IReadOnlyList<PermitGrantDto>>> ListActiveGrantsAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    // Sweep: soft-delete grants past ExpiresAt (called by a BackgroundService). Emits PermitRevokedEvent(Reason="expired") per row. Returns count.
    Task<Result<int>> ExpireDueGrantsAsync(CancellationToken cancellationToken = default);
}
```

### 3.7 `IPlatformIamService` — Plane-C (ONE service on every profile)

There is **one** `PlatformIamService` (`Infrastructure/Identity/PlatformIamService.cs`), registered for every deployment. It branches on the deployment mode read once from `DeploymentContext` (exposed as `IsSaasDeploymentAsync`), never on a swapped adapter and never on a count of `IamPrincipal` rows: **self-host** (mode ≠ Saas) → `AuthorizePlatformAsync` returns allow with no audit (owner = full; the bootstrapped owner still holds a real principal); **SaaS** → default-deny, checks the principal's effective permissions, **always** appends the `IamAuditLog` row itself and emits `IamAccessEvaluatedEvent`. There is no separate self-host adapter class and no separate audit-writer sink.

```csharp
public interface IPlatformIamService
{
    // Plane-C authorization: does the principal hold this permission (optionally scoped to a tenant)?
    // SaaS: ALWAYS writes IamAuditLog (allowed|denied) and emits IamAccessEvaluatedEvent. Self-host: true, no audit.
    // targetResource is an optional free-form id of the acted-upon resource (e.g. the impersonated user), recorded on the audit row.
    Task<Result<bool>> AuthorizePlatformAsync(Guid principalId, string permissionKey, Guid? targetBroadcasterId, bool breakGlass, string? justification, CancellationToken cancellationToken = default, string? targetResource = null);

    // Resolve the IamPrincipal for an authenticated platform user (Users.IsPlatformPrincipal). Null if not a platform principal.
    Task<Result<IamPrincipalDto?>> ResolvePrincipalAsync(Guid userId, CancellationToken cancellationToken = default);

    // The deployment-shape fact the whole plane keys on (mode == Saas), exposed for the ASP.NET Plane-C policy handler:
    // a caller holding the platform-principal claim but NO principal row is allowed only on self-host (implicit-full);
    // on SaaS that is a fail-closed misconfiguration. The handler cannot probe via AuthorizePlatformAsync with a
    // sentinel id — on SaaS that would write an IamAuditLog row violating its FK to IamPrincipals.
    Task<bool> IsSaasDeploymentAsync(CancellationToken cancellationToken = default);

    // Provision a new IamPrincipal: an employee (over an existing User, which is flagged IsPlatformPrincipal) or a service
    // account (generates a key, stores its ServiceAccountKeyHash, returns it once). Assigns the requested RoleIds.
    // Requires the acting principal to hold iam:principal:create. Audited on SaaS.
    Task<Result<IamPrincipalDto>> CreatePrincipalAsync(Guid actingPrincipalId, CreatePrincipalRequest request, CancellationToken cancellationToken = default);

    // Assign a role to a principal, optionally tenant-scoped + time-boxed. Requires caller iam:manage. Audited on SaaS.
    Task<Result<IamRoleAssignmentDto>> AssignRoleAsync(Guid actingPrincipalId, Guid principalId, Guid roleId, Guid? scopeChannelId, DateTime? expiresAt, string? reason, CancellationToken cancellationToken = default);

    // Revoke an assignment (sets RevokedAt). Requires caller iam:manage.
    Task<Result> RevokeAssignmentAsync(Guid actingPrincipalId, Guid assignmentId, string? reason, CancellationToken cancellationToken = default);

    // Effective platform permission keys for a principal (union over active, non-expired, in-scope role assignments).
    Task<Result<IReadOnlyList<string>>> GetEffectivePermissionsAsync(Guid principalId, Guid? scopeChannelId, CancellationToken cancellationToken = default);

    // The role catalog with each role's permission bundle — the admin screen's role picker.
    Task<Result<IReadOnlyList<IamRoleDto>>> ListRolesAsync(CancellationToken cancellationToken = default);

    // Every principal with its ACTIVE assignments — the admin IAM screen's principal list.
    Task<Result<IReadOnlyList<IamPrincipalSummaryDto>>> ListPrincipalsAsync(CancellationToken cancellationToken = default);

    // Deactivate a principal AND clear the backing employee user's IsPlatformPrincipal marker (the demote).
    // A principal cannot deactivate itself (lockout guard). Requires caller iam:manage.
    Task<Result> DeactivatePrincipalAsync(Guid actingPrincipalId, Guid principalId, string? reason, CancellationToken cancellationToken = default);

    // Reactivate a principal and restore the employee user's IsPlatformPrincipal marker. Requires caller iam:manage.
    Task<Result> ReactivatePrincipalAsync(Guid actingPrincipalId, Guid principalId, CancellationToken cancellationToken = default);
}
```

---

## 4. DTOs / contracts

Records in `NomNomzBot.Application.Contracts.Authorization` (new domain folder). Inbound request records in the same namespace; controller-local DTOs follow the existing `PermissionsController` pattern only for tiny request bodies.

```csharp
// ── Resolution / read models ────────────────────────────────────────────────
// Role NAMES only on the wire (PRODUCT-ALIGNMENT glossary): the numeric LevelValue stays inside the resolver/entities.
// `EffectiveRung` is the unified-ladder rung name (the PermissionLevel enum: Everyone…Broadcaster) the comparison resolved to.
public sealed record ResolvedAccessDto(
    Guid UserId, Guid BroadcasterId, PermissionLevel EffectiveRung,
    CommunityStanding CommunityStanding,
    ManagementRole? ManagementRole,
    ManagementRole? PermitRole, IReadOnlyList<string> PermitCapabilities,
    string WinningSource);                                    // "community" | "management" | "permit"

public sealed record ChannelMembershipDto(
    Guid Id, Guid UserId, string? Username, ManagementRole Role,
    MembershipSource Source, Guid? GrantedByUserId, DateTime GrantedAt, DateTime? LastSyncedAt);

public sealed record ActionPermissionDto(
    Guid ActionDefinitionId, string ActionKey, AuthPlane Plane, string? Description,
    PermissionLevel DefaultRung, PermissionLevel FloorRung, DangerTier FloorTier, bool IsGrantableViaPermit,
    PermissionLevel? OverrideRung, PermissionLevel EffectiveRung); // EffectiveRung = clamp(override ?? default, floor, Broadcaster) — compared by LevelValue internally, surfaced as the rung name

public sealed record PermitGrantDto(
    Guid Id, Guid UserId, string? Username, PermitGrantType GrantType,
    ManagementRole? GrantedRole, string? CapabilityActionKey,
    Guid GrantedByUserId, DateTime? ExpiresAt, DateTime? RevokedAt, string? Reason, DateTime CreatedAt);

public sealed record IamPrincipalDto(
    Guid Id, IamPrincipalType PrincipalType, Guid? UserId, string Name, bool IsActive, DateTime? ExpiresAt);

public sealed record IamRoleAssignmentDto(
    Guid Id, Guid PrincipalId, Guid RoleId, string RoleName, Guid? ScopeChannelId,
    DateTime? ExpiresAt, DateTime? RevokedAt, string? Reason, DateTime CreatedAt);

// External snapshot fed into membership sync (built by the Twitch integration subsystem).
public sealed record TwitchManagementMember(
    Guid UserId, string TwitchUserId, ManagementRole Role, MembershipSource Source);

// ── Inbound request records ─────────────────────────────────────────────────
public sealed record SetActionLevelRequest(string ActionKey, int Level);
public sealed record SetManagementRoleRequest(Guid UserId, ManagementRole Role);
public sealed record GrantPermitRequest(Guid UserId, PermitGrantType GrantType,
    ManagementRole? Role, string? ActionKey, DateTime? ExpiresAt, string? Reason);
public sealed record AssignIamRoleRequest(Guid PrincipalId, Guid RoleId,
    Guid? ScopeChannelId, DateTime? ExpiresAt, string? Reason);
public sealed record CreatePrincipalRequest(IamPrincipalType PrincipalType, Guid? UserId,
    string DisplayName, IReadOnlyList<Guid> RoleIds, string? ServiceAccountName);
```

---

## 5. Controller endpoints

Four controllers (`RolesController`, `ActionPermissionsController`, `PermitsController`, `PlatformIamController`). All `[ApiVersion("1.0")]`, inherit `BaseController`, `[Authorize]`, return `StatusResponseDto<T>`/`PaginatedResponse<T>` via `ResultResponse(...)`. Channel-scoped route templates are `{channelId}` **strings**; the wire form of an owned id is a ULID (see `platform-conventions.md` §5 "Wire id format").

**Role gate** — **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). **Gate-2** = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the gate column before the service call (403 `FORBIDDEN` when the caller's resolved level is below the action's effective level). **Plane-C** rows (§5.4) = `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, ...)`; the ASP.NET `[Authorize(Policy="<key>")]` policy name **is** the permission key verbatim. The keys are seeded global `ActionDefinitions` (schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`.

### 5.1 `RolesController` — `[Route("api/v{version:apiVersion}/channels/{channelId}/roles")]`
| Verb | Path | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<PaginatedResponse<ChannelMembershipDto>>` | management / Moderator · `roles:read` |
| PUT | `/` | `SetManagementRoleRequest` (`{ userId, role }`) | `StatusResponseDto<ChannelMembershipDto>` | management / Broadcaster · `roles:manage` (Critical: managing mods/roles) |
| DELETE | `/{userId:guid}` | — | `StatusResponseDto<object>` | management / Broadcaster · `roles:manage` |
| GET | `/effective/me` | — | `StatusResponseDto<ResolvedAccessDto>` | (Gate-1 only — self-introspection; a pure viewer must be able to learn they hold no management role) |
| GET | `/effective/{userId:guid}` | — | `StatusResponseDto<ResolvedAccessDto>` | management / Moderator · `roles:read` |

### 5.2 `ActionPermissionsController` — `[Route("api/v{version:apiVersion}/channels/{channelId}/action-permissions")]`
(Replaces the generic `PermissionsController` grant/revoke surface; the old controller is removed once callers migrate.)
| Verb | Path | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<List<ActionPermissionDto>>` (the matrix) | management / Moderator · `roles:read` |
| PUT | `/{actionKey}` | `{ "level": int }` | `StatusResponseDto<int>` (effective level) | management / Broadcaster · `roles:manage` |
| DELETE | `/{actionKey}` | — | `StatusResponseDto<object>` | management / Broadcaster · `roles:manage` |

### 5.3 `PermitsController` — `[Route("api/v{version:apiVersion}/channels/{channelId}/permits")]`
| Verb | Path | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/` | — | `StatusResponseDto<List<PermitGrantDto>>` | management / Moderator · `roles:read` |
| POST | `/role` | `{ userId, role, expiresAt?, reason? }` | `StatusResponseDto<PermitGrantDto>` | management / Broadcaster · `permit:issue` (configurable default, lowerable to Editor) |
| POST | `/capability` | `{ userId, actionKey, expiresAt?, reason? }` | `StatusResponseDto<PermitGrantDto>` | management / Broadcaster · `permit:issue` |
| DELETE | `/{userId:guid}` | `?actionKeyOrRole=` (query) | `StatusResponseDto<object>` | management · `permit:issue` |

> Chat `!permit`/`!unpermit` are **not** HTTP — they enter via `ChatMessageHandler` → `IPermitService`, gated by `IActionAuthorizationService.AuthorizeActionAsync(..., "permit:issue")`. The HTTP `PermitsController` is the dashboard equivalent.

### 5.4 `PlatformIamController` — `[Route("api/v{version:apiVersion}/platform/iam")]` (Plane-C; every deployment — self-host owner = full)
`[PlatformPlane]` `[Authorize]` + Plane-C policy per action (policy name = `IamPermission.Key` verbatim, enforced by `PlatformIamAuthorizationHandler`, audited on SaaS). Not a channel route — no tenant resolution. Decided 2026-07-17: this is the FULL management surface the admin panel's IAM screen renders from.
| Verb | Path | Request | Response | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/roles` | — | `StatusResponseDto<List<IamRoleDto>>` | platform · `iam:manage` |
| GET | `/principals` | — | `StatusResponseDto<List<IamPrincipalSummaryDto>>` | platform · `iam:manage` |
| GET | `/principals/{principalId:guid}/permissions` | `?scopeChannelId=` | `StatusResponseDto<List<string>>` | platform · `iam:manage` |
| POST | `/principals` | `CreatePrincipalRequest` | `StatusResponseDto<IamPrincipalDto>` (service-account key returned ONCE) | platform · `iam:principal:create` |
| POST | `/principals/{principalId:guid}/deactivate` | `?reason=` | `StatusResponseDto<object>` | platform · `iam:manage` |
| POST | `/principals/{principalId:guid}/reactivate` | — | `StatusResponseDto<object>` | platform · `iam:manage` |
| POST | `/assignments` | `AssignIamRoleRequest` | `StatusResponseDto<IamRoleAssignmentDto>` | platform · `iam:manage` |
| DELETE | `/assignments/{assignmentId:guid}` | `?reason=` | `StatusResponseDto<object>` | platform · `iam:manage` |

Promote/demote wiring (decided 2026-07-17): creating an EMPLOYEE principal sets the backing `User.IsPlatformPrincipal = true` (the `admin` role claim mints on the next token refresh, ≤ the JWT expiry — no re-login); `deactivate` sets `IamPrincipal.IsActive = false` AND clears the employee's `User.IsPlatformPrincipal`; `reactivate` restores both. A principal cannot deactivate itself (`VALIDATION_FAILED`) — the lockout guard. Permission reads are manager-only (`iam:manage`; the earlier "(or self)" option is dropped — the screen is manager-facing). New DTOs: `IamRoleDto(Id, Name, Description, IsSystem, PermissionKeys)`, `IamPrincipalSummaryDto(Id, PrincipalType, UserId, Name, IsActive, ExpiresAt, ActiveAssignments: List<IamRoleAssignmentDto>)`, `AssignIamRoleRequest(PrincipalId, RoleId, ScopeChannelId?, ExpiresAt?, Reason?)`.

### 5.5 The privileged tenant routes moved to `PlatformAdminController`
The old plan to rewire `AdminController`'s `User.IsAdmin` gate is superseded: the privileged tenant/support/impersonation/limits/erasure surface is `PlatformAdminController` (`/api/v1/admin`, owned by `stream-admin.md` §3.2/§5), each route gated by `[Authorize(Policy = "<IamPermission.Key>")]`. Feature-flag administration is `FeatureFlagAdminController` (`platform-conventions.md` §5). `AdminController` keeps only the platform-bot and stats/health routes.

---

## 6. Pipeline actions

This subsystem ships **two** pipeline actions (the `!permit`/`!unpermit` flow as pipeline steps), in `NomNomzBot.Infrastructure/Identity/PipelineActions/`, implementing the **single live `ICommandAction`** (`NomNomzBot.Application.Abstractions.Pipeline`, `commands-pipelines.md` §3.13):

```csharp
public interface ICommandAction
{
    string ActionType { get; }                                   // the pipeline `type` string
    LocalizedText Category { get; }                              // palette group — a resource KEY (identity actions: "pipeline.category.identity")
    LocalizedText Description { get; }                           // builder description — a resource KEY, unique per action
    IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];   // typed config schema the step form renders
    bool ResolvesOwnTemplates => false;                          // true → the engine skips its template pass for this action
    Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action);
}
```

Config is read from the step's `ActionDefinition` (`action.GetString(...)`, `GetInt(...)`); there are no per-action config records. Actions are auto-discovered by the `AddImplementationsOf<ICommandAction>` scan — no manual DI line. Results are `ActionResult.Success(...)` / `ActionResult.Failure(...)`.

| Action class | `ActionType` | Config keys (`Fields`) | Behavior |
|---|---|---|---|
| `PermitAction` | `permit` | `target_variable`, `role_or_capability`, `duration_minutes` | Requires the **invoking user** (`ctx.TriggeredByUserId`) to hold `permit:issue` via `IRoleResolver.HasCapabilityAsync`, resolves the target user, then calls `IPermitService.GrantRoleAsync` or `GrantCapabilityAsync` (a token that names a `ManagementRole` is a role grant, anything else an action-key capability grant) with the invoker as grantor, so the no-escalation + `IsGrantableViaPermit` default-deny guardrails (§3.6) apply to the real caller. `duration_minutes` > 0 → `ExpiresAt`. Fail-closed: an unresolved invoker/target, a missing token, or a service failure returns `ActionResult.Failure`. |
| `UnpermitAction` | `unpermit` | `target_variable`, `role_or_capability` (optional) | Same invoker check, resolves the target, calls `IPermitService.RevokeAsync`. A blank `role_or_capability` revokes all active grants for the user. |

> Gate-2 for these actions is re-asserted **inside the action** (`PermitCommandSupport.AuthorizeInvokerAsync` → `HasCapabilityAsync("permit:issue")` on the invoking user), so they are safe when invoked from any pipeline, not only from the chat command whose own required level is also `permit:issue`.

---

## 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`. Lifetimes: **scoped** (per-request, DbContext-bound). Most of these are bound by the `I<X>Service` single-implementation convention scan (`AddServicesByConvention`); pipeline actions and seeders are discovered by their own scans.

```csharp
// Authorization — three planes + two gates (all scoped)
//   by convention scan (AddServicesByConvention): IChannelAccessService, IActionAuthorizationService,
//   IMembershipService, ICommunityStandingService, IPermitService, IPlatformIamService
services.AddScoped<IRoleResolver, RoleResolver>();                          // explicit (not an I<X>Service name)

// Pipeline actions — no manual line: AddImplementationsOf<ICommandAction> discovers PermitAction / UnpermitAction

// Seeders — no manual line: AddImplementationsOf<ISeeder> (scoped) discovers ActionDefinitionSeeder (Order 5)
// and IamCatalogSeeder (Order 6); SeedRunner orders them and runs them in one transaction.
```

**One `IPlatformIamService` on every profile.** `PlatformIamService` is the single implementation (§3.7). It reads the deployment mode from `DeploymentContext`: self-host = owner-is-full allow with no audit, SaaS = default-deny + `IamAuditLog` + `IamAccessEvaluatedEvent`. There is **no** separate self-host adapter and no DI branch on the deployment mode; controllers and `AdminController` carry no profile branching. **Seeding:** `ActionDefinitions`, `IamPermissions`, `IamRoles`, `IamRolePermissions` are `[GLOBAL, seed]`, written by the two seeders above (idempotent upsert by natural key; the catalogue is authoritative and re-syncs existing rows).

**Bootstrap (first platform super-admin):** decided **at login**, not at startup. `AuthService` calls the pure `AdminBootstrap.ShouldPromote(...)` after the Twitch identity resolves: a user is promoted when their Twitch id equals the configured **`App:InitialAdminTwitchId`** (any deployment), or — on **self-host only** — when they are the **first account to onboard** and no platform principal exists yet (SaaS never auto-promotes; its admins are pre-provisioned staff). Promotion sets `User.IsPlatformPrincipal = true` and `PlatformOwnerPrincipalMinter` creates the `Employee` `IamPrincipal` in the seeded `platform-super-admin` role, plus a `system-bootstrap` service-account principal that is attributed as the acting principal for bootstrap-time IAM writes (so nothing is attributed to `Guid.Empty`). It is idempotent (an existing principal is never re-promoted) and is the **only** principal not created via `IPlatformIamService.CreatePrincipalAsync` (which requires an existing acting principal with `iam:principal:create`) — it breaks the chicken-and-egg so every subsequent principal is provisioned through the audited service path.

---

## 7.1 Seed catalogue (canonical reference data)

These are the `[GLOBAL, seed]` rows the seeders (`ActionDefinitionSeeder`, `IamCatalogSeeder`) write (idempotent upsert by natural key) for `ActionDefinitions` (B.3), `IamPermissions` (C.1), `IamRoles` (C.2), and `IamRolePermissions` (C.3). Without them Gate-2 fails closed (403) on every gated route. Columns follow the schema: an `ActionDefinition` is `ActionKey` · `Plane` (`AuthPlane{Community,Management}`) · `DefaultLevel` · `FloorLevel` · `FloorTier` (`DangerTier{Critical,Tos,Low}`) · `IsGrantableViaPermit`. The tables below are **generated from the seeder source** (`ActionDefinitionSeeder.cs`, `IamCatalogSeeder.cs`), not hand-kept — regenerate them, do not edit by hand. Level values: `Everyone(0)`, `Subscriber(2)`, `Vip(4)`, `Artist(6)`, `Moderator(10)`, `LeadModerator(20)`, `Editor(30)`, `Broadcaster(40)`.

**Rule:** unless a row shows an explicit `Default X, Floor Y`, `DefaultLevel = FloorLevel`. `DefaultLevel` is the **out-of-the-box** required level — the action's Twitch base role — so a lower-standing viewer (e.g. a VIP or Sub) gets **nothing extra by default**. `FloorLevel` is the **lowest a broadcaster may set** via `ChannelActionOverride`: the override is clamped to `[FloorLevel, Broadcaster(40)]`, so a broadcaster may **raise** an action as high as Broadcaster **or lower** it as far as its floor — never below `FloorLevel`, and Critical-tier rows are not lowerable at all (one owner exception: `obs:control`, Default Editor, Floor Moderator, §0.3). A floor sits **below** the default only where abusing the action **cannot cause irreversible or serious harm** — non-destructive reads and reversible, non-destructive writes — so the broadcaster can *choose* to open them to a trusted VIP/Sub. Destructive, irreversible, Twitch-mutating, currency, or role/IAM actions keep `Floor = Default` at Moderator+ (or Broadcaster/Critical) and can never be lowered to VIP. **Moderator default for bot-internal tooling is intentional (commit 609ae0fc2).** Reversible, auditable, non-Twitch-mutating automation tooling (commands, pipelines, event responses, timers, widgets, code scripts, feature toggles, and similar) defaults to Moderator so a moderator can build and adjust the bot on the channel they moderate; a broadcaster may still raise any of them via `ChannelActionOverride`. The per-spec §5 controller tables are the **source** of these rows and must stay in sync — a §5 cell whose action key is absent here is a seed bug.

### ActionDefinitions — Management plane
`Plane = Management`; `DefaultLevel = FloorLevel`, `Tier = Low`, and `Grant = true` unless noted. A `Default X, Floor Y` cell marks a **broadcaster-lowerable** action: it defaults to `X` (its base role) but the broadcaster may lower the requirement as far as `Y`. (222 keys.)

| ActionKey | Floor | Tier | Grant |
|---|---|---|---|
| commands:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| commands:write | Moderator(10) | Low | true |
| commands:builtin:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| commands:builtin:write | Moderator(10) | Low | true |
| pipelines:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| pipelines:write | **Default Editor(30), Floor Moderator(10)** | Low | true |
| pipelines:validate | **Default Moderator(10), Floor Vip(4)** | Low | true |
| eventresponses:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| eventresponses:write | Moderator(10) | Low | true |
| chattriggers:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| chattriggers:write | Moderator(10) | Low | true |
| voicetriggers:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| voicetriggers:write | Moderator(10) | Low | true |
| chatpolls:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| chatpolls:write | **Default Moderator(10), Floor Vip(4)** | Low | true |
| timers:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| timers:write | Moderator(10) | Low | true |
| bundles:read | Moderator(10) | Low | true |
| bundles:export | Editor(30) | Low | true |
| bundles:import | Editor(30) | Low | true |
| bundles:publish | Broadcaster(40) | Low | true |
| sdk:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| roles:read | Moderator(10) | Low | true |
| roles:manage | Broadcaster(40) | Critical | false |
| permit:issue | **Default Broadcaster(40), Floor Editor(30)** | Low | true |
| code:script:author | **Default Editor(30), Floor Moderator(10)** | Critical | true |
| bot:manager:author | Broadcaster(40) | Critical | true |
| discord:connection:read | Moderator(10) | Low | false |
| discord:connection:write | Broadcaster(40) | Low | false |
| discord:config:read | Moderator(10) | Low | false |
| discord:config:write | LeadModerator(20) | Low | false |
| discord:role:read | Moderator(10) | Low | false |
| discord:role:write | LeadModerator(20) | Low | false |
| discord:optin:write | LeadModerator(20) | Low | false |
| discord:dispatch:read | Moderator(10) | Low | false |
| channelbot:connect | Broadcaster(40) | Low | false |
| channelbot:read | Broadcaster(40) | Low | true |
| channelbot:disconnect | Broadcaster(40) | Low | false |
| moderation:read | Moderator(10) | Low | true |
| moderation:queue:read | Moderator(10) | Low | true |
| moderation:queue:resolve | Moderator(10) | Low | true |
| moderation:action:read | Moderator(10) | Low | true |
| moderation:timeout | Moderator(10) | Low | true |
| moderation:ban | Moderator(10) | Low | true |
| moderation:unban | Moderator(10) | Low | true |
| moderation:delete_message | Moderator(10) | Low | true |
| moderation:warn | Moderator(10) | Low | true |
| moderation:note:write | Moderator(10) | Low | true |
| moderation:history:read | Moderator(10) | Low | true |
| moderation:history:write | Moderator(10) | Low | true |
| moderation:automod:read | Moderator(10) | Low | true |
| moderation:automod:write | LeadModerator(20) | Low | true |
| moderation:filter:read | Moderator(10) | Low | true |
| moderation:filter:write | LeadModerator(20) | Low | true |
| moderation:nuke | LeadModerator(20) | Critical | false |
| moderation:nuke:read | LeadModerator(20) | Low | true |
| moderation:sharedban:read | LeadModerator(20) | Low | true |
| moderation:sharedban:write | LeadModerator(20) | Critical | false |
| moderation:escalation:read | Moderator(10) | Low | true |
| moderation:escalation:write | LeadModerator(20) | Low | true |
| moderation:report:read | Moderator(10) | Low | true |
| moderation:report:triage | LeadModerator(20) | Low | true |
| moderation:evidence:build | Moderator(10) | Low | true |
| moderation:usercontext:read | Moderator(10) | Low | true |
| moderation:chat:settings:read | Moderator(10) | Low | true |
| moderation:chat:settings:write | Moderator(10) | Low | true |
| moderation:shieldmode:read | Moderator(10) | Low | true |
| moderation:shieldmode:write | LeadModerator(20) | Low | true |
| chat:announce | Moderator(10) | Low | true |
| chat:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| chat:send | Moderator(10) | Low | true |
| moderation:shoutout | Moderator(10) | Low | true |
| moderation:chatcolor:write | Editor(30) | Low | true |
| moderation:vip | Broadcaster(40) | Low | true |
| moderation:moderator:write | Broadcaster(40) | Critical | false |
| moderation:unbanrequest:read | Moderator(10) | Low | true |
| moderation:unbanrequest:resolve | LeadModerator(20) | Low | true |
| moderation:blocklist:write | LeadModerator(20) | Low | true |
| moderation:suspicioususer:write | LeadModerator(20) | Low | true |
| tts:config:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| tts:config:write | Moderator(10) | Low | true |
| tts:voice:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| tts:voice:test | Moderator(10) | Low | true |
| tts:uservoice:write | Moderator(10) | Low | true |
| tts:queue:review | Moderator(10) | Low | true |
| tts:playback:control | Moderator(10) | Low | true |
| eventsub:read | Moderator(10) | Low | true |
| eventsub:subscribe | Editor(30) | Low | true |
| eventsub:unsubscribe | Editor(30) | Low | true |
| twitch:diagnostics:read | Moderator(10) | Low | true |
| eventstore:journal:read | Broadcaster(40) | Low | true |
| eventstore:projection:read | Moderator(10) | Low | true |
| eventstore:projection:rebuild | Broadcaster(40) | Low | true |
| eventstore:replay:write | Broadcaster(40) | Low | true |
| eventstore:replay:republish | Broadcaster(40) | Low | true |
| eventstore:export | Broadcaster(40) | Low | false |
| eventstore:import | Broadcaster(40) | Critical | false |
| eventstore:import:legacy | Broadcaster(40) | Critical | false |
| music:config:write | Editor(30) | Low | true |
| music:config:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| music:queue:moderate | Moderator(10) | Low | true |
| music:token:read | Broadcaster(40) | Low | true |
| music:token:rotate | Broadcaster(40) | Critical | false |
| music:remote:control | Moderator(10) | Low | true |
| music:library:write | Moderator(10) | Low | true |
| music:control:write | Moderator(10) | Critical | false |
| stream:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| stream:preset:write | Editor(30) | Low | true |
| stream:schedule:write | Editor(30) | Low | true |
| channel:title:write | Editor(30) | Low | true |
| channel:game:write | Editor(30) | Low | true |
| channel:tags:write | Editor(30) | Low | true |
| channel:ccl:write | Editor(30) | Low | true |
| channel:language:write | Editor(30) | Low | true |
| channel:brandedcontent:write | Editor(30) | Low | true |
| channel:extensions:write | Editor(30) | Low | true |
| chat:whisper:send | Editor(30) | Low | true |
| live-ops:polls:read | Moderator(10) | Low | true |
| live-ops:polls:write | Moderator(10) | Low | true |
| live-ops:predictions:read | Moderator(10) | Low | true |
| live-ops:predictions:write | Editor(30) | Low | true |
| live-ops:raids:read | Moderator(10) | Low | true |
| live-ops:raids:write | Editor(30) | Low | true |
| live-ops:ads:read | Moderator(10) | Low | true |
| live-ops:ads:write | Editor(30) | Low | true |
| live-ops:schedule:read | Moderator(10) | Low | true |
| live-ops:schedule:write | Editor(30) | Low | true |
| live-ops:marker:create | Moderator(10) | Low | true |
| live-ops:clips:write | Moderator(10) | Low | true |
| automation:tokens:read | Editor(30) | Low | true |
| automation:tokens:write | Broadcaster(40) | Critical | false |
| obs:config:read | Broadcaster(40) | Low | true |
| obs:config:write | Broadcaster(40) | Critical | false |
| obs:scene:read | Moderator(10) | Low | true |
| obs:control | **Default Editor(30), Floor Moderator(10)** | Critical | true |
| obs:control:broadcast | Broadcaster(40) | Critical | true |
| vts:config:read | Moderator(10) | Low | true |
| vts:config:write | Broadcaster(40) | Low | true |
| vts:control | Moderator(10) | Low | true |
| webhooks:inbound:read | Moderator(10) | Low | true |
| webhooks:inbound:write | Editor(30) | Low | true |
| webhooks:outbound:read | Moderator(10) | Low | true |
| webhooks:outbound:write | Editor(30) | Low | true |
| widget:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| widget:write | **Default Editor(30), Floor Moderator(10)** | Low | true |
| widget:compile | **Default Editor(30), Floor Moderator(10)** | Low | true |
| widget:version:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| widget:rollback | **Default Editor(30), Floor Moderator(10)** | Low | true |
| widget:install | **Default Editor(30), Floor Moderator(10)** | Low | true |
| integration:read | Moderator(10) | Low | true |
| integration:write | Editor(30) | Low | true |
| community:read | Moderator(10) | Low | true |
| community:trust:write | Moderator(10) | Low | true |
| dashboard:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| notifications:dismiss | Moderator(10) | Low | true |
| trust:policy:read | Moderator(10) | Low | true |
| trust:policy:manage | Broadcaster(40) | Low | true |
| moderation:automod:twitch:read | Moderator(10) | Low | true |
| moderation:automod:twitch:manage | Broadcaster(40) | Low | true |
| spam:policy:read | Moderator(10) | Low | true |
| spam:policy:manage | Broadcaster(40) | Low | true |
| spam:detections:read | Moderator(10) | Low | true |
| spam:detections:manage | Moderator(10) | Low | true |
| dashboard:replay | Moderator(10) | Low | true |
| setup:write | Broadcaster(40) | Low | false |
| feature:read | Moderator(10) | Low | true |
| feature:write | Moderator(10) | Low | true |
| analytics:read | Moderator(10) | Low | true |
| analytics:viewer:read | Moderator(10) | Low | true |
| economy:config:read | Moderator(10) | Low | true |
| economy:config:write | Editor(30) | Low | true |
| economy:earning-rules:read | Moderator(10) | Low | true |
| economy:earning-rules:write | Editor(30) | Low | true |
| economy:earning-rules:delete | Editor(30) | Low | true |
| economy:accounts:read | Moderator(10) | Low | true |
| economy:games:write | Broadcaster(40) | Low | true |
| games:session:read | Moderator(10) | Low | true |
| games:session:start | Moderator(10) | Low | true |
| games:session:cancel | Moderator(10) | Low | true |
| economy:catalog:create | Editor(30) | Low | true |
| economy:catalog:update | Editor(30) | Low | true |
| economy:catalog:delete | Editor(30) | Low | true |
| economy:catalog:refund | LeadModerator(20) | Low | true |
| economy:catalog:purchases:read | Moderator(10) | Low | true |
| economy:account:freeze | Moderator(10) | Low | true |
| economy:account:adjust | Moderator(10) | Low | true |
| economy:ledger:read | Moderator(10) | Low | true |
| economy:leaderboards:config:read | Moderator(10) | Low | true |
| economy:leaderboards:config:write | Editor(30) | Low | true |
| economy:leaderboards:config:delete | Editor(30) | Low | true |
| economy:jars:update | Editor(30) | Low | true |
| economy:jars:delete | Editor(30) | Low | true |
| billing:read | Broadcaster(40) | Low | true |
| billing:manage | Broadcaster(40) | Low | true |
| federation:optin:read | LeadModerator(20) | Low | true |
| federation:optin:write | LeadModerator(20) | Low | true |
| federation:optin:delete | LeadModerator(20) | Low | true |
| reward:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| reward:manage | Broadcaster(40) | Low | true |
| reward:sync | Broadcaster(40) | Low | true |
| reward:redemption:read | Moderator(10) | Low | true |
| reward:redemption:fulfill | Moderator(10) | Low | true |
| reward:redemption:refund | Moderator(10) | Low | true |
| quotes:read | Vip(4) | Low | true |
| quotes:write | Vip(4) | Low | true |
| quotes:delete | Moderator(10) | Low | true |
| picklists:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| picklists:write | **Default Moderator(10), Floor Vip(4)** | Low | true |
| picklists:delete | Moderator(10) | Low | true |
| giveaways:read | Moderator(10) | Low | true |
| giveaways:write | Moderator(10) | Low | true |
| giveaways:codes:write | Broadcaster(40) | Low | true |
| customdata:read | Moderator(10) | Low | true |
| customdata:write | Moderator(10) | Low | true |
| viewerdata:read | Moderator(10) | Low | true |
| viewerdata:write | Moderator(10) | Low | true |
| engagement:read | Moderator(10) | Low | true |
| engagement:write | Moderator(10) | Low | true |
| media:read | Moderator(10) | Low | true |
| media:moderate | Moderator(10) | Low | true |
| media:write | Moderator(10) | Low | true |
| supporters:read | Moderator(10) | Low | true |
| supporters:config:write | Broadcaster(40) | Critical | false |
| sounds:read | **Default Moderator(10), Floor Vip(4)** | Low | true |
| sounds:write | Moderator(10) | Low | true |

### ActionDefinitions — Community plane
`Plane = Community`; `Default = Floor = Everyone(0)`, `Tier = Low`, `Grant = true` unless noted (`economy:account:read` floors at Moderator: a participant reads their own wallet via the self-bound `/accounts/me`, so the keyed route is a Moderator action). (25 keys.)

| ActionKey | Floor | Tier | Grant |
|---|---|---|---|
| music:request:submit | Everyone(0) | Low | true |
| moderation:report:file | Everyone(0) | Low | true |
| economy:catalog:read | Everyone(0) | Low | true |
| economy:catalog:purchase | Everyone(0) | Low | true |
| economy:games:read | Everyone(0) | Low | true |
| economy:games:play | Everyone(0) | Low | true |
| economy:games:history:read | Everyone(0) | Low | true |
| economy:jars:read | Everyone(0) | Low | true |
| economy:jars:create | Everyone(0) | Low | true |
| economy:jars:membership:accept | Everyone(0) | Low | true |
| economy:jars:membership:revoke | Everyone(0) | Low | true |
| economy:jars:invite | Everyone(0) | Low | true |
| economy:jars:contribute | Everyone(0) | Low | true |
| economy:jars:withdraw | Everyone(0) | Low | true |
| economy:jars:history:read | Everyone(0) | Low | true |
| economy:leaderboards:read | Everyone(0) | Low | true |
| economy:leaderboards:opt-in | Everyone(0) | Low | true |
| economy:leaderboards:opt-out | Everyone(0) | Low | true |
| economy:account:read | Moderator(10) | Low | true |
| economy:consent:read | Everyone(0) | Low | true |
| economy:consent:write | Everyone(0) | Low | true |
| economy:consent:revoke | Everyone(0) | Low | true |
| economy:transfer:write | Everyone(0) | Low | true |
| economy:earning | Everyone(0) | Low | true |
| pronouns:self:write | Everyone(0) | Low | true |

### IamPermissions (C.1)
Plane-C platform keys; `Category` is `IamCategory{Tenant,Billing,Audit,Iam,FeatureFlag,Content}`. (27 keys.)

| Key | Category | IsSensitive |
|---|---|---|
| tenant:read | Tenant | false |
| tenant:access | Tenant | true |
| tenant:suspend | Tenant | true |
| iam:manage | Iam | true |
| iam:principal:create | Iam | true |
| audit:read | Audit | false |
| featureflag:write | FeatureFlag | true |
| billing:read | Billing | false |
| billing:write | Billing | true |
| billing:refund | Billing | true |
| platform:analytics:read | Tenant | false |
| compliance:erasure | Tenant | true |
| gallery:review | Iam | true |
| system:ipc:manage | FeatureFlag | true |
| user:impersonate | Iam | true |
| content:read | Content | false |
| content:author | Content | true |
| content:publish | Content | true |
| content:publish:force | Content | true |
| tenant:quota:manage | Tenant | true |
| tenant:remigrate | Tenant | true |
| tenant:erase | Tenant | true |
| user:support:view | Iam | true |
| trust-safety:review | Tenant | true |
| network:block:manage | Tenant | true |
| platform:bot:manage | Iam | true |
| platform:defaults:manage | Content | true |

The old name `iam:audit:read` collapses to `audit:read` — a single key, not two.

### IamRoles (C.2, all `IsSystem = true`) + IamRolePermissions (C.3)
Least-privilege bundles; each row seeds the `IamRole` and its `IamRolePermission` join rows.

| Role | Bundled permission keys |
|---|---|
| platform-super-admin | tenant:read, tenant:access, tenant:suspend, iam:manage, iam:principal:create, audit:read, featureflag:write, billing:read, billing:write, billing:refund, platform:analytics:read, compliance:erasure, gallery:review, system:ipc:manage, user:impersonate, content:read, content:author, content:publish, content:publish:force, tenant:quota:manage, tenant:remigrate, tenant:erase, user:support:view, trust-safety:review, platform:defaults:manage |
| platform-content-author | content:read, content:author, content:publish |
| platform-support | tenant:read, tenant:access, audit:read, platform:analytics:read, user:support:view |
| platform-trust-safety | tenant:read, tenant:suspend, tenant:access, audit:read, gallery:review, compliance:erasure, trust-safety:review |
| platform-network-block | network:block:manage |
| platform-bot-admin | platform:bot:manage |
| platform-billing | billing:read, billing:write, billing:refund |
| platform-iam-admin | iam:manage, iam:principal:create, audit:read |
| platform-analyst | tenant:read, platform:analytics:read |

`platform-super-admin` is the role the §7 bootstrap principal is assigned. It is **not** "all keys": `network:block:manage` and `platform:bot:manage` are deliberately excluded and each has its own narrow role (`platform-network-block`, `platform-bot-admin`), so a dangerous capability reaches a NAMED operator, never an entire team. `user:impersonate` is in `platform-super-admin` only — deliberately not bundled into `platform-support`. Every other principal is provisioned via `IPlatformIamService.CreatePrincipalAsync` and assigned one of these system roles (or a custom role).

---

## 8. Dependencies (from the stack doc)

| Use | Package / API | Party |
|---|---|---|
| ORM, named query filters (soft-delete + tenant), `[VC:enum]`/`[VC:JSON]` converters | `Microsoft.EntityFrameworkCore` 10.0.9 (+ Sqlite/Npgsql via profile adapter) | 2nd / 3rd (Npgsql) |
| App JSON for `[VC:enum]`/`[VC:JSON]` columns + config DTOs | **Newtonsoft.Json** (per CLAUDE.md app-JSON rule) | — |
| Inbound request validation (`SetActionLevelRequest`, etc.) | in-box `.NET 10 AddValidation()` source generator | 1st |
| HTTP host, versioning, problem details, rate-limit | `Microsoft.AspNetCore.*` in-box + `Asp.Versioning.Mvc` 10.0.0 | 2nd |
| Auth (JWT resource-server → caller `userId`/principal) | `Microsoft.AspNetCore.Authentication.JwtBearer` + `Microsoft.IdentityModel.JsonWebTokens` 8.19.1 | 2nd |
| `IamPrincipal.EmailCipher` / `IamAuditLog.SourceIpCipher` (read; encrypt via vault) | in-box `System.Security.Cryptography` (AesGcm) behind the token-vault service; KEK via profile adapter (local-AES / Azure Key Vault) | 1st / 2nd |
| Domain events | in-box `IEventBus` (no MediatR) | 1st |
| `PermitGrant` expiry sweep | in-box `BackgroundService` + `PeriodicTimer`; SaaS multi-node guarded by `IRunOnceGuard` | 1st |
| `IamAuditLog`/`ModerationAuditLog` append-only `bigint` PK monotonic ordering | global identity (NOT `TenantSequences` — these are global tables, not tenant-scoped) | — |

**No new third-party dependency** is introduced by this subsystem.

---

## 9. Decisions (resolved)

1. **`PermissionLevel` is the one 8-rung unified ladder** (no parallel `AuthLevel`), the single style `ChatMessageHandler` uses. The enum and its `ToLevelValue` extension are described in §1.1; the resolver maps against this one ladder.
2. **Self-host Plane-C collapses to owner = full inside the one `PlatformIamService`** (allow, no audit), per the model doc's "Self-hosted: N/A — Plane-C collapses to owner = full." There is a single implementation on every profile (§3.7, §7) that reads the deployment mode from `DeploymentContext`, so controllers and `AdminController` carry no profile branching and no adapter swap exists.

---

<!-- merged-from: design/spec/federation-oidc.md | last change 2026-09-30 -->

# Federation + OIDC — Interface Specification

**Status:** Implementable. Code from this directly.
**As-built (2026-09-30):** built — the peer directory service + `FederationController` peer routes, the per-message signer (`rsa-sha256`) + its config-backed signing key provider, the per-channel opt-in service + `ChannelFederationController`, the inbound translator + handler registry, and the transport-independent **inbound gateway** (`IFederationInboundGateway`, §3.5). **Not built:** `IFederationHandshakeService` (§3.2), `IRemoteEventBus` outbound/subscribe legs and both transport adapters (§3.5), the `/federation/handshake`, `/federation/inbound` and `/.well-known/federation-descriptor` routes (§5), the OpenIddict issuer, the OIDC client scheme registrar and the outbound dispatcher (§7). Unbuilt parts stay as the target design.
**Subsystem:** NomNomzBot as OIDC issuer + client (OpenIddict, feature-gated), cross-instance trust directory, mTLS + JWKS-signed tokens + per-message signatures, remote event-bus adapter (inbound/outbound queue). **AuthN federates; AuthZ stays local.**

## Grounding & locked decisions (binding)

- **AuthN federates, AuthZ stays local.** A peer instance can *authenticate* a subject (signed token / SSO) and *propagate signed events* (bans, trust, savings), but **every authorization decision is made locally** by this instance's permission resolver (Plane A/B ladders, `!permit` grants, floors). A federated event never carries an authorization verdict — it carries a *claim* (this subject did X on peer P), and the local channel's opt-in + standing decides whether to act. No remote principal is ever a rung on the local management/community ladder.
- **OIDC issuer is FEATURE-GATED.** Stand up the OpenIddict authorize/token/JWKS surface **only** when `federation` or `multi_user_sso` feature flags are enabled. Basic single-user self-host stays JWT-only resource-server: no issuer, no `/connect/*` endpoints. The DI issuer branch is not registered unless the gate is on.
- **Asymmetric signing is a hard prerequisite (dependency).** Token issuance on RS256/ES256 with a published JWKS (as built, the repo's token code uses `JwtSecurityTokenHandler` from `System.IdentityModel.Tokens.Jwt`; see §8) is a dependency of federation: federation MUST NOT start before it is in place. HS256 is unfederatable. The JWKS this subsystem publishes/consumes is the issuer's RS256/ES256 key set.
- **Peer event signatures use `rsa-sha256`** (stack doc, Auth decision) — in-box `System.Security.Cryptography.RSA`, **zero third-party crypto**. `FederationPeerKeys.Algorithm` allows `ed25519` for forward-compat, but this instance signs and verifies with `rsa-sha256` only (no NSec/BouncyCastle). mTLS transport uses native Kestrel/`HttpClient` client certificates.
- **Federation tables are GLOBAL** (schema §1.2): `FederationPeers`, `FederationPeerKeys` carry **no** `BroadcasterId` and do **not** implement `ITenantScoped`. `ChannelFederationOptIns` **is** tenant-scoped (per-channel opt-in). Cross-instance propagation rows are guarded by the `ChannelFederationOptIns` + `FederationPeers.TrustState` predicate, never single-tenant RLS.
- **Default-deny / opt-in** (memory: opt-in/default-deny): a peer is `pending` until explicitly trusted; a channel shares/accepts nothing until a `ChannelFederationOptIns` row enables it. Opt-in changes are gated at `LeadModerator` (the seeded `federation:optin:*` floor); trust changes are platform-IAM (`iam:manage`).
- **`BroadcasterId` is `Guid`** (schema §1.1, ITenantScoped widened `string`→`Guid`). All new federation types use `Guid` for tenant + FK keys. Surrogate PKs are `Guid.CreateVersion7()`. Twitch/peer external ids are indexed `string` attribute columns.
- **Crypto-shred reuse:** federation never introduces a new secret store. Peer PII in propagated events follows the existing `EventJournal` + `EventSubjectKeys` + `CryptoKey` crypto-shred path (schema O.1/O.1a/Q.1). Inbound peer events are recorded in the **same** `EventJournal` with `Source=federation` — the locked `EventJournal.Source` enum (O.1) is extended to include `federation`, so this is a first-class enum member, not an out-of-band value.

---

## 1. Entities (locked-schema tables this subsystem owns)

Defined authoritatively in `2026-06-16-database-schema.md`. This subsystem **owns** the Domain-D federation tables and the federation-relevant columns of `ModerationActions`; it **reads** the global IAM/EventJournal/CryptoKey tables. Do not redefine — reference.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| `FederationPeers` | D.1 | GLOBAL, soft-delete | `Id guid PK`; `InstanceId string(36) Unique`; `DisplayName string(100)?`; `BaseUrl string(2048)?`; `DeploymentMode string(20)` [VC:enum `saas`\|`self_host_lite`\|`self_host_full`]; `TrustState string(20) Index` [VC:enum `pending`\|`trusted`\|`revoked`\|`blocked`]; `FirstSeenAt timestamp`; `LastHandshakeAt timestamp?`; `CreatedAt/UpdatedAt/DeletedAt` |
| `FederationPeerKeys` | D.2 | GLOBAL | `Id guid PK`; `PeerId guid FK→FederationPeers Index`; `PublicKey text` (PEM/base64); `Algorithm string(30)` (`ed25519`\|`rsa-sha256`); `KeyId string(64) Index`; `ValidFrom timestamp`; `ValidTo timestamp?`; `IsActive bool Index`; `CreatedAt/UpdatedAt`. **Unique** `(PeerId, KeyId)` |
| `ChannelFederationOptIns` | D.3 | tenant (`ITenantScoped`), soft-delete | `Id guid PK`; `BroadcasterId guid FK→Channels Index`; `PeerId guid FK→FederationPeers Null Index` (null = any trusted peer); `OptInType string(30) Index` [VC:enum `shared_chat_bans`\|`shared_ban_list`\|`shared_trust_list`\|`shared_savings`]; `Direction string(10)` [VC:enum `accept`\|`share`\|`both`]; `IsEnabled bool Index`; `EnabledByUserId guid FK→Users Null`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, PeerId, OptInType)` |

**Read-only dependencies (owned by other subsystems, consumed here):**

| Table | Schema ref | Why this subsystem reads/writes it |
|---|---|---|
| `EventJournal` | O.1 | Inbound peer events are appended here with `Source=federation` (a member of the O.1 `Source` enum, which is extended to add `federation`); outbound events are read from here. `StreamPosition` via `TenantSequences`. |
| `EventSubjectKeys` | O.1a | Per-subject DEK link for multi-subject propagated events (raid, gift). |
| `CryptoKey` | Q.1 | DEKs encrypting peer-PII payload slices; crypto-shred linchpin. Not created by federation; reused. |
| `ModerationActions` | J.2 | **Written** when an inbound cross-instance federated ban is applied locally: `Origin=federation` (explicitly distinct from `Origin=shared_chat`, which denotes a Twitch-native shared-chat session ban), `OriginChannelId` set. Owned by the moderation subsystem; this subsystem only constructs the federation-origin action via that subsystem's service (`ISharedBanService.ApplyInboundSharedBanAsync`). |
| `EventJournal` (dedupe) | O.1 | **The inbound dedupe key is `EventJournal.EventId`** — the journal is unique on it, so a re-delivered envelope's `EventId` already being journaled IS the `replay` rejection (gate 4, §3.5). No `IdempotencyKey` row is written for inbound federation. |
| `FeatureFlag` / `FeatureFlagOverride` | P.13 | `federation`, `multi_user_sso` gates that decide whether the issuer + bus adapters are stood up. |
| `DeploymentProfile` | P.12 | `Mode`, `TokenVault`, `InstanceId` — drives the issuer/bus DI branch and this instance's own `InstanceId`. |

> **No new tables.** Every persistence need is met by the locked schema. Inbound/outbound queue durability rides on `EventJournal` + `ProjectionCheckpoint` (O.3, projection name `federation.outbound`), not a bespoke queue table.

---

## 2. Domain events

All inherit the canonical `DomainEventBase` (`NomNomzBot.Domain.Events`, platform-conventions §2.0 — provides `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt`), live in `NomNomzBot.Domain/Events/Federation/`, and are `sealed record`. Events do **not** redeclare `EventId`/`BroadcasterId`/`OccurredAt`; the publisher sets the inherited `BroadcasterId` to the affected local channel (`Guid.Empty` for directory-level events with no single tenant). Federation peer identity and any *referenced* channel/journal ids ride as **explicit `Guid` fields** on each record (e.g. `PeerId`, `JournalEventId`), distinct from the inherited base members.

```csharp
namespace NomNomzBot.Domain.Events.Federation;

/// Raised after a peer transitions to TrustState=trusted (handshake accepted). Drives bus subscription + JWKS prefetch.
public sealed record FederationPeerTrustedEvent : DomainEventBase
{
    public required Guid PeerId { get; init; }
    public required string InstanceId { get; init; }
    public required string DeploymentMode { get; init; }
    public string? BaseUrl { get; init; }
}

/// Raised after a peer is revoked or blocked. Drives bus unsubscription + key deactivation.
public sealed record FederationPeerRevokedEvent : DomainEventBase
{
    public required Guid PeerId { get; init; }
    public required string InstanceId { get; init; }
    public required string Reason { get; init; }      // "manual" | "key_compromise" | "blocklist"
    public required bool Blocked { get; init; }        // true => TrustState=blocked, false => revoked
}

/// Raised when a channel enables/disables a federation opt-in. Drives outbound-share eligibility + inbound-accept filter.
public sealed record ChannelFederationOptInChangedEvent : DomainEventBase
{
    public required Guid OptInBroadcasterId { get; init; }
    public Guid? PeerId { get; init; }                 // null = any trusted peer
    public required string OptInType { get; init; }    // shared_chat_bans | shared_ban_list | shared_trust_list | shared_savings
    public required string Direction { get; init; }    // accept | share | both
    public required bool IsEnabled { get; init; }
}

/// Raised after an inbound peer event passes signature + trust + opt-in + idempotency and is appended to EventJournal.
/// AuthZ note: this is a *claim*, not a verdict — local handlers decide whether to act.
public sealed record FederatedEventReceivedEvent : DomainEventBase
{
    public required Guid PeerId { get; init; }
    public required Guid JournalEventId { get; init; }   // EventJournal.EventId of the appended row (NOT this event's own inherited EventId)
    public required string FederatedEventType { get; init; } // e.g. "moderation.ban.shared"
    public Guid? TargetBroadcasterId { get; init; }      // local channel the claim targets (null = directory-level)
    public required long StreamPosition { get; init; }
}

/// Raised after an outbound event is signed and accepted by the transport for delivery to a peer.
public sealed record FederatedEventDispatchedEvent : DomainEventBase
{
    public required Guid PeerId { get; init; }
    public required Guid JournalEventId { get; init; }   // EventJournal.EventId of the dispatched row (NOT this event's own inherited EventId)
    public required string FederatedEventType { get; init; }
    public required string KeyId { get; init; }          // signing key version used
}

/// Raised when an inbound peer event is rejected (bad signature, untrusted peer, no opt-in, replay). Audit + alerting.
public sealed record FederatedEventRejectedEvent : DomainEventBase
{
    public Guid? PeerId { get; init; }                   // null if peer unknown
    public required string Reason { get; init; }         // "signature_invalid" | "algorithm_unsupported" | "peer_untrusted" | "no_opt_in" | "replay" | "schema_invalid" | "key_unknown"
    public required string FederatedEventType { get; init; }
    public string? PeerInstanceId { get; init; }
}
```

---

## 3. Service interfaces

All interfaces live in `NomNomzBot.Application.Contracts.Federation` (as built; the `NomNomzBot.Application.Services.Federation` namespace shown in the blocks below is the original design), async-all-the-way, return `Result`/`Result<T>` (`NomNomzBot.Application.Common.Models`). `PagedList<T>`/`PaginationParams` are the existing `Common.Models` types. Implementations in `NomNomzBot.Infrastructure/Federation/`. Repositories/`IUnitOfWork` only — no raw `DbContext`.

### 3.1 `IFederationPeerService` — trust directory CRUD + lifecycle

```csharp
namespace NomNomzBot.Application.Services.Federation;

public interface IFederationPeerService
{
    // Lists peers in the global directory (paged, optional TrustState filter). No tenant scope (global table).
    Task<Result<PagedList<FederationPeerDto>>> ListPeersAsync(
        PaginationParams pagination,
        string? trustStateFilter,
        CancellationToken cancellationToken = default);

    // Returns one peer with its active keys. Failure if not found.
    Task<Result<FederationPeerDto>> GetPeerAsync(
        Guid peerId,
        CancellationToken cancellationToken = default);

    // Registers a peer from a handshake/manual entry as TrustState=pending. Persists FederationPeers row + initial
    // FederationPeerKeys; emits no trust event (pending is not trusted). Idempotent on InstanceId (returns existing).
    Task<Result<FederationPeerDto>> RegisterPeerAsync(
        RegisterFederationPeerRequest request,
        CancellationToken cancellationToken = default);

    // Promotes a pending peer to TrustState=trusted; sets LastHandshakeAt; emits FederationPeerTrustedEvent.
    // Side effect: downstream bus adapter subscribes; JWKS is prefetched. No-op-success if already trusted.
    Task<Result<FederationPeerDto>> TrustPeerAsync(
        Guid peerId,
        Guid actingUserId,
        CancellationToken cancellationToken = default);

    // Sets TrustState=revoked (reversible) or blocked (terminal); deactivates the peer's keys; emits
    // FederationPeerRevokedEvent. Side effect: bus adapter unsubscribes; in-flight inbound from this peer is dropped.
    Task<Result> RevokePeerAsync(
        Guid peerId,
        RevokeFederationPeerRequest request,
        Guid actingUserId,
        CancellationToken cancellationToken = default);

    // Adds a rotated public key (new KeyId) for a trusted peer; older key kept active until ValidTo. Unique (PeerId, KeyId).
    Task<Result<FederationPeerKeyDto>> AddPeerKeyAsync(
        Guid peerId,
        AddFederationPeerKeyRequest request,
        CancellationToken cancellationToken = default);

    // Marks a peer key IsActive=false (rotation retire / compromise). Verification of new inbound events stops using it.
    Task<Result> DeactivatePeerKeyAsync(
        Guid peerId,
        string keyId,
        CancellationToken cancellationToken = default);
}
```

### 3.2 `IFederationHandshakeService` — mTLS handshake + this-instance identity

> **Not built.** No handshake service, descriptor DTO or handshake route exists yet. Target design.

```csharp
namespace NomNomzBot.Application.Services.Federation;

public interface IFederationHandshakeService
{
    // Returns this instance's public federation descriptor (InstanceId, DeploymentMode, signing JWKS URL,
    // current rsa-sha256 public key + KeyId, BaseUrl). Served at the handshake endpoint; no secret material.
    Task<Result<FederationInstanceDescriptorDto>> GetLocalDescriptorAsync(
        CancellationToken cancellationToken = default);

    // Processes an inbound handshake from a peer presenting a valid client certificate (mTLS, validated by Kestrel
    // before this is called). Upserts the peer as pending with its descriptor + key; records the cert thumbprint.
    // Returns the local descriptor for the peer to store. Does NOT trust the peer (trust is a separate manual step).
    Task<Result<FederationInstanceDescriptorDto>> AcceptHandshakeAsync(
        FederationHandshakeRequest request,
        string clientCertThumbprint,
        CancellationToken cancellationToken = default);

    // Initiates an outbound handshake to a peer BaseUrl over mTLS (our client cert). Exchanges descriptors,
    // persists the peer as pending, prefetches the peer JWKS. Returns the peer descriptor.
    Task<Result<FederationInstanceDescriptorDto>> InitiateHandshakeAsync(
        string peerBaseUrl,
        CancellationToken cancellationToken = default);
}
```

### 3.3 `IFederationEventSigner` — per-message signature (rsa-sha256, in-box crypto)

```csharp
namespace NomNomzBot.Application.Services.Federation;

public interface IFederationEventSigner
{
    // Produces a detached rsa-sha256 signature over the canonical (sorted-key, UTF-8) JSON of the envelope payload,
    // using this instance's active private signing key. Returns the signature (base64) + the KeyId used.
    Task<Result<FederationSignature>> SignAsync(
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default);

    // Verifies a peer envelope's signature against the peer's active FederationPeerKeys (matched by KeyId).
    // Fails closed: unknown KeyId, inactive/expired key, or algorithm mismatch => failure. No DB write.
    Task<Result> VerifyAsync(
        Guid peerId,
        FederationEventEnvelope envelope,
        FederationSignature signature,
        CancellationToken cancellationToken = default);
}

// Value record (NomNomzBot.Application.Contracts.Federation), not a DB row.
public sealed record FederationSignature(string KeyId, string Algorithm, string SignatureBase64);

// As built: supplies this instance's active rsa-sha256 signing key (the issuer's RS256 private key material).
// Config-backed (a stateless IConfiguration reader, singleton) until the OIDC issuer key vault lands.
public interface IFederationSigningKeyProvider
{
    Result<FederationSigningKey> GetActiveSigningKey();   // failure when no key is configured
}

public sealed record FederationSigningKey(string KeyId, string PrivateKeyPem);
```

**Algorithm rule (`ed25519` forward-compat, fully decided).** This instance signs **and** verifies `rsa-sha256` only. A `FederationPeerKeys.Algorithm=ed25519` key MAY be *stored* (the column allows it for forward-compat) but is **not verifiable by this version**: `VerifyAsync` fails closed whenever the presented `FederationSignature.Algorithm` — or the matched key's `Algorithm` — is anything but `rsa-sha256` (surfaces as `FederatedEventRejectedEvent` reason `algorithm_unsupported`, distinct from a real `signature_invalid`). Because a peer whose only keys are `ed25519` produces signatures this version cannot check, **`TrustPeerAsync` requires the peer to hold at least one active `rsa-sha256` key** and fails with a clear error otherwise — a peer cannot be promoted to `trusted` until a usable `rsa-sha256` key is registered (`AddPeerKeyAsync`). Storing an `ed25519` key never widens what is accepted at verify time; it only pre-positions material for a future Ed25519-capable build.

### 3.4 `IFederationOptInService` — per-channel opt-in (tenant-scoped)

```csharp
namespace NomNomzBot.Application.Contracts.Federation;

public interface IFederationOptInService
{
    // Lists this channel's opt-ins (tenant-scoped). broadcasterId resolved from the authenticated principal upstream.
    Task<Result<IReadOnlyList<ChannelFederationOptInDto>>> ListAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default);

    // Upserts one (BroadcasterId, PeerId, OptInType) opt-in (default-deny: creating one is the explicit allow).
    // Persists the row; emits ChannelFederationOptInChangedEvent. Caller must hold >= LeadModerator (Gate-2 `federation:optin:write`, enforced in the controller).
    Task<Result<ChannelFederationOptInDto>> UpsertAsync(
        Guid broadcasterId,
        UpsertChannelFederationOptInRequest request,
        Guid actingUserId,
        CancellationToken cancellationToken = default);

    // Disables (IsEnabled=false, soft-delete) one opt-in; emits ChannelFederationOptInChangedEvent(IsEnabled=false).
    Task<Result> DisableAsync(
        Guid broadcasterId,
        Guid optInId,
        Guid actingUserId,
        CancellationToken cancellationToken = default);

    // Pure predicate used by the bus adapters: does this channel currently accept/share this OptInType with this peer?
    // Honors PeerId-null ("any trusted") + Direction (accept/share/both) + peer TrustState=trusted. No side effects.
    Task<Result<bool>> IsActionPermittedAsync(
        Guid broadcasterId,
        Guid peerId,
        string optInType,
        string direction,   // a FederationDirection constant: "accept" | "share" | "both" (NomNomzBot.Domain.Federation.Enums)
        CancellationToken cancellationToken = default);

    // Every local channel that accepts `optInType` from this peer — an enabled accept|both opt-in matching
    // (peerId OR any-trusted) — for the inbound broadcast fan-out (§3.7). Returns an EMPTY list (never a failure)
    // when the peer is untrusted or no channel opted in. No writes.
    Task<Result<IReadOnlyList<Guid>>> ListAcceptingBroadcasterIdsAsync(
        Guid peerId,
        string optInType,
        CancellationToken cancellationToken = default);
}
```

`FederationDirection` is a static class of string constants (`Accept`, `Share`, `Both`) in `NomNomzBot.Domain/Federation/Enums/FederationEnums.cs`, not an enum: the direction is a `string` end to end, matching the `ChannelFederationOptIns.Direction` column.

### 3.5 `IFederationInboundGateway` (inbound seam) + `IRemoteEventBus` (outbound/subscribe legs)

The remote bus is the cross-instance leg layered **beside** the existing in-process `IEventBus` — it does not replace it. It is split into two seams:

- **Inbound — `IFederationInboundGateway` (BUILT).** Inbound is always controller-driven (the mTLS `/federation/inbound` endpoint), so it is transport-independent and lives in its own interface. It is THE inbound seam; `IRemoteEventBus` no longer carries a `ReceiveInboundAsync`.
- **Outbound + subscribe — `IRemoteEventBus` (NOT BUILT).** Local domain events a channel has opted to `share` are enveloped, signed, and queued for delivery to trusted peers. This leg is the deployment-variant transport (Redis vs WebSocket, §7) and ships with those adapters.

```csharp
namespace NomNomzBot.Application.Contracts.Federation;

public interface IFederationInboundGateway
{
    // Verifies, gates, journals and applies one inbound peer envelope. `peerId` is resolved upstream from the validated
    // mTLS client-cert thumbprint. Fail-closed at every gate; a failure carries the SAME reason code that is published
    // on the audit FederatedEventRejectedEvent. Idempotent on EventId. On accept it publishes FederatedEventReceivedEvent.
    // Gate order (each rejection => FederatedEventRejectedEvent with the reason):
    //   1. signature      IFederationEventSigner.VerifyAsync                  -> signature_invalid | algorithm_unsupported | ...
    //   2. peer binding   peer exists, TrustState=trusted, and
    //                     peer.InstanceId == envelope.OriginInstanceId         -> peer_untrusted
    //   3. accept-set     a registered IFederationInboundHandler has
    //                     Type == envelope.FederatedEventType                  -> schema_invalid
    //   4. replay guard   EventJournal already holds envelope.EventId          -> replay      (journal EventId is the dedupe key)
    //   5. opt-in         DIRECTED envelope only (TargetBroadcasterId set): IsActionPermittedAsync(accept) -> no_opt_in
    //                     (a BROADCAST envelope fans out in the translator; zero matches is an accepted no-op)
    //   6. journal        IEventJournal.AppendAsync (Source="federation"; metadata = peerId, originInstanceId, originBroadcasterId)
    //   7. translate+apply IFederationInboundTranslator.TranslateAndApplyAsync -> failure surfaces its code (default schema_invalid)
    Task<Result<FederationInboundOutcome>> ReceiveInboundAsync(
        Guid peerId,
        FederationEventEnvelope envelope,
        FederationSignature signature,
        CancellationToken cancellationToken = default);
}

// EventId = the journaled id; StreamPosition = the allocated per-tenant position;
// Applied = at least one local channel actually applied the claim (false = accepted-but-noop: no channel opted in).
public sealed record FederationInboundOutcome(Guid EventId, long StreamPosition, bool Applied);

// NOT BUILT — outbound + subscribe legs only.
public interface IRemoteEventBus
{
    // Enqueues a signed envelope for outbound delivery to every trusted peer whose (channel, optInType) share predicate
    // passes. Durable: the envelope's source row is EventJournal; the outbound cursor is ProjectionCheckpoint
    // "federation.outbound". Emits FederatedEventDispatchedEvent per accepted peer. At-least-once; peers dedupe by EventId.
    Task<Result> PublishOutboundAsync(
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default);

    // Subscribes the adapter to a newly trusted peer's transport stream (SaaS Redis channel / lite WebSocket).
    // Idempotent. Invoked from the FederationPeerTrustedEvent handler.
    Task<Result> SubscribePeerAsync(Guid peerId, CancellationToken cancellationToken = default);

    // Tears down a revoked/blocked peer's subscription and drops buffered inbound. Idempotent.
    Task<Result> UnsubscribePeerAsync(Guid peerId, CancellationToken cancellationToken = default);
}
```

**Dedupe (decided).** The inbound at-most-once guard is the journal itself: `EventJournal.EventId` is unique and `IEventJournal.AppendAsync` is idempotent on it, so gate 4 asks the journal (`GetByEventIdAsync`) and rejects an already-journaled id as `replay`. There is no separate `IdempotencyKey` row for inbound federation (an earlier draft scoped one as `"federation.inbound"`).

### 3.6 `IFederationInboundTranslator` — envelope → typed event mapping (federation owns translation)

The federation ingress service owns wire-envelope → typed dispatch. After the gateway's `ReceiveInboundAsync` (§3.5) passes gates 1-5 and appends to `EventJournal`, the translator (1) **upcasts** `FederationEventEnvelope.PayloadJson` to the current schema via `IEventUpcasterRegistry` keyed by `(FederatedEventType, SchemaVersion)` (event-store; rollout-updates §3), (2) **resolves the local target channel(s)** (§3.7), and (3) **dispatches to the per-type `IFederationInboundHandler`** owned by the applying subsystem (§3.7) — it does **not** hardcode a switch or reference any subsystem payload type. For `"moderation.ban.shared"`, moderation ships `SharedChatBanInboundHandler`, which deserializes `SharedChatBanIssuedEvent` and calls `ISharedBanService.ApplyInboundSharedBanAsync` — federation routes; moderation owns the apply. No matching handler (unknown or not-yet-shipped type) ⇒ `Result` failure, surfaced as `FederatedEventRejectedEvent` reason `"schema_invalid"` (fail-closed, never silently dropped). No raw `DbContext`; the apply happens through the owning subsystem's service.

```csharp
namespace NomNomzBot.Application.Contracts.Federation;

public interface IFederationInboundTranslator
{
    // Deserializes envelope.PayloadJson by envelope.FederatedEventType into the owning subsystem's typed event and
    // invokes that subsystem's local service. "moderation.ban.shared" -> SharedChatBanIssuedEvent ->
    // ISharedBanService.ApplyInboundSharedBanAsync(...). Fails closed on unknown FederatedEventType / payload schema.
    // Returns the number of targets the handler applied to (0 = accepted-but-noop: no channel opted in).
    Task<Result<int>> TranslateAndApplyAsync(
        Guid peerId,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default);
}
```

### 3.7 Inbound handler registry, identity & target resolution

**Per-type handlers (auto-discovered, owned by the applying subsystem).** Translation is not a hardcoded switch. Each accepted `FederatedEventType` has exactly one handler implementing the marker below, **shipped by the subsystem that owns the apply** (moderation ships the ban handlers; economy the trust/savings handlers). Handlers are registered by the assembly scan (backend-structure §4 auto-discovery — "drop a class, no wiring edit"); `FederationInboundTranslator` (§3.6) injects `IEnumerable<IFederationInboundHandler>`, selects the one whose `Type` equals `envelope.FederatedEventType`, and invokes it once per resolved target channel. This inverts the dependency cleanly: federation defines the abstraction; subsystems depend on it, never the reverse — federation references no subsystem payload type.

```csharp
namespace NomNomzBot.Application.Contracts.Federation;

public interface IFederationInboundHandler
{
    // The single FederatedEventType this handler accepts, e.g. "moderation.ban.shared". One handler per type;
    // the set of registered handlers' Types IS the closed accept-set — anything else is rejected "schema_invalid".
    string Type { get; }

    // The ChannelFederationOptIns.OptInType that gates this type. The translator confirms an enabled accept|both
    // opt-in for (peerId, this) on each resolved target before invoking — the handler never re-checks the gate.
    string GatingOptInType { get; }

    // Deserializes envelope.PayloadJson (canonical JSON, already upcast to the current SchemaVersion by the translator)
    // into this subsystem's typed event and applies it through this subsystem's own service, for exactly one target
    // channel. Idempotent on (envelope.EventId, targetBroadcasterId). Fails closed on payload-schema mismatch
    // (=> FederatedEventRejectedEvent reason "schema_invalid").
    Task<Result> ApplyAsync(
        Guid peerId,
        Guid targetBroadcasterId,
        FederationEventEnvelope envelope,
        CancellationToken cancellationToken = default);
}
```

**Recognized-type catalog.** The runtime accept-set is exactly the registered handlers' `Type` values; the table is the design roadmap and the federation-owned decision of *which* type strings exist and *which* opt-in gates each. Federation owns the left two columns; the owning subsystem ships the handler (right two).

| `FederatedEventType` | Gating `OptInType` | Owning subsystem · handler | Typed payload → apply |
|---|---|---|---|
| `moderation.ban.shared` | `shared_chat_bans` | moderation · `SharedChatBanInboundHandler` | `SharedChatBanIssuedEvent` → `ISharedBanService.ApplyInboundSharedBanAsync` |
| `moderation.banlist.entry` | `shared_ban_list` | moderation · `SharedBanListInboundHandler` *(reserved)* | `SharedBanListEntrySharedEvent` → `ISharedBanListService.ApplyInboundEntryAsync` |
| `trust.list.updated` | `shared_trust_list` | economy · `SharedTrustListInboundHandler` *(reserved)* | `SharedTrustEntrySharedEvent` → `ITrustListService.ApplyInboundTrustAsync` |
| `savings.contribution` | `shared_savings` | economy · `SharedSavingsContributionInboundHandler` *(reserved)* | `SharedSavingsContributionEvent` → `ISavingsService.ApplyInboundContributionAsync` |

> Only `moderation.ban.shared` has its applying service fully specced today (`ISharedBanService.ApplyInboundSharedBanAsync`, moderation §3). The three *(reserved)* rows fix the **type string + gating opt-in** now (so the accept-set is decided and a channel can already opt in); their handler ships — auto-discovered — with the owning subsystem's federation feature. Until that handler is registered the type is simply not in the accept-set, so an inbound envelope of that type is rejected `schema_invalid` (fail-closed), never queued or silently dropped.

**Inbound identity & target resolution.** The translator resolves *who sent it* and *which local channels it lands on* before any handler runs:

- **Peer identity (`peerId`)** — resolved at `/federation/inbound` from the validated mTLS **client-cert thumbprint** → the `FederationPeers` row (thumbprint recorded at handshake, §3.2). `envelope.OriginInstanceId` MUST equal that peer's `InstanceId` (blocks a trusted peer relaying another instance's envelope) and the peer MUST be `TrustState=trusted`; either mismatch ⇒ reject `peer_untrusted`.
- **Origin channel (`envelope.OriginBroadcasterId`)** — the *sender's* local channel `Guid`, opaque on this instance: retained for audit/correlation only, **never** resolved to a local FK. All cross-instance subject identity rides on **stable external ids** in the payload (Twitch user id, Twitch channel id), never a peer's local surrogate `Guid`. (E.g. `SharedChatBanIssuedEvent` carries `OriginTwitchChannelId` + `TargetTwitchUserId` as the load-bearing keys; its `OriginBroadcasterId` is informational.)
- **Target channel(s)** — the local `BroadcasterId`(s) the claim applies to:
  - `envelope.TargetBroadcasterId` **non-null** (directed): it must be a local `Channels.Id` **and** hold an enabled `accept|both` opt-in for `(peerId, gatingOptInType)`; otherwise reject `no_opt_in`. (A directed target requires the recipient's local `Guid` to have been exchanged in a prior directed handshake — uncommon.)
  - `envelope.TargetBroadcasterId` **null** (directory broadcast — the common case): fan out to **every** local channel holding an enabled `accept|both` opt-in matching `(peerId OR any-trusted, gatingOptInType)`. The handler's `ApplyAsync` runs **once per resolved target**, each idempotent on `(envelope.EventId, targetBroadcasterId)`. Zero matches ⇒ accept-and-noop (journaled, outcome `Applied=false`), not an error.

---

## 4. DTOs / contracts

Requests/responses are `record` types in `NomNomzBot.Application/DTOs/Federation/`; the wire envelope/signature contracts are in `NomNomzBot.Application/Contracts/Federation/`. App JSON uses **Newtonsoft.Json** (project convention); the **signed canonical** envelope body uses deterministic sorted-key UTF-8 JSON for signature stability.

```csharp
namespace NomNomzBot.Application.DTOs.Federation;

public sealed record FederationPeerDto(
    Guid Id, string InstanceId, string? DisplayName, string? BaseUrl,
    string DeploymentMode, string TrustState,
    DateTime FirstSeenAt, DateTime? LastHandshakeAt,
    IReadOnlyList<FederationPeerKeyDto> ActiveKeys);

public sealed record FederationPeerKeyDto(
    Guid Id, Guid PeerId, string KeyId, string Algorithm, string PublicKey,
    DateTime ValidFrom, DateTime? ValidTo, bool IsActive);

public sealed record RegisterFederationPeerRequest(
    string InstanceId, string? DisplayName, string? BaseUrl, string DeploymentMode,
    string PublicKey, string KeyId, string Algorithm);

public sealed record RevokeFederationPeerRequest(string Reason, bool Blocked);

public sealed record AddFederationPeerKeyRequest(
    string PublicKey, string KeyId, string Algorithm, DateTime ValidFrom, DateTime? ValidTo);

public sealed record ChannelFederationOptInDto(
    Guid Id, Guid BroadcasterId, Guid? PeerId, string OptInType, string Direction, bool IsEnabled);

public sealed record UpsertChannelFederationOptInRequest(
    Guid? PeerId, string OptInType, string Direction, bool IsEnabled);

public sealed record FederationInstanceDescriptorDto(
    string InstanceId, string DeploymentMode, string BaseUrl,
    string JwksUri, string SigningKeyId, string SigningPublicKey, string SigningAlgorithm);

public sealed record FederationHandshakeRequest(
    string InstanceId, string DeploymentMode, string BaseUrl,
    string SigningKeyId, string SigningPublicKey, string SigningAlgorithm);
```

```csharp
namespace NomNomzBot.Application.Contracts.Federation;

// The signed cross-instance message. Body is serialized canonically (sorted keys) for signature stability.
public sealed record FederationEventEnvelope(
    Guid EventId,                 // == EventJournal.EventId; the dedupe key end-to-end
    string OriginInstanceId,      // sender instance
    Guid? OriginBroadcasterId,    // sender channel (null = directory-level claim)
    Guid? TargetBroadcasterId,    // intended local channel (null = directory broadcast)
    string FederatedEventType,    // "moderation.ban.shared" | "trust.list.updated" | "savings.contribution" | ...
    int SchemaVersion,            // upcaster anchor
    string PayloadJson,           // canonical JSON; ids/refs only, PII slices reference CryptoKey DEKs
    DateTimeOffset OccurredAt);
```

---

## 5. Controller endpoints

Two controllers in `NomNomzBot.Api/Controllers/V1/`, both `[ApiVersion("1.0")]` + `[Authorize]`, responses `StatusResponseDto<T>` / `PaginatedResponse<T>`: `FederationController` (`[Route("api/v{version:apiVersion}/federation")]`, the global peer directory, Plane-C) and `ChannelFederationController` (`[Route("api/v{version:apiVersion}/channels/{channelId}/federation")]`, the per-channel opt-ins, Gate-2). The handshake, inbound and descriptor routes are **not built**; `IFederationInboundGateway.ReceiveInboundAsync` (§3.5) is the service the inbound route will call.

**Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 (management) = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the action-key column before the service call (403 FORBIDDEN when below); its keys are seeded global `ActionDefinitions` (schema B.3), and a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. Plane-C (platform) rows = `IPlatformIamService.AuthorizePlatformAsync(principalId, permissionKey, ...)` against the seeded global `IamPermissions` (schema C.1) — a separate vocabulary from Gate-2 `ActionDefinitions`; the ASP.NET `[Authorize(Policy="<key>")]` policy-name IS the `IamPermissions` key verbatim (directory + peer-key endpoints are global, operator-managed). The mTLS handshake/inbound endpoints sit on a separate cert-authenticated pipeline — `[Authorize(AuthenticationSchemes="Certificate")]`, not the user JWT — and `/.well-known/federation-descriptor` is anonymous/public.

| Route | Verb | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|---|---|---|---|
| `/federation/peers` | GET | `PageRequestDto` (+`?trustState=`) | `PaginatedResponse<FederationPeerDto>` | platform · `audit:read` |
| `/federation/peers/{peerId}` | GET | — | `StatusResponseDto<FederationPeerDto>` | platform · `audit:read` |
| `/federation/peers` | POST | `RegisterFederationPeerRequest` | `StatusResponseDto<FederationPeerDto>` | platform · `iam:manage` |
| `/federation/peers/{peerId}/trust` | POST | — | `StatusResponseDto<FederationPeerDto>` | platform · `iam:manage` |
| `/federation/peers/{peerId}/revoke` | POST | `RevokeFederationPeerRequest` | `StatusResponseDto<object>` | platform · `iam:manage` |
| `/federation/peers/{peerId}/keys` | POST | `AddFederationPeerKeyRequest` | `StatusResponseDto<FederationPeerKeyDto>` | platform · `iam:manage` |
| `/federation/peers/{peerId}/keys/{keyId}` | DELETE | — | `StatusResponseDto<object>` | platform · `iam:manage` |
| `/channels/{channelId}/federation/opt-ins` | GET | — | `StatusResponseDto<IReadOnlyList<ChannelFederationOptInDto>>` | management / LeadModerator · `federation:optin:read` |
| `/channels/{channelId}/federation/opt-ins` | PUT | `UpsertChannelFederationOptInRequest` | `StatusResponseDto<ChannelFederationOptInDto>` | management / LeadModerator · `federation:optin:write` |
| `/channels/{channelId}/federation/opt-ins/{optInId}` | DELETE | — | `StatusResponseDto<object>` | management / LeadModerator · `federation:optin:delete` |
| `/.well-known/federation-descriptor` | GET | — | `StatusResponseDto<FederationInstanceDescriptorDto>` | Anonymous (public, no secrets) — **NOT BUILT** |
| `/federation/handshake` | POST | `FederationHandshakeRequest` | `StatusResponseDto<FederationInstanceDescriptorDto>` | mTLS peer cert (not JWT) — **NOT BUILT** |
| `/federation/inbound` | POST | `FederationEventEnvelope` + `X-Federation-Signature` header | `StatusResponseDto<FederationInboundOutcome>` | **mTLS client cert**; peer resolved from cert thumbprint; envelope signature re-verified in-body (defense-in-depth) — **NOT BUILT** (service seam: `IFederationInboundGateway`) |

> The OIDC issuer endpoints (`/.well-known/openid-configuration`, `/connect/authorize`, `/connect/token`, `/connect/jwks`) are **owned by OpenIddict**, registered only when the `federation`/`multi_user_sso` gate is on (see §7). This subsystem does not hand-author those routes; it configures OpenIddict's server + the OIDC *client* (`OpenIdConnect` handler with `Authority`/`MetadataAddress` pointing at the trusted peer) for SSO relying-party flows.

---

## 6. Pipeline actions

**None.** Federation is an infrastructure/trust-plane concern, not a per-command pipeline step. Inbound `shared_chat_bans` claims are applied through the existing moderation service (constructing a `ModerationActions` row with `Origin=federation` — the cross-instance federated origin, distinct from Twitch-native `Origin=shared_chat`), not through a user-authored pipeline action — so a channel can never script around the opt-in/trust gates. No `ICommandAction` is added.

> **Inbound shared-ban precondition.** The precondition for applying an inbound shared ban is a **verified NomNomzBot federation trust relationship** — a `FederationPeers` trust-directory entry at `TrustState=trusted`, a valid signed federation token, and a verified per-message signature — **not** an active Twitch shared-chat session. NomNomzBot cross-instance federation is a distinct trust plane from Twitch's shared-chat feature; they are not interchangeable. This precondition is exactly the federation trust gate already enforced in the inbound sequence (`IFederationInboundGateway.ReceiveInboundAsync`: signature verify → `TrustState=trusted` + origin binding → accept-set → replay guard (journal `EventId`) → opt-in `accept`, §3.5). A Twitch-native shared-chat session ban is a separate path persisted with `Origin=shared_chat`.

---

## 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`, new `AddFederation(this IServiceCollection, IConfiguration)` extension called from `AddInfrastructure`. All registrations are **conditional on the `federation` feature gate** resolved from `DeploymentProfile` + `FeatureFlag`; when off, none of the issuer/bus types are registered and the `/federation/*` + `/connect/*` surfaces return 404.

| Interface | Implementation | Lifetime | Notes |
|---|---|---|---|
| `IFederationPeerService` | `FederationPeerService` | Scoped | Repository + `IUnitOfWork`; emits trust/revoke events via `IEventBus`. |
| `IFederationHandshakeService` | `FederationHandshakeService` | Scoped | Uses `IHttpClientFactory` (mTLS client cert) for outbound handshake. |
| `IFederationOptInService` | `FederationOptInService` | Scoped | Tenant-scoped; reads `FederationPeers.TrustState`. |
| `IFederationInboundGateway` | `FederationInboundGateway` | Scoped | **Built.** The fail-closed inbound gate sequence (§3.5). Explicit registration. |
| `IFederationInboundTranslator` | `FederationInboundTranslator` | Scoped | Deserializes `FederationEventEnvelope.PayloadJson` by `FederatedEventType`; for `moderation.ban.shared` calls moderation's `ISharedBanService.ApplyInboundSharedBanAsync`. |
| `IFederationEventSigner` | `FederationEventSigner` | Scoped | In-box `System.Security.Cryptography.RSA` (`rsa-sha256`); scoped because it verifies against the scoped `IApplicationDbContext`. |
| `IFederationSigningKeyProvider` | `FederationSigningKeyProvider` | Singleton | Config-backed active signing key (§3.3). |
| `IRemoteEventBus` | **profile adapter** (below) | Singleton | **Not built.** Selected by `DeploymentProfile.CacheProvider`/`Mode`. |
| `FederationPeerRepository` | (concrete, extends `GenericRepository<FederationPeers>`) | Scoped | Directory reads/writes; global (no tenant filter). |
| `ChannelFederationOptInRepository` | (concrete, extends `GenericRepository<ChannelFederationOptIns>`) | Scoped | Tenant-filtered. |
| `IEventHandler<FederationPeerTrustedEvent>` | `FederationPeerTrustedHandler` | Scoped | Calls `IRemoteEventBus.SubscribePeerAsync` + JWKS prefetch + `IFederationSchemeRegistrar.EnsurePeerSchemeAsync`. |
| `IEventHandler<FederationPeerRevokedEvent>` | `FederationPeerRevokedHandler` | Scoped | Calls `IRemoteEventBus.UnsubscribePeerAsync` + `IFederationSchemeRegistrar.RemovePeerScheme`. |
| `IFederationInboundHandler` (n impls) | per-type, owned by applying subsystem (e.g. moderation `SharedChatBanInboundHandler`) | Scoped | Auto-discovered by assembly scan (§3.7); the registered `Type` set is the inbound accept-set. |
| `IFederationSchemeRegistrar` | `FederationSchemeRegistrar` | Singleton | Materializes/removes per-peer OIDC client schemes at runtime; owns the `OpenIdConnectOptions` cache keyed `fed:{InstanceId}`. Gated. |
| `IAuthenticationSchemeProvider` | `FederationSchemeProvider` (decorator) | Singleton | Resolves `fed:*` schemes on demand from the `FederationPeers` directory (default provider decorated). Gated. |
| `FederationSchemeWarmup` | `IHostedService` | Singleton (hosted) | On start, ensures schemes for all `TrustState=trusted` peers. Gated. |
| `FederationOutboundDispatcher` | `IHostedService` | Singleton (hosted) | Reads `EventJournal` past `ProjectionCheckpoint "federation.outbound"`, calls `IRemoteEventBus.PublishOutboundAsync`. Guarded by `IRunOnceGuard` on multi-instance deployments. |

**Deployment-profile adapter variants for `IRemoteEventBus` (chosen by DI):**

| Profile / `DeploymentProfile` | `IRemoteEventBus` impl | Transport |
|---|---|---|
| `saas` (`CacheProvider=redis`) | `RedisRemoteEventBus` | Redis pub/sub channel per trusted peer over `ISubscriber` (StackExchange.Redis) + outbound `HttpClient` (mTLS) to peer `/federation/inbound`. |
| `self_host_lite` / `self_host_full` (`CacheProvider=in_memory`) | `WebSocketRemoteEventBus` | `ClientWebSocket` (in-box) to each trusted peer + inbound via the mTLS `/federation/inbound` controller. |

**OIDC issuer (feature-gated, registered only when `federation`/`multi_user_sso` on):**
- `services.AddOpenIddict().AddServer(...)` with the EF Core store over `AppDbContext` (OpenIddict), RS256/ES256 signing keys, `/connect/authorize` + `/connect/token` + `/connect/jwks`.
- OIDC **client** for peer SSO — **dynamically registered per trusted peer at runtime**, not at startup. ASP.NET auth schemes are normally fixed at boot, but trusted peers change via `TrustPeerAsync`/`RevokePeerAsync`, so a static `AddOpenIdConnect`-per-peer at boot cannot enumerate them. The dynamic mechanism (`MS.AspNetCore.Authentication.OpenIdConnect`):
  - `IFederationSchemeRegistrar` (Application) — `EnsurePeerSchemeAsync(FederationPeerDto)` / `RemovePeerScheme(string instanceId)`. Scheme name convention `fed:{InstanceId}`, callback path `/signin-fed/{InstanceId}`.
  - `FederationSchemeProvider` (Infrastructure) **decorates** the default `IAuthenticationSchemeProvider` to resolve `fed:*` schemes on demand from the `FederationPeers` directory; an `IOptionsMonitorCache<OpenIdConnectOptions>` seeded by the registrar builds each peer's `OpenIdConnectOptions` with `Authority = peer.BaseUrl`, `MetadataAddress = {BaseUrl}/.well-known/openid-configuration` (auto-fetches the peer JWKS).
  - Lifecycle: `FederationPeerTrustedHandler` → `EnsurePeerSchemeAsync`; `FederationPeerRevokedHandler` → `RemovePeerScheme`; `FederationSchemeWarmup` (`IHostedService`) ensures schemes for all already-`trusted` peers on cold start. The whole branch sits inside the `federation`/`multi_user_sso` gate.
- mTLS: `services.AddAuthentication().AddCertificate(...)` (`MS.AspNetCore.Authentication.Certificate`) for the `Certificate` scheme guarding handshake + inbound.

---

## 8. Dependencies (from the stack doc)

| Dependency | Party | Use here |
|---|---|---|
| `OpenIddict.AspNetCore` + `OpenIddict.EntityFrameworkCore` | 3rd (Apache-2.0) | OIDC/OAuth2 **issuer** — authorize/token/JWKS — **only** under the feature gate. *Not yet referenced by the code.* |
| `Microsoft.AspNetCore.Authentication.OpenIdConnect` | 2nd | OIDC **client** / SSO relying party; auto-fetches peer JWKS. *Not yet referenced by the code.* |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 2nd | Resource-server validation of issued + peer tokens. |
| `System.IdentityModel.Tokens.Jwt` + `Microsoft.IdentityModel.Tokens` | 2nd | RS256/ES256 token create/validate + JWKS. As built, the repo's token code (`JwtTokenService`, the impersonation token minter) uses `JwtSecurityTokenHandler` from `System.IdentityModel.Tokens.Jwt`; `Microsoft.IdentityModel.JsonWebTokens` / `JsonWebTokenHandler` is **not** referenced. |
| `Microsoft.AspNetCore.Authentication.Certificate` | 2nd | mTLS client-cert scheme for handshake + inbound endpoints. *Not yet referenced by the code.* |
| `System.Security.Cryptography` (`RSA`, `SHA256`) | 1st (in-box) | `rsa-sha256` per-message envelope signing/verification — **no third-party crypto**. |
| `System.Net.WebSockets` (`ClientWebSocket`) | 1st (in-box) | Lite/self-host remote-bus transport. |
| `StackExchange.Redis` | 3rd (MIT, transitive) | SaaS remote-bus pub/sub channels. |
| `System.Net.Http` (`IHttpClientFactory`) + `Microsoft.Extensions.Http.Resilience` | 1st/2nd | Outbound peer delivery + handshake (retry/breaker). |
| `Newtonsoft.Json` | 3rd | App-side DTO JSON (project convention). Canonical signed body uses deterministic sorted-key serialization. |
| `IRunOnceGuard` (in-repo `PostgresRunOnceGuard`, `pg_try_advisory_lock`) | 1st | Single-fire of `FederationOutboundDispatcher` across overlapping instances on any Postgres deployment. No third-party lock library. |

**Explicitly NOT used:** `DistributedLock.Postgres`; NSec / BouncyCastle (no Ed25519 — `rsa-sha256` only); Duende IdentityServer (license-encumbered → OpenIddict); MassTransit (remote bus is the thin adapter over existing `IEventBus` + transport).

---

## 9. Decisions (resolved)

Five cross-cutting decisions govern this subsystem; all are settled and binding:
- **OIDC issuer is OpenIddict, feature-gated.** The issuer surface is OpenIddict, stood up only under the `federation`/`multi_user_sso` gate (§7).
- **Asymmetric (RS256/ES256) signing is a hard prerequisite of federation.** Token issuance on RS256/ES256 with a published JWKS is a dependency federation builds on; federation does not start until it is in place (§Grounding, decision 3).
- **Inbound translation is an auto-discovered handler registry, not a switch.** `IFederationInboundHandler` (one per `FederatedEventType`, owned by the applying subsystem) is assembly-scanned (§3.7); the registered `Type` set is the closed accept-set; unknown/not-yet-shipped types fail closed `schema_invalid`. Federation routes; it never references a subsystem payload type.
- **`ed25519` is forward-compat-only; verification is `rsa-sha256`-only.** An `ed25519` peer key may be stored but is never accepted at verify time (`algorithm_unsupported`); `TrustPeerAsync` requires an active `rsa-sha256` key (§3.3).
- **Per-peer OIDC client schemes are registered dynamically at runtime.** `IFederationSchemeRegistrar` + a decorating `FederationSchemeProvider` materialize/remove `fed:{InstanceId}` schemes on trust/revoke; a warm-up hosted service rehydrates them on start (§7). Cross-instance identity is keyed on stable external ids (Twitch ids, `InstanceId`), never a peer's local surrogate `Guid` (§3.7).

---

<!-- merged-from: design/spec/integrations-oauth.md | last change 2026-09-30 -->

# Integration OAuth (Spotify · YouTube · Kick · Patreon · Shopify · Treatstream) — Interface Specification

**Status:** Implementable.
**Subsystem:** The per-provider OAuth **connect** flow for Spotify, YouTube, Kick (`kick` + the dedicated bot account `kick_bot`), Patreon, Shopify and Treatstream — the generic shape every non-Twitch, non-Discord provider follows. Owns `IntegrationOAuthController` + `IIntegrationOAuthService` + the provider descriptors/scope sets. Closes gap **P2**. **Token storage (`IIntegrationTokenVault`), the `IntegrationConnections` table, and the `Integration*Event`s are owned by `identity-auth.md`** — this spec owns the OAuth dance and hands the resulting tokens to that vault. The provider **management surface** (playback, playlists, search) is consumed/owned by `music-sr.md`; this spec only gets the user **connected** with the right scopes.

## Grounding & locked decisions (binding)

- **Connect-only, vault-elsewhere.** This spec performs `authorize → callback → token-exchange` and then calls identity-auth's `IIntegrationTokenVault.UpsertConnectionAsync` + `StoreTokensAsync` (crypto-vaulted via `ISubjectKeyService`/`IFieldCipher`). It never stores tokens itself, never defines `IntegrationConnections` (E.1), and never re-emits `IntegrationConnectedEvent`/`IntegrationNeedsReauthEvent` (identity-auth §2 owns them).
- **Generalize the Discord pattern, don't fork it.** `discord.md` owns Discord's bespoke flow (guild/bot specifics). This spec is the **generic OAuth2 authorization-code connect** for ordinary user-resource providers (Spotify, YouTube, Kick, Patreon, Shopify, Treatstream), parameterized by an `OAuthProviderDescriptor`. Adding a provider = add a descriptor + scopes, no new controller.
- **Progressive scopes** (CLAUDE rule): request only the scopes a feature needs, when enabled. A connect carries a **scope-set key** (e.g. `spotify.playback`, `spotify.library`, `youtube.manage`); re-connecting with a wider set is an incremental re-auth (mirrors identity-auth's Twitch progressive-scope model). Per the [[external-api-full-management-coverage]] rule the descriptors enumerate the **full** manageable scope surface; features gate which subset is requested.
- **PKCE + state.** Authorization-code **with PKCE** (`S256`) wherever the provider supports it (`UsesPkce`: true for Spotify, YouTube, Kick; false for the confidential-client providers Patreon, Shopify, Treatstream); `state` is a random single-use 10-minute nonce whose cache entry (`OAuthStateEntry`) binds `(broadcasterId, provider, scopeSetKey, actingUserId, returnUrl, codeVerifier, redirectUri, shopDomain)` — verified and consumed on callback, fail-closed on mismatch/expiry (CSRF + mix-up defense). The redirect URI is built from the request's public origin — `Request.ResolvePublicOrigin(IConfiguration)` (`PublicOriginExtensions`): a non-loopback `App:BaseUrl` wins, else the forwarded `X-Forwarded-Host`/`-Proto` origin, else the loopback default — persisted in the state so the callback's token exchange reuses the exact same value (OAuth needs a byte-for-byte match; Spotify rejects loopback callbacks). One callback path per provider.
- **YouTube has two auth modes.** **Search/metadata** (the music-SR read path) uses an **app-level API key** (`YouTube:ApiKey`, no per-user OAuth) — configured, not connected. **Managing the user's own YouTube** (playlists/ratings, per the coverage rule) uses **per-user OAuth** (`youtube` scope). Spotify is **always per-user OAuth** (playback + library require the user's token; playback control additionally requires Spotify **Premium** — surfaced as a capability, not an error at connect).
- **Self-host BYOK.** Self-host operators may supply their **own** provider `ClientId`/`ClientSecret` (`IsByok` on the connection, already in identity-auth's `UpsertConnectionDto`); SaaS uses the platform app credentials. The descriptor carries only the `IsByok` flag (from `{Provider}:Byok` config); the credentials themselves are resolved per request by `IChannelCredentialsResolver` (channel BYOC → vaulted system credentials → config), keyed by `descriptor.CredentialsProvider ?? provider` (so `kick_bot` reuses the `kick` app).
- Conventions: `NomNomzBot.*`, .NET 10, `Result<T>`, `Guid` keys, async-all-the-way, `StatusResponseDto<T>`, `[ApiVersion("1.0")]`, Newtonsoft app-JSON.

---

## 1. Entities

**None new.** Connections + tokens live in `IntegrationConnections` (E.1, identity-auth) + the crypto vault (Q.1). The OAuth `state` nonce is a short-TTL cache entry (`ICacheService`, key `oauth:state:{nonce}`), not a table. Provider descriptors are code/config, not data.

**Read/write dependencies (owned elsewhere):** `IntegrationConnections` (E.1 — identity-auth, written via its service), `CryptoKey`/`EventSubjectKeys` (Q.1 — token vault), `IntegrationConnectedEvent`/`IntegrationDisconnectedEvent`/`IntegrationNeedsReauthEvent`/`IntegrationTokenRefreshedEvent` (identity-auth §2 — emitted by its store), `AppSetting` (P.13 — `Spotify:*`, `YouTube:*`, `Kick:*`, `Patreon:*`, `Shopify:*`, `Treatstream:*` client config). A connect is not tier-gated.

---

## 2. Domain events

**None new.** A successful connect raises identity-auth's `IntegrationConnectedEvent` (from `StoreTokensAsync`); disconnect raises `IntegrationDisconnectedEvent`; a refresh failure raises `IntegrationNeedsReauthEvent`. This subsystem emits nothing of its own — it is a flow over identity-auth's connection lifecycle.

---

## 3. Service interfaces

`NomNomzBot.Application.Integrations.Services` (DTOs in `NomNomzBot.Application.Integrations.Dtos`); impls in `NomNomzBot.Infrastructure/Integrations/`. Async, `Result`/`Result<T>`.

### 3.1 `IIntegrationOAuthService` — the generic connect flow

```csharp
namespace NomNomzBot.Application.Integrations.Services;

public interface IIntegrationOAuthService
{
    // Builds the provider authorize URL (PKCE challenge + single-use state bound to broadcaster/provider/scopeSet/returnUrl).
    // Stashes the verifier + redirect_uri + state entry in ICacheService (single-use, 10-minute TTL). Returns the URL the client opens.
    // publicOrigin = the public scheme://host the request arrived on (Request.ResolvePublicOrigin) - the redirect_uri is built from it.
    // shopDomain = the shop name for a shop-scoped provider (Shopify; required there, sanitized, ignored elsewhere).
    // Fails if the provider is unknown (UNKNOWN_PROVIDER), the scope-set key is invalid, the shop is missing (SHOP_REQUIRED),
    // or the app credentials are not configured (PROVIDER_NOT_CONFIGURED).
    Task<Result<OAuthStartDto>> StartConnectAsync(
        Guid broadcasterId, string provider, string scopeSetKey, string? returnUrl, Guid actingUserId,
        string publicOrigin, string? shopDomain = null,
        CancellationToken cancellationToken = default);

    // Handles the provider callback: validates+consumes state, exchanges code (+PKCE verifier) for tokens at the provider
    // token endpoint using the redirect_uri persisted at connect-start, fetches the provider account identity, then persists
    // via identity-auth's IIntegrationTokenVault (UpsertConnectionAsync + StoreTokensAsync - vaulted). Reconciles granted vs
    // requested scopes (records the actual grant; a narrower grant is surfaced, not silently accepted as full).
    // Returns the connection + a redirect target (returnUrl, else publicOrigin, else App:BaseUrl).
    // Fail-closed on state/PKCE/exchange failure (no partial connection persisted).
    Task<Result<OAuthCallbackResultDto>> HandleCallbackAsync(
        string provider, OAuthCallbackParams callbackParams, string? publicOrigin = null,
        CancellationToken cancellationToken = default);

    // Severs the connection: revokes the provider token where the provider supports revocation, then calls the vault's
    // RevokeConnectionAsync (soft-delete). Idempotent.
    Task<Result> DisconnectAsync(
        Guid broadcasterId, string provider, Guid actingUserId,
        CancellationToken cancellationToken = default);

    // Read model for the integrations screen: one row per registry provider plus Discord (reported from its own guild
    // connection table) - connected?, account name, granted scope-sets, observed capabilities
    // (e.g. spotify.premium once detected), needs-reauth flag, login-only flag (Kick signed in but not connected). No secrets.
    Task<Result<IReadOnlyList<IntegrationStatusDto>>> GetStatusAsync(
        Guid broadcasterId, CancellationToken cancellationToken = default);
}
```

### 3.2 `IOAuthProviderRegistry` — descriptors (the only place provider specifics live)

```csharp
namespace NomNomzBot.Application.Integrations.Services;

public interface IOAuthProviderRegistry
{
    // The descriptor for a provider (UNKNOWN_PROVIDER when not registered). Credentials are NOT on the descriptor -
    // they are resolved per request by IChannelCredentialsResolver.
    Result<OAuthProviderDescriptor> Resolve(string provider, Guid broadcasterId);
    IReadOnlyList<string> KnownProviders { get; }   // "spotify", "youtube", "kick", "kick_bot", "patreon", "shopify", "treatstream"
}

// Code/config record - NOT a DB row. Scope sets enumerate the FULL manageable surface; features request subsets.
public sealed record OAuthProviderDescriptor(
    string Provider,
    string AuthorizeEndpoint,                                // Shopify: {shop} template, substituted from the sanitized shop name
    string TokenEndpoint,
    string? RevokeEndpoint,                                  // null if the provider has no token revocation
    string? AccountIdentityEndpoint,                         // "me"-style endpoint to read account id/name post-exchange; null = identity-less connect (Treatstream)
    bool UsesPkce,                                           // true for Spotify, YouTube, Kick; false for the confidential-client providers
    IReadOnlyDictionary<string, IReadOnlyList<string>> ScopeSets,  // scopeSetKey -> provider scope strings
    bool IsByok,                                             // deployment BYOK flag ({Provider}:Byok)
    bool RequiresShopDomain = false,                         // Shopify
    string? IdentityTokenHeader = null,                      // custom identity-call token header (Shopify: X-Shopify-Access-Token)
    string? CredentialsProvider = null);                     // reuse another provider's app credentials (kick_bot -> kick)
```

**Seeded scope sets (the descriptors ship with these):**

| Provider | Scope-set key | Provider scopes | Feature |
|---|---|---|---|
| spotify | `spotify.playback` | `user-read-playback-state` `user-modify-playback-state` `user-read-currently-playing` | now-playing + playback control (music-sr) |
| spotify | `spotify.library` | `playlist-read-private` `playlist-modify-public` `playlist-modify-private` `user-library-read` `user-library-modify` | playlist/library management (coverage rule) |
| spotify | `spotify.streaming` | `streaming` `user-read-email` `user-read-private` | OBS playback widget's embedded audio (Web Playback SDK) - progressive, only when enabled |
| youtube | `youtube.manage` | `https://www.googleapis.com/auth/youtube` `https://www.googleapis.com/auth/youtube.force-ssl` | playlist/rating management + Live Chat moderation writes (reply/ban/delete need `force-ssl`) |
| youtube | `youtube.readonly` | `https://www.googleapis.com/auth/youtube.readonly` | read-only manage surface |
| kick | `kick.chat` | `user:read` `chat:write` `moderation:ban` `moderation:chat_message:manage` `events:subscribe` | Kick chat platform (send + moderation + webhook event subscription) |
| kick_bot | `kick_bot.chat` | same five as `kick.chat` | a channel's dedicated Kick bot account (own authorizing account, same Kick app via `CredentialsProvider="kick"`) |
| patreon | `patreon.supporters` | `identity` `campaigns` `campaigns.members` `w:campaigns.webhook` | supporter-events ingest core (webhooks registered by the bot) |
| patreon | `patreon.members_pii` | `campaigns.members[email]` `campaigns.members.address` | member PII - its own opt-in set, never bundled |
| patreon | `patreon.posts` | `campaigns.posts` | campaign posts |
| patreon | `patreon.lives` | `campaigns.lives` `w:campaigns.lives` | campaign lives |
| shopify | `shopify.orders` | `read_orders` | supporter-events merch ingest (orders + bot-registered webhooks) |
| treatstream | `treatstream.treats` | `userinfo` | TreatStream's whole API surface; the realtime treats socket token is exchanged from the access token |

> Provider specifics: **Spotify** has no token revocation; **YouTube** revokes at `oauth2.googleapis.com/revoke`. **Patreon** and **Shopify** are confidential clients with no PKCE. **Shopify** endpoints are shop-scoped (`{shop}.myshopify.com`) - the connect request carries `shopDomain`, which is sanitized to a bare shop name (never a URL) and remembered in the connection's `SettingsJson`. **Treatstream** has no identity endpoint, so its connection is stored identity-less.

> YouTube **search** (music-SR queue source) needs **no** scope-set — it rides the app-level `YouTube:ApiKey` (config), so a channel can queue YouTube tracks **without** any per-user YouTube connect. Per-user `youtube.*` connect is only for managing the user's own YouTube.

---

## 4. DTOs / contracts

`NomNomzBot.Application/Integrations/Dtos/`.

```csharp
namespace NomNomzBot.Application.Integrations.Dtos;

public sealed record ConnectIntegrationRequest(string ScopeSetKey, string? ReturnUrl, string? ShopDomain = null);   // POST body

public sealed record OAuthStartDto(string AuthorizeUrl, string State);   // client opens AuthorizeUrl

public sealed record OAuthCallbackParams(string? Code, string? State, string? Error, string? ErrorDescription);

public sealed record OAuthCallbackResultDto(
    string Provider, string ProviderAccountName, IReadOnlyList<string> GrantedScopeSets,
    string RedirectTarget);                                  // where to send the browser/app after connect

public sealed record IntegrationStatusDto(
    string Provider, bool Connected, string? AccountName,
    IReadOnlyList<string> GrantedScopeSets,
    IReadOnlyDictionary<string, bool> Capabilities,         // e.g. {"spotify.premium": true, "playback": true}
    bool NeedsReauth,
    bool LoginOnly = false);                                 // signed in with the provider (Kick) but not connected as a platform
```

---

## 5. Controller endpoints

`IntegrationOAuthController` (`NomNomzBot.Api/Controllers/V1/`), `[ApiVersion("1.0")]`, class route `api/v{version:apiVersion}` with per-action routes, responses `StatusResponseDto<T>`. The connect/disconnect mutations gate on the streamer/Editor principal via `[RequireAction]`; the callback is a provider redirect (cannot carry the JWT - secured by the single-use `state`). The connect passes `Request.ResolvePublicOrigin(config)` to the service, so the `redirect_uri` follows the origin the dashboard was served from.

| Route | Verb | Request | Response | Auth |
|---|---|---|---|---|
| `/channels/{channelId}/integrations/status` | GET | — | `StatusResponseDto<IReadOnlyList<IntegrationStatusDto>>` | `[Authorize]` · management / Moderator · `integration:read` |
| `/channels/{channelId}/integrations/{provider}/connect` | POST | `ConnectIntegrationRequest { scopeSetKey, returnUrl?, shopDomain? }` | `StatusResponseDto<OAuthStartDto>` (a failure carries its `ErrorCode` in the body, e.g. `PROVIDER_NOT_CONFIGURED`, so the dashboard opens the BYOC onboarding dialog) | `[Authorize]` · management / Editor · `integration:write` |
| `/integrations/{provider}/callback` | GET | `?code&state` (or `?error&error_description`) | `302` to `{publicOrigin}/oauth-relay?return={RedirectTarget}` on success, or `{publicOrigin}/oauth-relay?provider={provider}&error={ErrorCode}` on failure (the relay page `postMessage`s the opener and closes the popup; with no opener it navigates the target) | **Anonymous** — secured by the single-use `state` (no JWT) |
| `/channels/{channelId}/integrations/{provider}/disconnect` | POST | — | `StatusResponseDto<object>` | `[Authorize]` · management / Editor · `integration:write` |

> Management action keys **`integration:read`** (Moderator) and **`integration:write`** (Editor), both `Low`, seeded in `ActionDefinitionSeeder` and listed in `roles-permissions.md §7.1`. Redirect URIs registered with each provider: `{public origin}/api/v1/integrations/{provider}/callback` for every provider in `KnownProviders` (built at connect time from the resolved public origin, not configured; register the deployment's public origin with the provider).

---

## 6. Pipeline actions

**None here.** Provider *actions* (e.g. `play_music`, queue control) are owned by `music-sr.md`; this spec only establishes the connection they require.

---

## 7. DI registration

Registered from `AddInfrastructure` (`DependencyInjection.cs`); there is no separate `AddIntegrationOAuth`.

| Interface | Impl | Lifetime | Notes |
|---|---|---|---|
| `IIntegrationOAuthService` | `IntegrationOAuthService` | Scoped (I<X>Service convention scan) | Uses the named `IHttpClientFactory` client `integration-oauth` for token exchange/revocation/identity reads; persists via identity-auth's `IIntegrationTokenVault`; state entries in `ICacheService`; mirrors Spotify tokens via `IMusicProviderTokenMirror` (a no-op for every other provider). |
| `IOAuthProviderRegistry` | `OAuthProviderRegistry` | Singleton | Holds the seven descriptors; sets `IsByok` from `{Provider}:Byok`. App credentials come from `IChannelCredentialsResolver` (Singleton). |

No deployment-profile adapter pair — the flow is identical across profiles; only credential resolution (BYOK vs platform) differs, handled by `IChannelCredentialsResolver`.

---

## 8. Dependencies

| Dependency | Party | Use |
|---|---|---|
| `System.Net.Http` (`IHttpClientFactory`) | 1st | Provider token exchange / revocation / account-identity reads. |
| `System.Security.Cryptography` (`SHA256`, RNG) | 1st (in-box) | PKCE `S256` challenge + random `state` nonce. |
| identity-auth `IIntegrationTokenVault` + `ISubjectKeyService`/`IFieldCipher` | 1st (this project) | Connection upsert + crypto-vaulted token storage. |
| `Newtonsoft.Json` | 3rd | Provider response parsing (app-JSON convention). |

**Not used:** any 3rd-party OAuth-client library — authorization-code + PKCE is a few in-box calls; no Duende/IdentityModel client needed for the relying-party token exchange.

---

## 9. Decisions (resolved)

- **This spec is connect-only**; tokens/connections/events are owned by identity-auth, the manage surface by music-sr. It closes the "Spotify/YouTube OAuth flow unspecced" gap without duplicating either.
- **Generic descriptor-driven flow** — one controller + service + registry; a new provider is a descriptor, not new code.
- **PKCE (where the provider supports it) + single-use cached `state`**, redirect URIs built at runtime from `ResolvePublicOrigin`, progressive scope-sets enumerating the full manageable surface per the coverage rule.
- **YouTube search rides an app-level API key** (no per-user connect); per-user `youtube.*` OAuth is only for managing the user's own YouTube. **Spotify is always per-user OAuth**, playback additionally needs Premium (surfaced as a capability).
- **Self-host BYOK** credentials supported via the existing `IsByok` connection flag; SaaS uses platform app credentials.

---

<!-- merged-from: design/spec/onboarding-setup.md | last change 2026-08-22 -->

# Onboarding & Setup — Interface Specification

**Status:** Implementable. Build the first-run flow from this directly.
**Subsystem:** First-run/setup state machine + the system-status surface the clients gate on. Owns `SystemController`'s setup endpoints, the `ISetupService` state machine, and the basics-configuration step (deployment finalization, guidance level, bot prefix/language/timezone). Closes gap **P1**. **One onboarding logic, three presentations** (KMP desktop app · web wizard · headless CLI) — all drive the *same* setup API; this spec owns that API, not the UI.

## Grounding & locked decisions (binding)

- **Setup status is the client entry-gate.** `frontend.md §5` routes to Connect → Setup wizard → Main based on a probe of `SystemController` setup-status. This spec defines that endpoint and its `SetupStatusDto`. It is reachable **before** a streamer is configured (the only pre-auth system surface besides `/health`).
- **Three surfaces, one logic** (`2026-06-16-onboarding.md`): desktop app (KMP), web wizard (self-host local page / SaaS signup), headless CLI. The backend exposes one setup API; each surface renders it. No surface-specific business logic.
- **Adaptive guidance level** (`2026-06-16-deployment-profile.md`): the wizard asks **Simple vs Advanced** with no silent default; **Docker present = sophistication signal** → pre-select Advanced (`expert`), else Simple (`novice`). Persisted as `DeploymentProfile.DefaultGuidanceLevel` (seed) → live per-user `UserPreferences.GuidanceLevel` (adjustable anytime, whole-app). Bypassed/non-interactive setup falls back to Simple.
- **Deployment profile drives the DB recommendation** (self-host): Docker reachable → recommend **Postgres + Docker** (pre-selected); else **SQLite, no Docker**. The host-capability probe (CPU/memory → worker-pool/concurrency sizing) is owned by `platform-conventions.md §3.3` + `scaling-qos.md §9` — referenced here, not redefined.
- **Two-account bot model** (`2026-06-16-onboarding.md`): **shared bot** (default, free on SaaS) vs **custom bot name** (premium on SaaS via `IBillingTierService.AllowsCustomBotName`, always free + always custom on self-host). The OAuth flows themselves are owned by `identity-auth.md` (streamer + bot, progressive scopes); this spec only **sequences** them and reports status.
- **SaaS instant value:** on streamer-connect the bot joins chat immediately and responds to default-enabled built-ins (e.g. `!followage`) before any further config — setup completion is not a prerequisite for basic value.
- **AuthZ:** setup-status read is anonymous (no tenant yet); every *mutating* setup step requires the connected streamer principal (Broadcaster on their own channel) — first connect establishes that principal, subsequent steps gate on it. Self-host single-operator collapses to that one principal.
- Conventions: `NomNomzBot.*`, .NET 10, `Result<T>`, `Guid` keys, async-all-the-way, `StatusResponseDto<T>`, `[ApiVersion("1.0")]`.

---

## 1. Entities (schema deltas — apply to the living schema)

No new domain; small additive columns on existing tables (schema is a living artifact, one greenfield migration). Setup status is otherwise **derived** from existing state, not stored redundantly.

| Table | Schema ref | Delta |
|---|---|---|
| `DeploymentProfile` | P.12 | **add** `SetupCompletedAt timestamp Null` (null = setup incomplete; set once, monotonic). `DefaultGuidanceLevel string(10)` [VC:enum `novice`\|`expert`] already present per deployment-profile design; confirm/add. |
| `Channels` | A.2 | **confirm/add** the basics: `BotPrefix string(8)` (default `!`), `DefaultLanguage string(5)` [VC:enum `en`\|`nl`], `Timezone string(64)` (IANA, default `Etc/UTC`). If a `ChannelSettings` row already owns these, reference it instead — do not duplicate. |
| `UserPreferences` | (existing) | `GuidanceLevel string(10)` [VC:enum `novice`\|`expert`] — the **live** per-user value (seeded from `DeploymentProfile.DefaultGuidanceLevel`). Referenced, owned by identity-auth/platform. |

**Derived, not stored:** "streamer connected", "bot connected", "basics configured" are computed from `Channels` / `IntegrationConnections` (E.1) / `DeploymentProfile` at read time — only the terminal `SetupCompletedAt` marker is persisted.

**Read dependencies (owned elsewhere):** `IntegrationConnections` (E.1, streamer/bot OAuth state — identity-auth), `DeploymentProfile` (P.12 + `IDeploymentProfileService.Current` — platform-conventions), `BillingTier`/`TierLimit` (N.1 — `AllowsCustomBotName`), host-capability probe (platform-conventions §3.3).

---

## 2. Domain events

`NomNomzBot.Domain.Events`, `sealed record : DomainEventBase` (canonical base — inherits `EventId`/`BroadcasterId`/`OccurredAt`, never redeclared).

```csharp
namespace NomNomzBot.Domain.Events;

/// Raised when a setup step transitions to completed (audit + dashboard progress + SaaS analytics funnel).
public sealed record SetupStepCompletedEvent : DomainEventBase
{
    public required SetupStage Stage { get; init; }     // the step just completed
    public required SetupStage NextStage { get; init; } // resulting current stage
}

/// Raised once when the wizard finishes (SetupCompletedAt set). Drives "welcome to the dashboard" + funnel-complete.
public sealed record SetupCompletedEvent : DomainEventBase
{
    public required string DeploymentMode { get; init; } // saas | self_host_lite | self_host_full
    public required bool UsesCustomBot { get; init; }
}
```

Guidance-level changes are a `UserPreferences` update (identity-auth/platform owns that event), not re-emitted here. Streamer/bot connection events (`ChannelOnboardedEvent`, `BotAccountAuthorizedEvent`) are owned by `identity-auth.md §2` and consumed here to advance the state machine.

---

## 3. Service interfaces

`NomNomzBot.Application.Services.System`; impls in `NomNomzBot.Infrastructure/Services/System/`. Async, `Result`/`Result<T>`, repositories + `IUnitOfWork`.

### 3.1 `ISetupService` — the first-run state machine

```csharp
namespace NomNomzBot.Application.Services.System;

public interface ISetupService
{
    // The entry-gate probe. Anonymous-reachable. Computes the current stage from live state (no auth required to read
    // whether the instance is set up). On a fresh instance returns Stage=NeedsStreamerAuth.
    Task<Result<SetupStatusDto>> GetStatusAsync(CancellationToken cancellationToken = default);

    // Recommended first-run defaults for the wizard to pre-select: detected DeploymentMode, Docker-present →
    // guidance=expert + db=postgres else novice + sqlite, host-capability summary (cores/mem), custom-bot allowance.
    // Pure read; drives "pre-select, always overridable".
    Task<Result<SetupRecommendationDto>> GetRecommendationAsync(CancellationToken cancellationToken = default);

    // Step: persist the guidance level (Simple→novice / Advanced→expert). Writes DeploymentProfile.DefaultGuidanceLevel
    // AND seeds the acting user's UserPreferences.GuidanceLevel. No silent default — the caller must pass an explicit choice.
    Task<Result<SetupStatusDto>> SetGuidanceLevelAsync(Guid broadcasterId, GuidanceLevel level, CancellationToken cancellationToken = default);

    // Step: configure basics (self-host: confirm/switch DB provider before first migration; all: bot prefix, default
    // language, timezone). Validates IANA timezone + language enum + prefix length. Idempotent (re-runnable until complete).
    Task<Result<SetupStatusDto>> ConfigureBasicsAsync(Guid broadcasterId, ConfigureBasicsRequest request, Guid actingUserId, CancellationToken cancellationToken = default);

    // Step: choose the bot identity. shared → bind the platform bot; custom → require AllowsCustomBotName (SaaS premium /
    // self-host always allowed) then hand off to identity-auth's bot OAuth. Returns the bot-OAuth start URL when custom.
    Task<Result<BotIdentityChoiceResultDto>> ChooseBotIdentityAsync(Guid broadcasterId, BotIdentityChoice choice, Guid actingUserId, CancellationToken cancellationToken = default);

    // Terminal step: mark setup complete (sets DeploymentProfile.SetupCompletedAt, emits SetupCompletedEvent). Fails if a
    // required prior stage is unmet (fail-closed: cannot complete without a connected streamer). Idempotent (no-op if already complete).
    Task<Result<SetupStatusDto>> CompleteAsync(Guid broadcasterId, Guid actingUserId, CancellationToken cancellationToken = default);
}

public enum SetupStage { NeedsStreamerAuth = 0, ConnectMorePlatforms = 1, NeedsBotIdentity = 2, NeedsBasics = 3, ReadyToComplete = 4, Complete = 5 }
public enum GuidanceLevel { Novice, Expert }
public enum BotIdentityChoice { Shared, Custom }
```

**State-machine rule (fail-closed, monotonic):** `GetStatusAsync` computes `Stage` as the **lowest unmet** requirement — `NeedsStreamerAuth` (no `PlatformConnection` on the channel yet — the first login on **any** provider from `ILoginProviderRegistry` (Twitch/Kick/YouTube/X, `PRODUCT-ALIGNMENT.md` D2) creates the channel + its first connection) → `ConnectMorePlatforms` (**non-blocking**: offers the remaining providers as additional `PlatformConnection`s via `auth/identities/{provider}/link` + platform connect; "skip" advances, and the stage stays revisitable from Settings → Platforms) → `NeedsBotIdentity` (no bot bound / not chosen) → `NeedsBasics` (`SetupCompletedAt` null AND basics unset) → `ReadyToComplete` (all met, not yet completed) → `Complete` (`SetupCompletedAt` set). Steps may be revisited until `Complete`; `Complete` is terminal. The first platform connect is always first (it establishes the gating principal and the channel).

---

## 4. DTOs / contracts

`NomNomzBot.Application/DTOs/System/`. App JSON = Newtonsoft.

```csharp
namespace NomNomzBot.Application.DTOs.System;

public sealed record SetupStatusDto(
    SetupStage Stage,
    bool StreamerConnected,
    bool BotConnected,
    bool BasicsConfigured,
    bool IsComplete,
    string DeploymentMode,          // saas | self_host_lite | self_host_full
    string GuidanceLevel,           // novice | expert (current default)
    string? StreamerDisplayName,    // null until connected
    string? BotDisplayName);        // null until bound

public sealed record SetupRecommendationDto(
    string DeploymentMode,
    bool DockerDetected,
    GuidanceLevel RecommendedGuidance,     // expert if Docker else novice
    string RecommendedDbProvider,          // postgres if Docker else sqlite (self-host); fixed postgres on saas
    int HostCpuCores,
    int HostMemoryMb,
    bool CustomBotAllowed,                 // AllowsCustomBotName for this tier/profile
    string SharedBotLogin);                // the platform bot login offered as the default

public sealed record ConfigureBasicsRequest(
    string? DbProvider,             // self-host only: "postgres" | "sqlite"; ignored on saas
    string BotPrefix,               // 1–8 chars, default "!"
    string DefaultLanguage,         // "en" | "nl"
    string Timezone);               // IANA, validated

public sealed record BotIdentityChoiceResultDto(
    BotIdentityChoice Choice,
    string? BotOAuthStartUrl,       // non-null only when Custom (hand-off to identity-auth bot OAuth)
    string? BoundBotLogin);         // non-null when Shared (already bound) 
```

---

## 5. Controller endpoints

`SystemController` (`NomNomzBot.Api/Controllers/V1/`), `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/system")]`, responses `StatusResponseDto<T>`. This spec owns the **setup** surface of `SystemController`; `/health*` is the health-check middleware (platform-conventions, not a controller action) and `tts-voices` is `TtsController`'s (tts.md) — they are **not** redefined here.

| Route | Verb | Request | Response | Auth |
|---|---|---|---|---|
| `/system/setup-status` | GET | — | `StatusResponseDto<SetupStatusDto>` | **Anonymous** (the client entry-gate; reveals only setup progress, no secrets) |
| `/system/setup/recommendation` | GET | — | `StatusResponseDto<SetupRecommendationDto>` | Anonymous (first-run defaults; self-host LAN / SaaS pre-auth) |
| `/system/setup/guidance` | PUT | `{ level }` | `StatusResponseDto<SetupStatusDto>` | `[Authorize]` streamer principal |
| `/system/setup/basics` | PUT | `ConfigureBasicsRequest` | `StatusResponseDto<SetupStatusDto>` | `[Authorize]` streamer · `setup:write` |
| `/system/setup/bot-identity` | POST | `{ choice }` | `StatusResponseDto<BotIdentityChoiceResultDto>` | `[Authorize]` streamer · `setup:write` |
| `/system/setup/complete` | POST | — | `StatusResponseDto<SetupStatusDto>` | `[Authorize]` streamer · `setup:write` |

> The streamer/bot **OAuth login + callback** endpoints are owned by `identity-auth.md §5` (`AuthController`) — the wizard links to them and then polls `setup-status`; they are not re-declared here. New management action key **`setup:write`** (`management`, Broadcaster 40, Low, non-grantable) is added to `roles-permissions.md §7.1` (self-host single-operator is Broadcaster by definition).

---

## 6. Pipeline actions

**None.** Setup is an instance-lifecycle concern, not a per-command step.

---

## 7. DI registration

`AddSystemSetup(this IServiceCollection)` from `AddInfrastructure`.

| Interface | Impl | Lifetime | Notes |
|---|---|---|---|
| `ISetupService` | `SetupService` | Scoped | Reads `IDeploymentProfileService.Current` + host-capability probe; writes `DeploymentProfile`/`Channels`/`UserPreferences` via `IUnitOfWork`; emits events via `IEventBus`. |
| `IEventHandler<ChannelOnboardedEvent>` | `SetupAdvanceOnStreamerConnectHandler` | Scoped | Recomputes/advances stage when identity-auth reports a streamer connect (SaaS instant-value: ensures the bot-join + default built-ins fire). |
| `IEventHandler<BotAccountAuthorizedEvent>` | `SetupAdvanceOnBotConnectHandler` | Scoped | Advances stage when a custom bot finishes OAuth. |

No deployment-profile adapter pair — the setup flow is identical across profiles; only the *recommendations* differ (computed from the live profile + probe).

---

## 8. Dependencies

In-box + existing primitives only — no new third-party. `IDeploymentProfileService` + host-capability probe (platform-conventions), `IIntegrationService`/OAuth (identity-auth), `IBillingTierService.AllowsCustomBotName` (monetization-billing), `IEventBus`, `IUnitOfWork`, `TimeProvider` (for `SetupCompletedAt`).

---

## 9. Decisions (resolved)

- **Setup status is the single client entry-gate**, anonymous-readable, computed (lowest-unmet-stage), with one persisted terminal marker (`DeploymentProfile.SetupCompletedAt`). No redundant per-step state table.
- **One setup API, three presentations** (desktop/web/CLI) — surfaces render the same `ISetupService` flow; no surface-specific logic.
- **Guidance level is an explicit Simple/Advanced choice** (Docker-pre-selected, never silent), seeded to `DeploymentProfile.DefaultGuidanceLevel` and the live per-user `UserPreferences.GuidanceLevel`.
- **Bot identity choice is sequenced here but OAuth is owned by identity-auth**; custom-bot allowance gates on `AllowsCustomBotName` (SaaS premium / self-host free).
- **Fail-closed completion** — cannot mark complete without a connected streamer; streamer connect is always step one (establishes the gating principal).

---

<!-- merged-from: design/2026-06-16-roles-and-permissions.md | last change 2026-09-30 -->

# Roles & Permissions — Model (implemented)

Source: design dialogue 2026-06-16. Status: **implemented** — `spec/roles-permissions.md` is the implementable contract; this is the model record. Feeds Gate-2 (per-action authorization); pairs with tenant-resolution / Gate-1.

## Fundamental: opt-in / default-deny

**Every "allow someone to do X" is opt-in / default-deny.** Out of the box the bot applies **Twitch's own role rules** (a mod can do mod things, a VIP what VIPs do, etc.); *anything beyond Twitch's defaults requires explicit broadcaster opt-in.* This is the spine under everything below — the floors, per-action levels, `!permit`, and message-element gating all express it.

## Two axes — Twitch roles are not one ladder

They only overlap at **Moderator**:

- **Community standing** (chat badges; earned/granted): `Viewer → Subscriber → VIP → Artist → Moderator`. Gates **chat-command** usage + cosmetics. Sourced from chat tags / EventSub badges.
- **Channel management** (administer the channel): `Moderator → Editor → Broadcaster`. Gates the **dashboard / HTTP API** (Gate 2). Editor sourced from Helix `channels/editors`, not chat badges.

A Subscriber/VIP has community standing but **zero** management power — they never appear on the management ladder.

## Role reality-checks (vs the user's list)

- **Lead Moderator** — NOT a real Twitch role. Custom bot tier (a broadcaster-elevated mod). We define its powers.
- **Editor** — real Twitch role; for *management* it ranks **above** moderator. Fetched via Helix `channels/editors` (needs a sync/store), not chat badges.
- **Artist** — real but **cosmetic** (community honor ≈ VIP); no powers. Community axis only.
- **Staff** — Twitch **global employees**; not channel-grantable. Display badge only; excluded from authz.
- **Platform Admin** — our own role (`User.IsPlatformPrincipal` + Plane-C IAM), above broadcaster for cross-channel ops.

## Proposed model — single ordered `PermissionLevel`, used as a minimum-level gate

**Authz ladder (Gate 1 entry + Gate 2 per-action):**

| Level | Example minimum-level actions |
|---|---|
| Moderator | enter dashboard, timeout/ban, delete message |
| LeadModerator (custom) | manage other mods, bot config |
| Editor | edit stream title/game/tags, run ads |
| Broadcaster | integrations/tokens, billing, danger-zone, channel delete |

Order: `Moderator < LeadModerator < Editor < Broadcaster`.

> Platform / cross-tenant access is **not** a rung on this ladder — it lives in **Plane C — Platform IAM** below. (`User.IsAdmin` was replaced by `User.IsPlatformPrincipal` + Plane-C IAM.)

**Community ladder (chat commands + cosmetics):** `Everyone < Subscriber < VIP < Moderator < Broadcaster` — formalize the levels `ChatMessageHandler.HasPermission` already uses.

## Decisions / simplifications

- Mod vs Editor don't perfectly nest in real Twitch (different powers). We **decide** a linear trust order (`mod < editor`) for simplicity; add per-capability overrides only on real need (Rule of Three) — **no full capability matrix on day one.**
- Gate-1 (`ChannelAccessService.CanResolveTenantAsync`) admits any authenticated caller to any existing channel (pure entry); Gate-2 per-action keys enforce the `ManagementRole` there. Editor + LeadModerator are rungs of the `ManagementRole` ladder (editor sourced from the Helix editors sync + store).
- Each HTTP endpoint/action declares its required min level; the resolved caller's level for the channel must be ≥ it. This replaces the current "almost everything is just `[Authorize]`" gap.

## Per-action levels are configurable (with floors)

Each action ships a **default** min level, but the broadcaster can **override** it per channel (raise or lower). This is the permissions screen: a list of actions, each with a level dropdown.

The gate is **one ordered ladder** — `Everyone < Subscriber < VIP < Moderator < LeadModerator < Editor < Broadcaster` — and each action has a **default level** plus a **floor** below which the broadcaster cannot set it.

Resolution: `effectiveLevel(action, channel) = clamp(channelOverride[action] ?? default[action], floor[action], Broadcaster)`.

**Principle: protect where there is real danger, don't lock what's harmless.** The floor is set by *danger to the channel* (account / financial / security loss) and *TOS-violation risk* (public content that could get the channel struck) — not a flat two-tier:

- **Critical → floor = Broadcaster** (never lowerable): integrations / OAuth **tokens**, billing, channel delete, managing mods/roles. Account, money, or security harm.
- **TOS / reputation → floor = Editor** (default = floor, never lowerable): stream **title**, game, tags, CCL, language (`channel:title|game|tags|ccl|language:write` in `ActionDefinitionSeeder`) — anything published publicly *as the channel*. A viewer or VIP could put a slur in the title and get the **streamer's** channel suspended, so it floors at a vetted role (Editor).
- **Low danger → floor = VIP or Everyone** (broadcaster's call): polls, song requests, fun commands. Open to VIPs — or everyone — if the owner wants.

Defaults ship **higher** than the floor (sensible out-of-box, e.g. `music:config:read` defaults to Moderator with a VIP floor); the broadcaster tunes down to the floor, never below. Floor assignment is a per-action danger/TOS review.

Overrides are stored per channel; absent an override, the default applies.

## Individual grants (`!permit`) — per-user, on top of Twitch roles

The broadcaster (or a sufficiently-privileged role) can grant a *specific user* elevated access **without** them holding the Twitch badge. e.g. `!permit @ifillz mod` (whole role) or `!permit @ifillz channel:title:write` (one capability). ifillz stays VIP on Twitch but is treated as Mod (or title-capable) inside the bot.

- **Effective access = MAX(Twitch-badge role, bot role grants, individual capability grants).** Grants are stored per `(channel, user)`, decoupled from Twitch.
- Whole-role grant **or** single-capability grant. Companion `!unpermit`. Optionally **time-boxed** (e.g. this stream only) with expiry.
- **Guardrail 1 — Critical tier is never grantable** via `!permit` (tokens, billing, channel delete, managing mods/roles): broadcaster / IAM only. TOS and Low tiers are grantable.
  - So a trusted VIP *can* be handed `title:write` individually even though the global title floor is Editor — an explicit per-person trust decision, not a tier-wide lowering.
- **Guardrail 2 — no escalation above self:** a grantor can never grant a level/capability higher than their own.
- Who may issue `!permit` is itself a permission (default Broadcaster; lowerable to Editor).

## Plane C — Platform IAM (SaaS only)

A **separate** system for NoMercy Labs operators + service accounts running the SaaS — not streamers. Built on IAM principles: **least-privilege, default-deny, audited.** Distinct from the two per-channel planes (A community, B channel-management).

- **Fine-grained permissions** on platform resources: e.g. `tenant:read`, `tenant:suspend`, `tenant:access` (cross-tenant data), `billing:read` / `billing:refund`, `featureflag:write`, `audit:read`, `iam:manage`.
- **Roles = named permission bundles:** Support-Agent, Billing-Admin, Read-Only-Auditor, On-Call-Engineer, etc. Operators get only what the job needs.
- **Principals:** platform employees **and** machine service accounts (least-privilege identities for automation).
- **Cross-tenant access is gated + audited.** A support agent reading a tenant's data uses `tenant:access`, granted narrowly and logged every time (who / what / when / why). Consider time-boxed / break-glass elevation for the most sensitive ops. This is how "GDPR on every surface" is enforced for our **own** staff, not only tenants.
- **Replaced `User.IsAdmin`** with `User.IsPlatformPrincipal` + Plane-C IAM — a single boolean is too coarse for least-privilege.
- **Self-hosted: N/A.** One operator owns the box; Plane C collapses to "owner = full." SaaS-only, on the deployment-mode axis.

---

<!-- merged-from: design/2026-06-16-onboarding.md | last change 2026-09-30 -->

# Onboarding & First-Run — Design

**Status:** see the onboarding owner question in `SHORTCOMINGS-EXECUTION-PLAN.md`.

Source: design dialogue 2026-06-16 (decisions via Q&A). Replaces the deleted `setup.mjs`/deploy flow.

## Surface (graceful degradation)
- **Desktop user → the desktop app** (KMP) — the nicest path.
- **Browser / no desktop app → web wizard** (local page for self-host setup; signup for SaaS).
- **Headless Linux server → CLI** wizard.
- One onboarding logic, three presentations; pick the best available.

## Adaptive guidance level
- Auto-detect the environment, **pre-select the recommended option**, always let the user override.
- **Docker present = sophistication signal** → default to a more technical guidance level; no Docker → novice hand-holding.
- A global, **user-adjustable "guidance / info level"** (novice ↔ expert) tuning explanation density, tooltips, and defaults — across the **whole app**, not just onboarding. Elevate or downgrade anytime.

## DB / infra (self-host)
- Auto-detect Docker → recommend **Postgres + Docker** (pre-selected); else **SQLite, no Docker**. User confirms or switches. (Dual-DB deployment profile.)

## SaaS first-run value
- Connect Twitch → **the bot joins chat immediately**, responding to **default-enabled built-in commands** (e.g. `!followage` — every channel needs it). Instant out-of-box value; deeper config later.

## Bot identity (two-account model)
- **Shared bot** (the NomNomzBot account): default, frictionless, **free on SaaS**.
- **Custom bot name** (the user's own bot account): **premium on SaaS**, **free on self-host**.
- Built on the existing streamer-account + bot-account OAuth flow (progressive scopes).

---
