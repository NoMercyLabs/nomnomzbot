# Spec: integrations (Discord, OBS, Stream Deck, VTube Studio, webhooks, API)

> Merged on 2026-12-13 from 9 files. External integration specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/discord.md` (2026-09-30)
- `design/spec/obs-control.md` (2026-10-28)
- `design/spec/vtube-studio.md` (2026-09-30)
- `design/spec/stream-deck.md` (2026-09-30)
- `design/spec/streamdeck-plugin.md` (2026-09-30)
- `design/spec/webhooks.md` (2026-09-30)
- `design/spec/automation-api.md` (2026-09-30)
- `design/spec/marketplace.md` (2026-09-30)
- `design/2026-06-16-discord-notifications.md` (2026-09-30)

<!-- merged-from: design/spec/discord.md | last change 2026-09-30 -->

# Discord Subsystem — Interface Specification

**Status:** Implementable. Code from this directly.
**Scope:** Per-channel Discord guild link (both-opt-in handshake), encrypted bot token storage, notification rules (event → Discord channel → template), member opt-in roles, and the dispatch + dedupe log.
**Grounds:** locked schema `.claude/docs/design/2026-06-16-database-schema.md` §P.10; design `.claude/docs/design/2026-06-16-discord-notifications.md`; stack `.claude/docs/design/2026-06-16-stack-and-dependencies.md`; decisions `.claude/docs/design/2026-06-16-decisions-resolved.md`.

## Conventions inherited (binding)

- Namespace `NomNomzBot.*`. File-scoped namespaces, `Nullable` enabled, async all the way, `Result<T>` over exceptions/null.
- Surrogate PK `Id guid` via `Guid.CreateVersion7()` (UUIDv7), app-assigned at insert — never `Guid.NewGuid()`, never DB-default. **Append-only** dispatch table excepted (see §1).
- Tenant key `BroadcasterId guid` (FK→`Channels.Id`) on every table, denormalized onto every child; EF global query filter + Postgres RLS apply.
- External Discord ids (`GuildId`, `DiscordRoleId`, `DiscordMemberId`, channel ids, message ids) are `string(50)` **indexed attribute columns, never keys**.
- Soft-delete = `IsDeleted` predicate via `DeletedAt` (entities inherit `SoftDeletableEntity`); append-only carries `CreatedAt` only.
- Repository + `IUnitOfWork`; controllers never touch `DbContext`. Responses `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")]`.
- App JSON via **Newtonsoft.Json** (the `EmbedConfig` `[VC:JSON]` converter and all DTO bodies). Bot OAuth token persistence goes through `IIntegrationTokenVault` (`identity-auth.md` §3.4) — the canonical crypto-shred-ready vault over `ISubjectKeyService` + `IFieldCipher` (AES-256-GCM AEAD). **This subsystem never hand-rolls crypto and never touches `IFieldCipher`/`ISubjectKeyService` directly**; it calls the vault, which stores/returns/shreds the ciphertext. (The legacy `IEncryptionService` AES-CBC adapter is retired per `gdpr-crypto.md` §9 — do not target it.)

> **Replaces** the live `DiscordServerAuthorization` entity (int PK, `string(50) BroadcasterId`, ad-hoc `Status`/`ApprovedBy`) and the inline OAuth/persist logic in the former `IntegrationOAuthController.HandleDiscordCallback`. The OAuth callback now lives in `DiscordOAuthController` (same route) and delegates persistence to `IDiscordGuildService` (no behavior inline). All five P.10 tables are net-new on the guid/UUIDv7 rebuild.

---

## 1. Entities (locked schema — §P.10; do not redefine, reference only)

All entities live in `NomNomzBot.Domain.Entities`. Types/keys are **as locked in the schema**; restated here only as the field surface the owner binds against.

### `DiscordGuildConnection : SoftDeletableEntity` — both-opt-in handshake (supersedes `DiscordServerAuthorization`)
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GuildId string(50) Index`; `GuildName string(255) Null` **[PII-scrub]**; `BotInstalled bool`; `ServerConsentStatus string(20)` (`pending`|`approved`|`revoked`) [VC:enum]; `ApprovedByDiscordUserId string(50) Null` **[PII-hash]**; `ApprovedAt timestamp Null`; `StreamerEnabled bool`. **Unique** `(BroadcasterId, GuildId)`. Bot OAuth token is **not** a column here — it lives in `IntegrationTokens` (E.2) under an `IntegrationConnections` (E.1) row with `Provider='discord'`, `ProviderAccountId=GuildId`, `BroadcasterId` matching, crypto-shred-ready. The owning `IntegrationConnection.Id` (returned by `IIntegrationTokenVault.UpsertConnectionAsync`) is the persistence handle the service uses for `StoreTokensAsync` (write) and `RevokeConnectionAsync` (disconnect); it is resolved by the `(BroadcasterId, Provider='discord', ProviderAccountId=GuildId)` unique key, so no extra column is required on this entity.

### `DiscordNotificationConfig : SoftDeletableEntity` — one rule per (guild, trigger)
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GuildConnectionId guid FK→DiscordGuildConnection Index`; `TriggerType string(30) Index` (`go_live`|`new_clip`|`schedule`|`milestone`) [VC:enum]; `Enabled bool`; `TargetChannelId string(50)`; `PingRoleId guid FK→DiscordNotificationRole Null Index`; `MessageTemplate text Null`; `EmbedConfig text Null` **[VC:JSON]**; `MilestoneType string(20) Null`; `MilestoneThreshold int Null`; `ConfigSchemaVersion int` (default 1; upcast anchor for `EmbedConfig` — consumed on read by `IDiscordNotificationConfigService`, §3.2). **Unique** `(GuildConnectionId, TriggerType)`.

### `DiscordNotificationRole : SoftDeletableEntity` — per-streamer self-assign notify role
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `GuildConnectionId guid FK→DiscordGuildConnection Index`; `DiscordRoleId string(50) Index`; `RoleName string(255) Null`; `SelfAssignEnabled bool`; `DmEnabled bool` (default false; also DELIVER by DM, §11.1); `ButtonMessageId string(50) Null`; `ButtonChannelId string(50) Null`. **Unique** `(GuildConnectionId, DiscordRoleId)`.

### `DiscordMemberOptIn : SoftDeletableEntity` — who gets pinged
`Id guid PK`; `BroadcasterId guid FK→Channels Index`; `NotificationRoleId guid FK→DiscordNotificationRole Index`; `DiscordMemberId string(50) Index` **[PII-hash]**; `OptInSource string(20)` (`manual_role`|`command`|`button`) [VC:enum]; `OptedInAt timestamp`; `OptedOutAt timestamp Null`; `DmChannelId string(50) Null` (the member's DM channel, cached on first DM, §11.1). **Unique** `(NotificationRoleId, DiscordMemberId)`.

### `DiscordNotificationDispatch` — **[APPEND-ONLY]** dispatch + dedupe log
`Id guid PK` (UUIDv7, app-assigned; append-only carries `CreatedAt` only — no `UpdatedAt`/`DeletedAt`); `BroadcasterId guid FK→Channels Index`; `NotificationConfigId guid FK→DiscordNotificationConfig Index`; `TriggerType string(30)`; `DedupeKey string(255) Index`; `StreamId guid FK→Streams Null Index`; `PostedMessageId string(50) Null`; `Status string(20)` (`sent`|`failed`|`skipped_dupe`|`skipped`) [VC:enum]; `Error text Null`; `DispatchedAt timestamp Index`. **Unique** `(NotificationConfigId, DedupeKey)` — the DB-level dedupe guarantee: one post per go-live.

> **Dedupe key contract (as-built).** The unique `(NotificationConfigId, DedupeKey)` index is the guard: the first insert of a live key wins; a second insert of the same key is caught as a unique violation and recorded as `skipped_dupe` (no second post).
> - `go_live`: `go_live:{StartedAt UTC, ISO-8601 "O"}` — the stream-start instant (one row per stream session; the handler has no `StreamId` to hand, so `StreamId` is null).
> - `send_discord_notification` pipeline action: the `dedupe_key` param when set, otherwise `pipeline:{MessageId}` (or the `ExecutionId` when there is no message).
> - Personal DMs (§11.1): `{baseDedupeKey}:dm:{discordMemberId}` — one row per member.
> - Live role (§10): `live_role:{StartedAt UTC, "O"}`, kept on `DiscordLiveRoleConfig.AppliedDedupeKey`, not in this table.
> - **`skipped` status.** When the both-opt-in gate fails (`IsLinkActiveAsync` false) the dispatcher appends a `skipped` row and posts nothing. `skipped` and `skipped_dupe` rows carry a suffixed key `{key}#{status}:{ticks}` so the unique index admits them without colliding with the live key.
> - Only `go_live` has an automatic producer. `new_clip`, `schedule` and `milestone` rules can be stored and validated (milestone fields required iff `TriggerType=milestone`), but they dispatch only through the `send_discord_notification` action with the keys above; the earlier `clip:` / `schedule:` / `milestone:` key shapes have no producer.

> **Ping-role cardinality (schema C4):** the locked schema keeps `DiscordNotificationConfig.PingRoleId` as a **single nullable FK** — one ping role per rule. This spec implements exactly that. Multi-role tiered ping is outside this subsystem's surface: it is a distinct schema (`DiscordNotificationConfigRoles` join table) that this spec does not define, and is not built against this locked schema (see §9).

EF configurations go in `NomNomzBot.Infrastructure/Persistence/Configurations/Discord*Configuration.cs` (one per entity, replacing `DiscordServerAuthorizationConfiguration.cs`). `EmbedConfig` uses the hand-rolled `ValueConverter<DiscordEmbedDto, string>` + `ValueComparer` (Newtonsoft.Json) per stack §Persistence — **no `HasColumnType("jsonb")`**.

---

## 2. Domain events

All in `NomNomzBot.Domain.Events`, `sealed`, inherit the canonical `DomainEventBase` (platform-conventions.md §2.0 — `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt`). Published via `IEventBus`. Members are `required ... init`. Events **do not redeclare** `EventId` / `BroadcasterId` / `OccurredAt` — they add only their own payload fields; the publisher sets the inherited `Guid BroadcasterId` to the tenant the event belongs to.

> Tenant key on every event below is the inherited `Guid BroadcasterId` (matches widened `ITenantScoped`). Every Discord event here is tenant-scoped: the publishing service sets `BroadcasterId` to the owning channel — it is **never** left at the default `Guid.Empty`. Discord ids ride alongside as `string` where a handler needs them for the Discord API.

```csharp
namespace NomNomzBot.Domain.Events;

/// <summary>Published when a Discord guild reaches both-opt-in (server approved AND streamer enabled). Triggers notification-role / button provisioning.</summary>
// Publisher (IDiscordGuildService) sets inherited Guid BroadcasterId = the linked channel; tenant-scoped, never Guid.Empty.
public sealed record DiscordGuildLinkedEvent : DomainEventBase
{
    public required Guid GuildConnectionId { get; init; }
    public required string GuildId { get; init; }
    public required string GuildName { get; init; }
}

/// <summary>Published when a guild link is revoked by server admin OR disabled by streamer (no longer both-opt-in). Consumers stop dispatching to it.</summary>
// Publisher (IDiscordGuildService) sets inherited Guid BroadcasterId = the unlinked channel; tenant-scoped, never Guid.Empty.
public sealed record DiscordGuildUnlinkedEvent : DomainEventBase
{
    public required Guid GuildConnectionId { get; init; }
    public required string GuildId { get; init; }
    public required string Reason { get; init; } // "server_revoked" | "streamer_disabled" | "disconnected"
}

/// <summary>Published after a notification is posted to Discord (or deduped/failed). Mirrors the appended DiscordNotificationDispatch row for SignalR dashboard feed + audit.</summary>
// Publisher (IDiscordNotificationDispatcher) sets inherited Guid BroadcasterId = the dispatching channel; tenant-scoped, never Guid.Empty.
public sealed record DiscordNotificationDispatchedEvent : DomainEventBase
{
    public required Guid DispatchId { get; init; }
    public required Guid NotificationConfigId { get; init; }
    public required string TriggerType { get; init; }
    public required string DedupeKey { get; init; }
    public required string Status { get; init; } // "sent" | "failed" | "skipped_dupe" | "skipped"
    public string? PostedMessageId { get; init; }
    public string? Error { get; init; }
}

/// <summary>Published when a member self-assigns/removes a notify role (command/button/role sync). Drives opt-in count refresh.</summary>
// Publisher (IDiscordNotificationRoleService) sets inherited Guid BroadcasterId = the role's channel; tenant-scoped, never Guid.Empty.
public sealed record DiscordMemberOptInChangedEvent : DomainEventBase
{
    public required Guid NotificationRoleId { get; init; }
    public required string DiscordMemberId { get; init; }
    public required bool OptedIn { get; init; }
    public required string Source { get; init; } // "manual_role" | "command" | "button"
}
```

**Consumed (not owned)** by this subsystem's dispatch handler: `ChannelOnlineEvent` (existing, §`NomNomzBot.Domain.Events.ChannelOnlineEvent`) is the `go_live` trigger source. The handler `DiscordGoLiveNotificationHandler : IEventHandler<ChannelOnlineEvent>` lives in Infrastructure and calls `IDiscordNotificationDispatcher`.

---

## 3. Service interfaces

All interfaces in `NomNomzBot.Application.Contracts.Discord`. Implementations in `NomNomzBot.Infrastructure.Services.Discord`. All methods async, return `Result` / `Result<T>`, take `CancellationToken ct = default` last. `BroadcasterId` is `Guid` throughout.

### 3.1 `IDiscordGuildService` — both-opt-in handshake + connection lifecycle

```csharp
namespace NomNomzBot.Application.Contracts.Discord;

public interface IDiscordGuildService
{
    // Lists every guild link for the tenant (any consent state). Read-only; no side effects.
    Task<Result<IReadOnlyList<DiscordGuildConnectionDto>>> GetConnectionsAsync(
        Guid broadcasterId, CancellationToken ct = default);

    // Single connection by id, tenant-scoped. NOT_FOUND if absent or other-tenant.
    Task<Result<DiscordGuildConnectionDto>> GetConnectionAsync(
        Guid broadcasterId, Guid connectionId, CancellationToken ct = default);

    // Upserts the connection after the Discord bot-install OAuth callback: creates/updates the
    // (BroadcasterId,GuildId) row, sets BotInstalled=true and ServerConsentStatus per server approval,
    // and persists the bot OAuth token via IIntegrationTokenVault (identity-auth.md §3.4) in two steps —
    //   1. UpsertConnectionAsync(new UpsertConnectionDto(BroadcasterId, Provider:"discord",
    //      ProviderAccountId: oauth.GuildId, ProviderAccountName: oauth.GuildName, oauth.Scopes, ...)) → connectionId;
    //   2. StoreTokensAsync(connectionId, new StoreTokensDto(oauth.AccessToken, oauth.RefreshToken, AppToken:null, oauth.ExpiresAt), ct).
    // Records connectionId on the row (so Disconnect can find it). Side effect: if this completes both-opt-in,
    // publishes DiscordGuildLinkedEvent. ALREADY_EXISTS-safe (idempotent upsert; the vault upsert is idempotent too).
    Task<Result<DiscordGuildConnectionDto>> UpsertFromOAuthAsync(
        Guid broadcasterId, DiscordGuildOAuthResult oauth, CancellationToken ct = default);

    // Server-admin side of consent. Sets ServerConsentStatus=approved + ApprovedByDiscordUserId + ApprovedAt.
    // If StreamerEnabled already true → both-opt-in reached → publishes DiscordGuildLinkedEvent. Persists via IUnitOfWork.
    Task<Result> ApproveServerConsentAsync(
        Guid broadcasterId, Guid connectionId, string approvedByDiscordUserId, CancellationToken ct = default);

    // Server-admin revoke. Sets ServerConsentStatus=revoked. Breaks both-opt-in → publishes DiscordGuildUnlinkedEvent("server_revoked").
    Task<Result> RevokeServerConsentAsync(
        Guid broadcasterId, Guid connectionId, CancellationToken ct = default);

    // Streamer side of consent (the dashboard toggle). Sets StreamerEnabled.
    // true + server approved → both-opt-in → DiscordGuildLinkedEvent; false → DiscordGuildUnlinkedEvent("streamer_disabled").
    Task<Result> SetStreamerEnabledAsync(
        Guid broadcasterId, Guid connectionId, bool enabled, CancellationToken ct = default);

    // Full disconnect: soft-deletes the connection + its configs/roles (cascade soft-delete), revokes the bot
    // token via IIntegrationTokenVault.RevokeConnectionAsync(connectionId, "discord_disconnected", ct)
    // (soft-deletes IntegrationTokens, Status=revoked, best-effort provider-side revoke), publishes
    // DiscordGuildUnlinkedEvent("disconnected"). Idempotent.
    Task<Result> DisconnectAsync(
        Guid broadcasterId, Guid connectionId, CancellationToken ct = default);

    // True iff ServerConsentStatus=approved AND StreamerEnabled AND not soft-deleted. The single gate the
    // dispatcher checks before posting. No side effects.
    Task<Result<bool>> IsLinkActiveAsync(
        Guid broadcasterId, Guid connectionId, CancellationToken ct = default);
}
```

### 3.2 `IDiscordNotificationConfigService` — notification rules (event → channel → template)

```csharp
namespace NomNomzBot.Application.Contracts.Discord;

public interface IDiscordNotificationConfigService
{
    // All rules for one guild connection, tenant-scoped. Read-only.
    Task<Result<IReadOnlyList<DiscordNotificationConfigDto>>> GetConfigsAsync(
        Guid broadcasterId, Guid connectionId, CancellationToken ct = default);

    // Creates a rule for (GuildConnectionId, TriggerType). ALREADY_EXISTS if that pair exists (unique).
    // Validates: TargetChannelId non-empty; PingRoleId (if set) belongs to same connection; milestone fields
    // present iff TriggerType=milestone. Persists via IUnitOfWork; assigns Id via Guid.CreateVersion7().
    Task<Result<DiscordNotificationConfigDto>> CreateConfigAsync(
        Guid broadcasterId, Guid connectionId, CreateDiscordNotificationConfigRequest request, CancellationToken ct = default);

    // Updates an existing rule (Enabled, TargetChannelId, PingRoleId, MessageTemplate, EmbedConfig, milestone).
    // NOT_FOUND if absent/other-tenant. Re-validates as Create. Bumps UpdatedAt.
    Task<Result<DiscordNotificationConfigDto>> UpdateConfigAsync(
        Guid broadcasterId, Guid configId, UpdateDiscordNotificationConfigRequest request, CancellationToken ct = default);

    // Soft-deletes the rule (sets DeletedAt). NOT_FOUND if absent.
    Task<Result> DeleteConfigAsync(
        Guid broadcasterId, Guid configId, CancellationToken ct = default);

    // Renders MessageTemplate + EmbedConfig against sample data and returns the resolved preview WITHOUT
    // posting to Discord. Pure; used by the dashboard "preview" button. No state change.
    Task<Result<DiscordNotificationPreviewDto>> PreviewAsync(
        Guid broadcasterId, Guid configId, CancellationToken ct = default);
}
```

**`ConfigSchemaVersion` upcasting (binding — mirrors event-store §3.6 on the config side).** `ConfigSchemaVersion` is the per-row upcast anchor for the `[VC:JSON]` `EmbedConfig` blob (schema audit B4). `IDiscordNotificationConfigService` is its **only** consumer:

- A `const int CurrentEmbedConfigVersion = 1;` lives on the service (the single source of truth for the shape `DiscordEmbedDto` currently maps).
- On **read** (`GetConfigsAsync`, `PreviewAsync`, and any dispatcher fetch via the same loader path), when a row's `ConfigSchemaVersion < CurrentEmbedConfigVersion` the service forward-migrates (upcasts) the stored `EmbedConfig` JSON to the current shape **before** it deserializes to `DiscordEmbedDto`, chaining per-version upcast steps (`v1→v2→…`) until it reaches `CurrentEmbedConfigVersion`. Callers and the dispatcher only ever see the current shape.
- The upgraded row is **persisted on next write of that row** (`UpdateConfigAsync` writes `ConfigSchemaVersion = CurrentEmbedConfigVersion` alongside the new `EmbedConfig`, via `IUnitOfWork`); read paths are pure and never write. Old rows keep their stored version until then — never a bulk JSON data migration.
- **Additive changes do not bump the version.** Newtonsoft tolerates missing/extra members, so adding an optional `DiscordEmbedDto` field deserializes old rows with no upcaster and no version change. Only a **breaking** `EmbedConfig` reshape raises `CurrentEmbedConfigVersion` and adds the matching upcast step.

### 3.3 `IDiscordNotificationRoleService` — self-assign notify roles + opt-in management

```csharp
namespace NomNomzBot.Application.Contracts.Discord;

public interface IDiscordNotificationRoleService
{
    // All notify roles for a connection (with live opt-in counts). Read-only.
    Task<Result<IReadOnlyList<DiscordNotificationRoleDto>>> GetRolesAsync(
        Guid broadcasterId, Guid connectionId, CancellationToken ct = default);

    // Registers a Discord role as the per-streamer notify role. ALREADY_EXISTS if (GuildConnectionId,DiscordRoleId)
    // exists. Persists via IUnitOfWork. Does NOT post the button (see PostOptInButtonAsync).
    Task<Result<DiscordNotificationRoleDto>> CreateRoleAsync(
        Guid broadcasterId, Guid connectionId, CreateDiscordNotificationRoleRequest request, CancellationToken ct = default);

    // Updates RoleName / SelfAssignEnabled. NOT_FOUND if absent.
    Task<Result<DiscordNotificationRoleDto>> UpdateRoleAsync(
        Guid broadcasterId, Guid roleId, UpdateDiscordNotificationRoleRequest request, CancellationToken ct = default);

    // Soft-deletes the notify role. NOT_FOUND if absent. Side effect: configs referencing it via PingRoleId have
    // PingRoleId nulled (FK is Null-able) in the same transaction.
    Task<Result> DeleteRoleAsync(
        Guid broadcasterId, Guid roleId, CancellationToken ct = default);

    // Posts (or re-posts) the bot button message to ButtonChannelId via IDiscordBotGateway; records returned
    // ButtonMessageId on the role row. Members click the button to toggle the role.
    Task<Result<DiscordNotificationRoleDto>> PostOptInButtonAsync(
        Guid broadcasterId, Guid roleId, string buttonChannelId, CancellationToken ct = default);

    // Records a member's opt-in (idempotent upsert on (NotificationRoleId,DiscordMemberId)); sets OptedInAt,
    // clears OptedOutAt; assigns the Discord role via IDiscordBotGateway; publishes DiscordMemberOptInChangedEvent(true).
    Task<Result> OptInMemberAsync(
        Guid broadcasterId, Guid roleId, string discordMemberId, string source, CancellationToken ct = default);

    // Records opt-out: sets OptedOutAt; removes the Discord role via IDiscordBotGateway;
    // publishes DiscordMemberOptInChangedEvent(false). NOT_FOUND if no opt-in row.
    Task<Result> OptOutMemberAsync(
        Guid broadcasterId, Guid roleId, string discordMemberId, string source, CancellationToken ct = default);
}
```

### 3.4 `IDiscordNotificationDispatcher` — dispatch + dedupe (Infrastructure-internal, no controller)

```csharp
namespace NomNomzBot.Application.Contracts.Discord;

public interface IDiscordNotificationDispatcher
{
    // The core go-live/trigger path. For the matching enabled config(s) of the tenant+trigger:
    //  1. Gate: IsLinkActive (both-opt-in) — else append Status=skipped (no post).
    //  2. Atomic dedupe: insert DiscordNotificationDispatch with the computed DedupeKey; a unique-constraint
    //     violation on (NotificationConfigId,DedupeKey) → append Status=skipped_dupe, return Ok (no double post).
    //  3. Render template+embed, ping PingRole, post via IDiscordBotGateway.
    //  4. Persist outcome (PostedMessageId | Error, Status sent|failed) on the SAME appended row.
    //  5. Publish DiscordNotificationDispatchedEvent.
    // Returns the dispatch outcome. Never throws for a Discord-side failure (captured as Status=failed).
    Task<Result<DiscordDispatchOutcomeDto>> DispatchAsync(
        DiscordDispatchRequest request, CancellationToken ct = default);

    // Append-only dispatch history for a connection (paged), newest first. Read-only.
    Task<Result<PagedList<DiscordDispatchLogDto>>> GetDispatchLogAsync(
        Guid broadcasterId, Guid connectionId, int page, int pageSize, CancellationToken ct = default);
}
```

### 3.5 `IDiscordBotGateway` — Discord REST/gateway adapter (Infrastructure-internal; the only thing that talks to Discord)

```csharp
namespace NomNomzBot.Application.Contracts.Discord;

// All methods read the tenant's decrypted bot token by resolving the discord IntegrationConnection
// ((BroadcasterId, Provider="discord")) and calling IIntegrationTokenVault.GetAccessTokenAsync(connectionId, ct)
// per call (identity-auth.md §3.4) — never a cached plaintext token; a crypto-shredded DEK surfaces as Result.Failure.
public interface IDiscordBotGateway
{
    // Posts a channel message (optionally embed + role ping) using the tenant's decrypted bot token.
    // Returns the Discord message id. Failure → Result.Failure (caller records Status=failed); never throws.
    Task<Result<string>> PostMessageAsync(
        Guid broadcasterId, string targetChannelId, DiscordOutboundMessage message, CancellationToken ct = default);

    // Posts the role self-assign button message; returns its message id.
    Task<Result<string>> PostButtonMessageAsync(
        Guid broadcasterId, string targetChannelId, DiscordOptInButton button, CancellationToken ct = default);

    // Adds/removes a guild role on a member (member opt-in/out enforcement).
    Task<Result> AddMemberRoleAsync(
        Guid broadcasterId, string guildId, string discordMemberId, string discordRoleId, CancellationToken ct = default);
    Task<Result> RemoveMemberRoleAsync(
        Guid broadcasterId, string guildId, string discordMemberId, string discordRoleId, CancellationToken ct = default);
}
```

---

## 4. DTOs / contracts

All in `NomNomzBot.Application.Contracts.Discord`. `record` types; Newtonsoft.Json on the wire. Ids are `Guid`; Discord ids are `string`. Enum-like fields are `string` (matches `[VC:enum]` storage) — validated against the allowed sets in §1.

```csharp
namespace NomNomzBot.Application.Contracts.Discord;

// ── Guild connection ────────────────────────────────────────────────────────
public sealed record DiscordGuildConnectionDto(
    Guid Id, Guid BroadcasterId, string GuildId, string? GuildName,
    bool BotInstalled, string ServerConsentStatus, string? ApprovedByDiscordUserId,
    DateTime? ApprovedAt, bool StreamerEnabled, bool IsLinkActive,
    DateTime CreatedAt, DateTime UpdatedAt);

// Carried out of the OAuth callback into IDiscordGuildService.UpsertFromOAuthAsync.
public sealed record DiscordGuildOAuthResult(
    string GuildId, string? GuildName, string AccessToken, string? RefreshToken,
    DateTime? ExpiresAt, IReadOnlyList<string> Scopes, string? InstalledByDiscordUserId);

// ── Notification config ─────────────────────────────────────────────────────
public sealed record DiscordNotificationConfigDto(
    Guid Id, Guid GuildConnectionId, string TriggerType, bool Enabled,
    string TargetChannelId, Guid? PingRoleId, string? MessageTemplate,
    DiscordEmbedDto? EmbedConfig, string? MilestoneType, int? MilestoneThreshold,
    DateTime CreatedAt, DateTime UpdatedAt);

public sealed record CreateDiscordNotificationConfigRequest(
    string TriggerType, bool Enabled, string TargetChannelId, Guid? PingRoleId,
    string? MessageTemplate, DiscordEmbedDto? EmbedConfig,
    string? MilestoneType, int? MilestoneThreshold);

public sealed record UpdateDiscordNotificationConfigRequest(
    bool Enabled, string TargetChannelId, Guid? PingRoleId,
    string? MessageTemplate, DiscordEmbedDto? EmbedConfig,
    string? MilestoneType, int? MilestoneThreshold);

// EmbedConfig [VC:JSON] shape — persisted via Newtonsoft converter on DiscordNotificationConfig.EmbedConfig.
public sealed record DiscordEmbedDto(
    string? Title, string? Description, string? Color, string? ThumbnailUrl,
    string? ImageUrl, string? FooterText, IReadOnlyList<DiscordEmbedFieldDto>? Fields);
public sealed record DiscordEmbedFieldDto(string Name, string Value, bool Inline);

public sealed record DiscordNotificationPreviewDto(
    string RenderedContent, DiscordEmbedDto? RenderedEmbed, string? PingRoleMention);

// ── Notify role + opt-in ────────────────────────────────────────────────────
public sealed record DiscordNotificationRoleDto(
    Guid Id, Guid GuildConnectionId, string DiscordRoleId, string? RoleName,
    bool SelfAssignEnabled, bool DmEnabled, string? ButtonMessageId, string? ButtonChannelId,
    int OptInCount, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record CreateDiscordNotificationRoleRequest(
    string DiscordRoleId, string? RoleName, bool SelfAssignEnabled, bool DmEnabled = false);

public sealed record UpdateDiscordNotificationRoleRequest(
    string? RoleName, bool SelfAssignEnabled, bool DmEnabled = false);

public sealed record DiscordMemberOptInRequest(string DiscordMemberId, string Source);

// ── Dispatch ────────────────────────────────────────────────────────────────
public sealed record DiscordDispatchRequest(
    Guid BroadcasterId, string TriggerType, string DedupeKey, Guid? StreamId,
    IReadOnlyDictionary<string, string> TemplateData);

public sealed record DiscordDispatchOutcomeDto(
    Guid DispatchId, string Status, string? PostedMessageId, string? Error);

public sealed record DiscordDispatchLogDto(
    Guid Id, Guid NotificationConfigId, string TriggerType, string DedupeKey,
    Guid? StreamId, string? PostedMessageId, string Status, string? Error,
    DateTime DispatchedAt);

// ── Gateway value objects (Infrastructure-internal payloads) ─────────────────
public sealed record DiscordOutboundMessage(
    string Content, DiscordEmbedDto? Embed, string? PingRoleId);
public sealed record DiscordOptInButton(
    string MessageContent, Guid NotificationRoleId, string ButtonLabel);
```

`PagedList<T>` is the existing `NomNomzBot.Application.Common.Models.PagedList<T>` (already consumed by `BaseController.GetPaginatedResponse`).

---

## 5. Controller endpoints

Controller `DiscordController : BaseController` in `NomNomzBot.Api.Controllers.V1`.
`[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/channels/{channelId:guid}/discord")]`, `[Authorize]`, `[Tags("Discord")]`. Tenant `channelId` (`Guid`) is resolved/authorized by `TenantResolutionMiddleware` + `IChannelAccessService` (caller may act on that tenant). Responses `StatusResponseDto<T>` (success) or `PaginatedResponse<T>` (logs). All actions take `CancellationToken ct`.

**Role gate** — all routes are **management plane (Plane B)**. `[Authorize]` + tenant resolution yields only **Gate-1** (pure entry — any authenticated caller, channel must exist); it **cannot** distinguish the write floor from the read floor. The per-route floor is enforced in **Gate-2** by calling `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey, ct)` (roles-permissions.md §3.3) on the action key in the table's **Action key** column **before** the service call — returning `FORBIDDEN` (403) when the caller's resolved `ChannelMemberships.LevelValue` is below the action's effective level. Writes floor **`LeadModerator`** (level 20), reads (list/log/preview) floor **`Moderator`** (level 10), matching the design's "both sides consent; streamer/admin configures." The one exception is `discord:connection:write` (approve/revoke server consent, enable, disconnect): it touches the guild credential, so it floors **`Broadcaster`** (level 40, `609ae0fc2`), like every other identity/credential action. Member opt-in/out endpoints carry the **write** key (`LeadModerator`) — they push role changes into the guild; member self-service happens through the Discord button/command path, not this HTTP surface. Every floor is the action's seeded **default**; a broadcaster may raise it via `ChannelActionOverride` but not lower it past the seeded `FloorLevel`. The keys are seeded global `ActionDefinitions` (schema B.3) — see §7.

| # | Verb | Route (under base) | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|---|------|--------------------|-------------|--------------|--------------------|
| 1 | GET | `/connections` | — | `StatusResponseDto<IReadOnlyList<DiscordGuildConnectionDto>>` | management / Moderator · `discord:connection:read` |
| 2 | GET | `/connections/{connectionId:guid}` | — | `StatusResponseDto<DiscordGuildConnectionDto>` | management / Moderator · `discord:connection:read` |
| 3 | POST | `/connections/{connectionId:guid}/server-consent` | `ServerConsentRequest(string ApprovedByDiscordUserId)` | `StatusResponseDto<object>` | management / Broadcaster · `discord:connection:write` |
| 4 | DELETE | `/connections/{connectionId:guid}/server-consent` | — | `StatusResponseDto<object>` | management / Broadcaster · `discord:connection:write` |
| 5 | PUT | `/connections/{connectionId:guid}/streamer-enabled` | `StreamerEnabledRequest(bool Enabled)` | `StatusResponseDto<object>` | management / Broadcaster · `discord:connection:write` |
| 6 | DELETE | `/connections/{connectionId:guid}` | — | `StatusResponseDto<object>` (disconnect) | management / Broadcaster · `discord:connection:write` |
| 7 | GET | `/connections/{connectionId:guid}/configs` | — | `StatusResponseDto<IReadOnlyList<DiscordNotificationConfigDto>>` | management / Moderator · `discord:config:read` |
| 8 | POST | `/connections/{connectionId:guid}/configs` | `CreateDiscordNotificationConfigRequest` | `StatusResponseDto<DiscordNotificationConfigDto>` | management / LeadModerator · `discord:config:write` |
| 9 | PUT | `/configs/{configId:guid}` | `UpdateDiscordNotificationConfigRequest` | `StatusResponseDto<DiscordNotificationConfigDto>` | management / LeadModerator · `discord:config:write` |
| 10 | DELETE | `/configs/{configId:guid}` | — | `StatusResponseDto<object>` | management / LeadModerator · `discord:config:write` |
| 11 | GET | `/configs/{configId:guid}/preview` | — | `StatusResponseDto<DiscordNotificationPreviewDto>` | management / Moderator · `discord:config:read` |
| 12 | GET | `/connections/{connectionId:guid}/roles` | — | `StatusResponseDto<IReadOnlyList<DiscordNotificationRoleDto>>` | management / Moderator · `discord:role:read` |
| 13 | POST | `/connections/{connectionId:guid}/roles` | `CreateDiscordNotificationRoleRequest` | `StatusResponseDto<DiscordNotificationRoleDto>` | management / LeadModerator · `discord:role:write` |
| 14 | PUT | `/roles/{roleId:guid}` | `UpdateDiscordNotificationRoleRequest` | `StatusResponseDto<DiscordNotificationRoleDto>` | management / LeadModerator · `discord:role:write` |
| 15 | DELETE | `/roles/{roleId:guid}` | — | `StatusResponseDto<object>` | management / LeadModerator · `discord:role:write` |
| 16 | POST | `/roles/{roleId:guid}/button` | `PostOptInButtonRequest(string ButtonChannelId)` | `StatusResponseDto<DiscordNotificationRoleDto>` | management / LeadModerator · `discord:role:write` |
| 17 | POST | `/roles/{roleId:guid}/opt-in` | `DiscordMemberOptInRequest` | `StatusResponseDto<object>` | management / LeadModerator · `discord:optin:write` |
| 18 | POST | `/roles/{roleId:guid}/opt-out` | `DiscordMemberOptInRequest` | `StatusResponseDto<object>` | management / LeadModerator · `discord:optin:write` |
| 19 | GET | `/connections/{connectionId:guid}/dispatch-log?page=1&pageSize=25` | — | `PaginatedResponse<DiscordDispatchLogDto>` | management / Moderator · `discord:dispatch:read` |
| 20 | GET | `/connections/{connectionId:guid}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `discord:connection:read` (§11.3) |
| 21 | GET | `/connections/{connectionId:guid}/guild` | — | `StatusResponseDto<DiscordGuildInfoDto>` | management / Moderator · `discord:connection:read` (§11.2) |
| 22 | GET | `/connections/{connectionId:guid}/guild/roles` | — | `StatusResponseDto<IReadOnlyList<DiscordGuildRoleDto>>` | management / Moderator · `discord:role:read` (§11.2) |
| 23 | GET | `/connections/{connectionId:guid}/guild/channels` | — | `StatusResponseDto<IReadOnlyList<DiscordGuildChannelDto>>` | management / Moderator · `discord:connection:read` (§11.2) |
| 24 | GET | `/connections/{connectionId:guid}/guild/roles/assignable` | — | `StatusResponseDto<IReadOnlyList<DiscordAssignableRoleDto>>` | management / Moderator · `discord:role:read` (§11.2) |
| 25 | GET | `/connections/{connectionId:guid}/guild/channels/postable` | — | `StatusResponseDto<IReadOnlyList<DiscordPostableChannelDto>>` | management / Moderator · `discord:connection:read` (§11.2) |

Controller maps every `Result`/`Result<T>` through the existing `BaseController.ResultResponse(...)` overloads (which translate `ErrorCode` → HTTP). Request-DTO records 3, 5, 16 are declared on the controller (or in `Contracts.Discord` alongside the others).

> **Gate-2 action keys (`ActionDefinitions`, schema B.3 — `[GLOBAL, seed]`).** Eight keys gate this surface; all `Plane=management`, none grantable via `!permit` (`IsGrantableViaPermit=false` — Discord wiring is not a per-viewer capability). `FloorTier=low` throughout (config/operational, not ToS/Critical). Reads → `DefaultLevel`/`FloorLevel` = `Moderator(10)`; writes = `LeadModerator(20)`, except `discord:connection:write` = `Broadcaster(40)`:
> `discord:connection:read`(Moderator), `discord:connection:write`(Broadcaster), `discord:config:read`(Moderator), `discord:config:write`(LeadModerator), `discord:role:read`(Moderator), `discord:role:write`(LeadModerator), `discord:optin:write`(LeadModerator), `discord:dispatch:read`(Moderator). Register these rows in `DataSeeder` (§7) alongside the other subsystems' action-definition seeds; the controller enforces each via `IActionAuthorizationService.AuthorizeActionAsync(...)` on the matching key.

**OAuth (`DiscordOAuthController`, route prefix `api/v{version:apiVersion}`).** Discord is not an ordinary user-resource provider (it carries a guild authorization), so it is excluded from the generic descriptor-driven vaulted flow (`IntegrationOAuthController`) by design. Two routes, both `[AllowAnonymous]`:
- `GET /channels/{channelId}/integrations/discord/callback/start` — redirects to Discord's authorize page with scopes `bot guilds` and `integration_type=0` (guild install). The channel id and an optional loopback `redirect_uri` (desktop client; checked by `ClientRedirectPolicy`) are held server-side under a single-use CSRF state nonce (`IDiscordOAuthStateService`), never in the query string. A missing `discord.client_id` returns `PROVIDER_NOT_CONFIGURED`.
- `GET /integrations/discord/callback` — consumes the state nonce (missing, expired or forged state is rejected), exchanges the code, parses the token response into a `DiscordGuildOAuthResult` and calls `IDiscordGuildService.UpsertFromOAuthAsync`, which vaults the bot token through `IIntegrationTokenVault`. No persistence is done inline in the controller.

---

## 6. Pipeline actions

One action: `SendDiscordNotificationAction : ICommandAction` in `NomNomzBot.Infrastructure/Discord/PipelineActions/`, implementing the **single canonical `ICommandAction`** owned by `commands-pipelines.md` §3.13. Lets a command/event pipeline push a Discord post through the same dispatch path (with dedupe).

- **`ActionType`** = `"send_discord_notification"`; **`Category`** = the localized key `pipeline.category.discord`; **`Description`** = `pipeline.send_discord_notification.description` (translations live in the resource files, never in code).
- **Params (as-built)** — the action's `Fields`:
  - `trigger_type` (required; field kind `ResourceId`) — which notification rule to fire (`go_live`, `new_clip`, `schedule`, `milestone`).
  - `dedupe_key` (optional text) — overrides the default `pipeline:{MessageId}` (or `ExecutionId` when there is no message).

  There is no per-step connection, channel, template or embed param. The **matching enabled notification rule** for `trigger_type` supplies the target channel, message template, embed and ping role; the pipeline's resolved variables (plus `user.name` and `raw.message`) become the template data the dispatcher renders through `ITemplateResolver`.
- **Behavior:** builds a `DiscordDispatchRequest(BroadcasterId, trigger_type, dedupeKey, StreamId: null, templateData)` from the execution context and calls `IDiscordNotificationDispatcher.DispatchAsync`, which dispatches to every enabled rule of that trigger across the channel's linked guilds and returns the last outcome. `ActionResult.Success(postedMessageId)` on `sent` / `skipped` / `skipped_dupe`; `ActionResult.Failure(reason)` when no enabled rule exists (`NOT_FOUND`) or the outcome is `failed`. Does not stop the pipeline.

Registered as `services.AddTransient<ICommandAction, SendDiscordNotificationAction>();` alongside the other pipeline actions in §7. The pipeline builder renders it under the Discord category; `trigger_type` is picked from the channel's stored rules.

---

## 7. DI registration

In `NomNomzBot.Infrastructure.DependencyInjection.AddInfrastructure(...)`, after the music/integration block:

```csharp
// Discord — guild link, notification rules, dispatch + dedupe
services.AddScoped<IDiscordGuildService, DiscordGuildService>();
services.AddScoped<IDiscordNotificationConfigService, DiscordNotificationConfigService>();
services.AddScoped<IDiscordNotificationRoleService, DiscordNotificationRoleService>();
services.AddScoped<IDiscordNotificationDispatcher, DiscordNotificationDispatcher>();

// Discord REST/gateway adapter (typed HttpClient with resilience, like the Twitch/Spotify clients)
services.AddHttpClient("discord").AddDiscordResilienceHandler();
services.AddScoped<IDiscordBotGateway, DiscordRestBotGateway>();

// Pipeline action
services.AddTransient<ICommandAction, SendDiscordNotificationAction>();
```

- **Lifetimes:** all services **scoped** (consume `IApplicationDbContext`/`IUnitOfWork`, matching `IChannelService`, `IMusicConfigService`, etc.). `IDiscordBotGateway` scoped (resolves per-tenant token per call). Pipeline action **transient** (stateless), matching the other actions.
- **Event handler:** `DiscordGoLiveNotificationHandler : IEventHandler<ChannelOnlineEvent>` in Infrastructure is auto-registered by the existing `RegisterEventHandlers(...)` assembly scan — **no manual line**.
- **Consumed, registered elsewhere (no Discord-side registration):** `IActionAuthorizationService` (roles-permissions.md §7 — Gate-2 per-action authorization, injected into `DiscordController`) and `IIntegrationTokenVault` (identity-auth.md §7 — bot-token vault, injected into `DiscordGuildService` + `DiscordRestBotGateway`). Both are constructor-injected; this subsystem adds no registration line for them.
- **Deployment-profile adapter variants** (chosen by DI per `DeploymentProfile`, no new switch in business code):
  - **Token vault:** the bot token is read/written through `IIntegrationTokenVault` (identity-auth.md §3.4; registered by identity-auth §7 — **no Discord-side registration**). Discord code calls only `UpsertConnectionAsync`/`StoreTokensAsync`/`GetAccessTokenAsync`/`RevokeConnectionAsync`; the underlying KEK custody adapter (`local_aes` lite, in-box AES-GCM vs `kms_envelope` SaaS, Azure Key Vault) lives in `gdpr-crypto.md` and is selected there, invisible to this subsystem.
  - **Dispatch dedupe under multi-instance SaaS:** dedupe correctness comes from the DB unique constraint `(NotificationConfigId, DedupeKey)` (works on both SQLite-lite and Postgres-SaaS — no `IRunOnceGuard` needed; the unique index *is* the guard). The go-live handler stays idempotent because a duplicate insert resolves to `skipped_dupe`.
  - **DbProvider:** `DiscordNotificationDispatch.Id` is UUIDv7 app-assigned (not identity), so the append-only table is provider-portable across SQLite/Postgres with no sequence dependency.
  - No `discord` HttpClient in the lite profile is special-cased — the gateway is identical; only the token-vault branch differs.

EF configurations registered through `AppDbContext.OnModelCreating` (apply-from-assembly), replacing `DiscordServerAuthorizationConfiguration`. New `DbSet`s on `IApplicationDbContext` / `AppDbContext`: `DiscordGuildConnections`, `DiscordNotificationConfigs`, `DiscordNotificationRoles`, `DiscordMemberOptIns`, `DiscordNotificationDispatches` (the old `DiscordServerAuthorizations` set is removed).

**Seeding (`[GLOBAL, seed]`):** the eight Discord `ActionDefinitions` rows from §5 (`discord:connection:read|write`, `discord:config:read|write`, `discord:role:read|write`, `discord:optin:write`, `discord:dispatch:read`) are added to the existing `DataSeeder` alongside the other subsystems' action-definition seeds (TTS/stream-admin/eventsub pattern) — `Plane=management`, `FloorTier=low`, `IsGrantableViaPermit=false`, `DefaultLevel`/`FloorLevel` = 10 (reads) / 20 (writes), except `discord:connection:write` = 40. These are reference data, not per-channel rows; a fresh channel resolves them through `IActionAuthorizationService` with no Discord-specific seeding.

---

## 8. Dependencies (stack-doc libs used)

- **Microsoft.EntityFrameworkCore** (+ profile provider `Npgsql.EntityFrameworkCore.PostgreSQL` / `Microsoft.EntityFrameworkCore.Sqlite`) — entities, repositories, the `(NotificationConfigId, DedupeKey)` unique-index dedupe, EF named query filters (soft-delete + tenant).
- **Newtonsoft.Json** — app JSON: the `EmbedConfig` `[VC:JSON]` `ValueConverter` and all request/response DTO bodies (project rule: Newtonsoft for app JSON).
- **Microsoft.Extensions.Http.Resilience** (Polly engine) — retry/circuit-breaker/timeout on the `discord` typed `HttpClient`, via a `DiscordRestBotGateway` `DelegatingHandler` honoring Discord's `Retry-After` (same pattern as the Twitch resilience handler). No third-party Discord SDK — the gateway is a hand-rolled REST client over `IHttpClientFactory` + `System.Text.Json` for Discord's own wire format (Twitch precedent: hand-rolled beats a stale SDK).
- **`IIntegrationTokenVault`** (identity-auth.md §3.4; owned + registered there) — the only path this subsystem uses to store/read/revoke the bot OAuth token. The underlying AES-256-GCM AEAD + DEK lifecycle (`IFieldCipher` / `ISubjectKeyService`, in-box `System.Security.Cryptography`) is owned by `gdpr-crypto.md`; this subsystem consumes the vault, never the crypto primitives, and never pulls a crypto package itself.
- **In-box** `IEventBus` (existing), `IHttpClientFactory`, `ILogger` + `[LoggerMessage]` source-gen + OpenTelemetry (PII discipline: never log tokens, member ids, or message bodies).

No new third-party dependency is introduced by this subsystem.

---

## 9. Decisions (resolved)

- **Ping-role cardinality (schema C4).** `DiscordNotificationConfig.PingRoleId` is a single nullable FK — one ping role per rule — and this subsystem is built against exactly that. Tiered notifications (a different ping role per milestone tier) are a separate schema and a separate spec: they require a `DiscordNotificationConfigRoles` join table, which the locked schema does not define and this spec does not introduce. The implementation targets the single `PingRoleId` FK.

---

## 10. Live-role extension — "currently live" Discord role (as built)

**Scope:** while a streamer's channel is live, the bot holds a configured Discord role on the streamer's own guild member; the role is removed the moment the channel goes offline. Net-new entity, service, two event handlers, and a startup reconciler on top of §1–§7 above; consumes the same `DiscordGuildConnection` both-opt-in link and the same `IDiscordBotGateway`.

### 10.1 `DiscordLiveRoleConfig : SoftDeletableEntity, ITenantScoped`

`Id guid PK`; `BroadcasterId guid FK→Channels` — the streamer whose live state drives the role; `GuildConnectionId guid FK→DiscordGuildConnection` — the both-opt-in link (§1) this rule targets; only an **active** link (both consent flags true, checked live via `IDiscordGuildService.IsLinkActiveAsync`) is honored, so a channel can never drive a role in a guild it has no accepted link to; `RoleId string(50)` — the "currently live" Discord role snowflake, an indexed attribute, never a key; `DiscordMemberId string(50)` — the streamer's own Discord member snowflake inside the guild, entered by the streamer (there is no automatic Twitch-account-to-Discord-account link); `Enabled bool`; `IsCurrentlyApplied bool` — true while the role is believed applied, the idempotency + reconciliation flag; `AppliedDedupeKey string(64)? Null` — the dedupe discriminator of the online event that last applied the role (mirrors the go-live handler's per-session key: a duplicate online event for the same stream session is a no-op, not a second Discord call). **Unique** `(BroadcasterId, GuildConnectionId)`.

A friend's channel gets its **own** `DiscordLiveRoleConfig` row against its **own** `DiscordGuildConnection` into the same guild — the consent model is identical to §1's guild link: guild-admin approval (`ServerConsentStatus="approved"`) **and** the friend's own `StreamerEnabled=true`, both required before any role call is made.

EF configuration: `DiscordLiveRoleConfigConfiguration` in `NomNomzBot.Infrastructure/Discord/Persistence/`. Carried in both migration assemblies (`NomNomzBot.Infrastructure/Platform/Persistence/Migrations` and `NomNomzBot.Migrations.Sqlite/Migrations`, `AddDiscordLiveRoleConfig`).

### 10.2 `IDiscordLiveRoleService` (`NomNomzBot.Application.Contracts.Discord`; impl `DiscordLiveRoleService` in Infrastructure)

```csharp
public interface IDiscordLiveRoleService
{
    // Applies every enabled, actively-linked live-role rule for the channel that just went online.
    // dedupeKey mirrors the go-live handler's per-session key — a repeat for the same session is
    // skipped, not re-applied.
    Task ApplyForOnlineAsync(Guid broadcasterId, string dedupeKey, CancellationToken ct = default);

    // Removes the role for every currently-applied live-role rule of the channel that just went
    // offline, regardless of its current Enabled flag (a disabled-mid-stream rule still gets cleaned up).
    Task RemoveForOfflineAsync(Guid broadcasterId, CancellationToken ct = default);

    // Startup self-heal: clears (removes the Discord role + resets state for) every rule whose
    // IsCurrentlyApplied is stale against its channel's actual IsLive.
    Task ReconcileStaleAsync(CancellationToken ct = default);
}
```

**`ApplyForOnlineAsync`** — for every enabled config on the broadcaster: skip if already applied under the same `dedupeKey` (idempotent); resolve the link via `IDiscordGuildService.IsLinkActiveAsync` and skip (logged, not thrown) if it is not active; call `IDiscordBotGateway.ValidateRoleAssignableAsync` and skip on failure (see §10.4); call `IDiscordBotGateway.AddMemberRoleAsync` and skip on failure; on success set `IsCurrentlyApplied=true`, `AppliedDedupeKey=dedupeKey`. Every skip is a `LogWarning`, never a thrown exception — a Discord-side failure must never disturb the live flow.

**`RemoveForOfflineAsync`** — removes the role for every config on the broadcaster with `IsCurrentlyApplied=true` (via the shared `RemoveOneAsync` helper), independent of `Enabled` — a rule disabled mid-stream still gets its role cleaned up.

**`RemoveOneAsync`** (private, shared by remove-on-offline and reconciliation) — if the `DiscordGuildConnection` row itself is gone (unlinked/disconnected), there is nothing left to call Discord against: local state is cleared (`IsCurrentlyApplied=false`, `AppliedDedupeKey=null`) and the call returns. Otherwise it calls `IDiscordBotGateway.RemoveMemberRoleAsync`; a `DISCORD_NOT_FOUND` failure (the member no longer has the role, or left the guild) is treated as success and clears local state; any other failure is logged and **`IsCurrentlyApplied` is left `true`** so the next offline event or reconciliation pass retries the removal.

**`ReconcileStaleAsync`** — joins every `IsCurrentlyApplied=true` config against its `Channel.IsLive`; any config whose channel is **not** live is stale (a missed `stream.offline` event — bot restart/crash between online and offline) and is cleared through `RemoveOneAsync`.

### 10.3 Event handlers (`NomNomzBot.Infrastructure.Discord.EventHandlers`)

- **`DiscordLiveRoleOnlineHandler : IEventHandler<ChannelOnlineEvent>`** — builds `dedupeKey = $"live_role:{StartedAt.UtcDateTime:O}"` (the stream-start instant, same session-scoping shape as `DiscordGoLiveNotificationHandler`'s dedupe) and calls `ApplyForOnlineAsync`. Mirrors the go-live notification handler's shape exactly: best-effort, wraps the call in `try/catch (Exception ex) when (ex is not OperationCanceledException)` and logs a warning rather than letting a Discord failure propagate into the online-event pipeline.
- **`DiscordLiveRoleOfflineHandler : IEventHandler<ChannelOfflineEvent>`** — calls `RemoveForOfflineAsync`, same best-effort try/catch shape. If this event is ever missed, `DiscordLiveRoleReconciliationHostedService` clears the stranded role on next startup.

Both handlers no-op on `BroadcasterId == Guid.Empty` and are auto-registered by the existing `RegisterEventHandlers(...)` assembly scan (§7) — no manual DI line.

### 10.4 `IDiscordBotGateway.ValidateRoleAssignableAsync` — actionable failure modes

`Task<Result> ValidateRoleAssignableAsync(Guid broadcasterId, string guildId, string roleId, CancellationToken ct = default)` (declared alongside `GetAssignableGuildRolesAsync` in §3.5's `IDiscordBotGateway`; both share the private `EvaluateRoleAssignability` check against the bot's resolved role context — never reimplemented a second time). Reads the target role from the guild's role list (`DISCORD_NOT_FOUND` if it no longer exists), then evaluates two real Discord permission-bit failure modes against the bot's own resolved guild-member state:

1. **Bot missing Manage Roles** — the bot's combined role permissions do not include Discord's Manage Roles bit (`1 << 28`). `Result.Failure` code `DISCORD_MISSING_MANAGE_ROLES`, message: *"The bot needs the Manage Roles permission in this Discord server to manage the live role. Grant Manage Roles to the bot's role in Server Settings > Roles."*
2. **Bot's highest role at or below the target role** — the bot's highest role `Position` is `<=` the target role's `Position` (Discord's role hierarchy: a bot can only assign roles strictly below its own highest role). `Result.Failure` code `DISCORD_ROLE_HIERARCHY`, message: *"The bot's role must be above '{RoleName}' in Server Settings > Roles for the bot to apply or remove the live role."*

Both messages name the exact Discord Server Settings screen the streamer needs to fix, not a bare error code. `ApplyForOnlineAsync` calls this validation before every `AddMemberRoleAsync` and skips (logged) on either failure — a misconfigured guild never throws, it just fails to apply and says why.

### 10.5 Startup reconciliation

`DiscordLiveRoleReconciliationHostedService : IHostedService` runs once on startup, gated by `IRunOnceGuard.TryAcquireAsync("discord-live-role-reconcile", TimeSpan.FromMinutes(5), ct)` — the same lease seam `SongRequestQueueRestoreHostedService` uses — so a zero-downtime blue/green overlap (two API instances starting against one database) does not double the removal calls. When the lease is acquired it calls `IDiscordLiveRoleService.ReconcileStaleAsync`; when another instance already holds it, this instance no-ops for the startup.

---

## 11. Shipped extensions (as built)

Features built on top of §1–§10; each consumes the same both-opt-in `DiscordGuildConnection` link and the same `IDiscordBotGateway`.

### 11.1 Personal DM opt-in delivery

A notify role can also deliver by direct message (decided 2026-07-17). `DiscordNotificationRole.DmEnabled` (default `false`) is set through `CreateDiscordNotificationRoleRequest` / `UpdateDiscordNotificationRoleRequest` and returned on `DiscordNotificationRoleDto`.

After a rule's channel post, `DiscordNotificationDispatcher` fans out DMs when the rule's `PingRoleId` role has `DmEnabled`: every member with an active opt-in (`OptedOutAt` null) receives the rendered notification (content + embed, no role ping) as a DM.
- The DMs are an independent output of the same dispatch — a channel failure never blocks them, and a DM failure never fails the channel post.
- Sequential, best-effort per member. Each DM is its own append-only `DiscordNotificationDispatch` row keyed `{baseDedupeKey}:dm:{discordMemberId}`, so a re-dispatch is a per-member no-op (the unique index rejects the repeat).
- The member's DM channel is opened with `IDiscordBotGateway.OpenDmChannelAsync` and cached on `DiscordMemberOptIn.DmChannelId`, so the next go-live skips the open call. A member with DMs closed is recorded as a `failed` row with the Discord reason; the fan-out continues with the next member.

### 11.2 Guild directory (live pickers)

`IDiscordGuildDirectoryService` (`Contracts.Discord`; impl `DiscordGuildDirectoryService`) proxies the linked guild's live data to the dashboard pickers. Nothing is persisted. Backed by the gateway reads `GetGuildAsync`, `GetGuildRolesAsync`, `GetGuildChannelsAsync`, `GetAssignableGuildRolesAsync`, `GetPostableGuildChannelsAsync`.

| Method | Route (§5 rows 21–25) | Returns |
|---|---|---|
| `GetGuildAsync` | `/guild` | `DiscordGuildInfoDto(Id, Name, Icon, Description)` |
| `GetGuildRolesAsync` | `/guild/roles` | `DiscordGuildRoleDto(Id, Name, Color, Position, Managed, Mentionable, Permissions)` |
| `GetGuildChannelsAsync` | `/guild/channels` | `DiscordGuildChannelDto(Id, Name, Type, ParentId, Position)` |
| `GetAssignableGuildRolesAsync` | `/guild/roles/assignable` | the role list plus `CanAssign`, `UnavailableReasonCode`, `UnavailableReason` per role (S055c) |
| `GetPostableGuildChannelsAsync` | `/guild/channels/postable` | the channel list plus `CanPost`, `UnavailableReasonCode`, `UnavailableReason` per channel (honors per-channel permission overwrites, not just guild-level ones) |

The assignable and postable reads fail with `DISCORD_LINK_INACTIVE` when the both-opt-in handshake is not fully active — distinct from an empty list and from a per-item "the bot cannot use this one". The per-role reason reuses the §10.4 checks (`DISCORD_MISSING_MANAGE_ROLES`, `DISCORD_ROLE_HIERARCHY`).

### 11.3 Disconnect blast radius

`GET /connections/{connectionId:guid}/blast-radius` (`discord:connection:read`, `[DestructiveAction(HasCountedBlastRadius = true)]`) returns `StatusResponseDto<BlastRadiusDto>` from `IDiscordGuildService.GetDisconnectBlastRadiusAsync`: what STOPS WORKING on disconnect, counted, not just the rows removed. Categories (a zero-count category is omitted): `DiscordNotificationRules` (rules on the connection), `DiscordRoleButtons` (notify roles on the connection), `PipelineSteps` (pipeline steps of type `send_discord_notification`, with the pipeline names; the count is flagged as a MINIMUM when some references can only be resolved at run time). `NOT_FOUND` when the connection is absent or another tenant's. The dashboard calls it and renders the result before the disconnect confirm (`DELETE /connections/{connectionId:guid}`, also `[DestructiveAction(HasCountedBlastRadius = true)]`).

### 11.4 Interactions endpoint

`POST /api/v1/discord/interactions` (`DiscordInteractionsController`) is the URL registered as the application's **Interactions Endpoint URL** in the Discord Developer Portal. `[AllowAnonymous]` with the anonymous rate-limit policy — Discord calls it unauthenticated, and security is the mandatory Ed25519 check:
- `IDiscordInteractionVerifier` verifies `X-Signature-Ed25519` over `X-Signature-Timestamp` + the **raw body bytes** against the application public key `Discord:PublicKey` (32-byte hex). The body is read straight off the request stream (no model binding), so the signature covers exactly what Discord sent.
- Missing headers or a bad signature answer **401** before the body is parsed (Discord probes with invalid signatures at registration and afterwards). An unconfigured `Discord:PublicKey` answers **503** (feature not configured, never a crash). A body over 256 KiB answers **413**.
- `IDiscordInteractionService.HandleAsync` routes the verified payload: `PING` (1) -> `PONG` (`{"type":1}`); `MESSAGE_COMPONENT` (3) with `custom_id` `notify_optin:{roleId:N}` (the id the gateway stamps on the posted opt-in button, §3.3) -> toggles the clicking member's opt-in through `IDiscordNotificationRoleService` with source `button` and answers with an ephemeral message (type 4, flags 64). An unknown interaction type or `custom_id` gets an ephemeral "not supported" reply, never an error status; only an unparseable body fails (`VALIDATION_FAILED`). The response JSON is returned verbatim within Discord's 3-second deadline.
- The webhook is app-level (no tenant context): the tenant is resolved FROM the role row the `custom_id` names.

### 11.5 `!discord` invite command

`DiscordInviteBuiltin` (builtin key `discord`, default cooldown 30 s, minimum permission level 0) replies with a live invite link to the channel's linked server. There is no stored invite URL anywhere in the schema, so it builds a real one on demand: the first connection whose `IsLinkActive` is true, the first channel the bot can post in (`GetPostableGuildChannelsAsync`), then `IDiscordBotGateway.CreateChannelInviteAsync` (a permanent invite; Discord's own de-dupe reuses an existing one). Every failure mode degrades to an honest reply through a personality response slot — `Discord.NotConnected` (no active link) or `Discord.Unavailable` (no postable channel, or the Discord call failed); it never fabricates an invite.

### 11.6 Pipeline option providers

`DiscordChannelOptionProvider` (`PipelineActionFieldKind.DiscordChannel`) and `DiscordRoleOptionProvider` (`DiscordRole`) back the rich pickers for pipeline step fields (S-RICH-PICKERS), so a step never asks for a bare snowflake id. Both resolve the tenant's active guild link through the shared `DiscordGuildOptionProviderBase` (approved AND `StreamerEnabled`) and read the live lists through `IDiscordGuildDirectoryService`. Channels are ordered by position, searchable by name, with `SecondaryText` = the channel type plus its parent category; roles carry their colour (hex) and whether they are mentionable. With no active link the provider answers `PipelineOptionListResult.Unavailable("No active Discord server link for this channel — link and enable a server in the Discord integration settings.")`; a Discord read failure answers `Unavailable` with the reason. Only real Discord data is shown, never a fabricated label.

---

<!-- merged-from: design/spec/obs-control.md | last change 2026-10-28 -->

# Interface Specification — OBS Control Subsystem

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** OBS WebSocket v5 protocol (`obsproject/obs-websocket` `docs/generated/protocol.md`, RPC version 1 — verified surface); locked schema `2026-06-16-database-schema.md` (Domain P; `Channels.OverlayToken` A.2 pattern); platform `platform-conventions.md` (`IDeploymentProfileService.Current`, `ICacheService`, `IEventBus`); pipeline `commands-pipelines.md` (`ICommandAction` with `PipelineExecutionContext` / `ActionDefinition` / `ActionResult` §3.13; OBS events ride the event-response executor); crypto `gdpr-crypto.md` (`IFieldCipher` AEAD); realtime `frontend.md` §3.2 (`OBSRelayHub` `/hubs/obs`, Redis backplane on SaaS); roles `roles-permissions.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`/`PaginatedResponse<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; UUIDv7 `Guid` PKs; `BroadcasterId` `Guid`; soft-delete filter; PolyForm Noncommercial header on every source file.

> **Why.** Driving OBS from chat/redemptions/events — scene switches, mute/volume, filters, recording, replay-buffer clips, media playback, hotkeys — **and reacting to OBS events** ("when I switch to BRB, pause song requests", "when recording starts, post a message") is the core of Streamer.bot / Mix It Up, and is mandated by the project rule *"mirror the full external-API manage surface."* OBS WebSocket v5 exposes ~100 requests and a rich event stream; this subsystem covers the whole surface (16 curated typed actions for the common ops + 3 generic pass-through actions for the rest), exposes OBS **events as event-response triggers**, and does so reliably over both transports (direct socket and browser-source bridge).

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Two transports, selected per channel by `ObsConnection.Mode` (`ObsTransportRouter`).** `IObsTransport` is implemented by `ObsTransportRouter`, which reads the channel's stored `Mode` on every send. `direct` → `DirectObsTransport`: the bot connects straight to OBS WebSocket v5 (`ws://host:port`, OBS-WS auth), lazily on the first send. `bridge` → `BridgeObsTransport`: a zero-install **browser-source bridge** runs inside OBS, connects out to `OBSRelayHub` and to local `ws://127.0.0.1:{port}`, and executes commands locally. A new connection defaults to `direct`; the deployment profile does not select the transport, so a self-host bot may use bridge mode when OBS runs on another box, and a hosted bot may not reach a LAN OBS directly. **Fail closed:** a channel with no `ObsConnection` row, or with `IsEnabled=false`, gets `OBS_DISABLED` before any transport runs. |
| D2 | **Browser-source bridge is single-executor (anti-racing).** Many bridge instances may connect (the source added to several scenes, OBS reloads). `IObsBridgeRegistry` derives exactly **one leader** per channel — the longest-lived connection — and the server pushes commands to that connection only; standbys idle. A standby becomes leader the moment the leader's entry leaves the book, so a promotion needs no election round. So "bridge in every scene" is **safe and improves uptime** for commands, not a race. Cross-node leader state lives in `ICacheService` (Redis on SaaS). `ForwardObsEvent` is accepted from any authenticated bridge connection; it is not yet filtered to the leader on the server. |
| D3 | **Every command carries a `CommandId` (Guid, UUIDv7).** The bridge transport registers it in `ObsBridgeCommandBook` before the push; the hub's `AckCommand` settles it. Only a bridge of the same channel can settle a command, and a duplicate ack for an unknown or settled id is a no-op. One push, then a 15 s wait: no ack → `OBS_TIMEOUT`; the bridge dropping mid-command → `OBS_BRIDGE_OFFLINE`. There is no retry and no bridge-side dedupe; the transport fails closed. |
| D4 | **Full surface = generic `obs_request` + curated typed actions.** 19 pipeline actions are registered. The three generic ones issue **any** OBS-WS request: `obs_request` (`RequestType` + `RequestData`), `obs_request_batch`, and `obs_call_vendor` (plugin pass-through). The 16 typed ones (scene, preview scene, source visibility, mute, volume, filter, transition, media, hotkey, browser refresh, screenshot, save replay, recording, streaming, replay buffer, virtual cam) give first-class pipeline-builder UX. |
| D5 | **OBS events are event-response triggers.** Every received OBS event (direct socket, or forwarded by a bridge) becomes an `ObsEventReceivedEvent`; `ObsEventTriggerSource` dispatches it through `IEventResponseExecutor` under the key `obs.<EventType>` (e.g. `obs.CurrentProgramSceneChanged`), and the bound responses run. The subscription mask (`EventSubscriptionsMask`) decides which categories OBS sends; the high-volume categories are **opt-in** (off by default — `InputVolumeMeters` alone fires ~20×/s). Event fields surface as `{obs.event.<field>}` template vars. Nothing is written to the activity feed; binding a response is the opt-in. |
| D6 | **Secrets + impact gating.** The OBS-WS password is **AEAD-encrypted via `IFieldCipher`** (write-only API: null keeps, empty string clears). Scene/source/audio/filter/media/transition/hotkey/screenshot, replay buffer, virtual cam and studio mode floor at **Moderator** (`obs:control`). Start/stop **stream** and **recording** (`obs:control:broadcast`), the **generic raw request/batch/vendor** routes (they can do anything; `obs:control:broadcast`), and connection config (`obs:config:read` / `obs:config:write`) floor at **Broadcaster**. These floors apply to the REST surface (§7); the OBS pipeline actions carry no floor of their own. |
| D7 | **Protocol correctness (baked in).** Scene items are addressed by numeric `sceneItemId` via `GetSceneItemId` first — never source name (the engine resolves it). `SetInputVolume` takes `inputVolumeMul` **xor** `inputVolumeDb`. Filter requests key off **source name**. Record/replay output paths arrive via **events** (`RecordStateChanged.outputPath`, `ReplayBufferSaved.savedReplayPath`), not request responses. Default `eventSubscriptions = All` (bits 0–11, excludes high-volume). |
| D8 | **Schema:** **P.14 `ObsConnection`** (soft-delete, one per channel) with a rotatable bridge token + event-mask. No other schema change. |

---

## 1. Entities

Domain P. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`ObsConnection`** | **P.14 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` **Unique** (one per channel); `Mode string(10)` **[VC:enum]** (`direct`\|`bridge`); `Host string(255)?` (default `127.0.0.1`); `Port int?` (default 4455); `PasswordCipher text?` **[PII-shred]** (AEAD via `IFieldCipher`, D6 — never plaintext); `BridgeToken string(36)?` **Unique** (rotatable; authenticates the browser-source bridge to `OBSRelayHub` — **distinct from `OverlayToken`**, higher privilege); `EventSubscriptionsMask int` (default = `All` = bits 0–11; high-volume bits 16–19 opt-in, D5); `IsEnabled bool`; `LastConnectedAt DateTime?`; `LastError string(300)?`; `CreatedAt/UpdatedAt/DeletedAt`. |

Runtime-only (NOT persisted): the bridge entry list per channel — connection id + connect time, from which the leader and the instance count derive (held in `ICacheService`, 12 h entry TTL, D2). OBS state (scene, stream, record) is read live from OBS on each `GetStateAsync`; it is not cached.

---

## 2. Domain events

Inherit `DomainEventBase` (platform-conventions §2.0). Published via `IEventBus`. Namespace `NomNomzBot.Domain.Obs.Events`; the types are `sealed class`es with `required ... { get; init; }` members.

```csharp
namespace NomNomzBot.Domain.Obs.Events;

public sealed class ObsBridgeStateChangedEvent : DomainEventBase   // published by ObsBridgeRegistry on every bridge join/leave; drives the dashboard status indicator
{
    public required int InstanceCount { get; init; }   // total connected bridges
    public required bool HasLeader { get; init; }       // false = control unavailable
    public string? LastError { get; init; }
}

public sealed class ObsEventReceivedEvent : DomainEventBase        // a received OBS event → ObsEventTriggerSource → obs.<EventType> responses (§6)
{
    public required string ObsEventType { get; init; } // e.g. "CurrentProgramSceneChanged"
    public required string DataJson { get; init; }     // the raw eventData JSON, exposed as {obs.event.<field>}
}

public sealed class ObsConnectionEstablishedEvent : DomainEventBase // direct socket (re)connected; carries the REAL stream/record status read right then
{
    public required bool Streaming { get; init; }
    public required bool Recording { get; init; }
}
```

`ObsAutomationStateForwarder` projects `ObsEventReceivedEvent` into `ObsStreamingStateChangedEvent(Active)`, `ObsRecordingStateChangedEvent(Active, Paused)` and `ObsInputMuteStateChangedEvent(InputName, Muted)`, which feed the public `obs.streaming.changed`, `obs.recording.changed` and `obs.mute.changed` automation events.

---

## 3. Service & transport contracts

Namespace `NomNomzBot.Application.Obs` (contracts in `Services/`, DTOs in `Dtos/`). Fallible methods return `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Obs/`. Services are bound by the `I<X>Service` convention scan, not an `AddObsControl()` call (§8).

### 3.1 `IObsControlService` (typed ops + raw + state)

```csharp
public interface IObsControlService
{
    // ── Scenes / items ──
    Task<Result> SwitchSceneAsync(Guid broadcasterId, string sceneName, CancellationToken ct = default);              // SetCurrentProgramScene
    Task<Result> SetPreviewSceneAsync(Guid broadcasterId, string sceneName, CancellationToken ct = default);          // SetCurrentPreviewScene
    Task<Result> SetSourceVisibleAsync(Guid broadcasterId, string sceneName, string sourceName, bool visible, CancellationToken ct = default); // GetSceneItemId → SetSceneItemEnabled (D7)
    // ── Audio / inputs ──
    Task<Result> SetInputMuteAsync(Guid broadcasterId, string inputName, bool muted, CancellationToken ct = default); // SetInputMute
    Task<Result> ToggleInputMuteAsync(Guid broadcasterId, string inputName, CancellationToken ct = default);          // ToggleInputMute
    Task<Result> SetInputVolumeAsync(Guid broadcasterId, string inputName, double? volumeDb, double? volumeMul, CancellationToken ct = default); // one xor (D7)
    // ── Filters ──
    Task<Result> SetFilterEnabledAsync(Guid broadcasterId, string sourceName, string filterName, bool enabled, CancellationToken ct = default); // SetSourceFilterEnabled (by source name, D7)
    // ── Outputs ──
    Task<Result> SetRecordingAsync(Guid broadcasterId, RecordAction action, CancellationToken ct = default);          // Start/Stop/Toggle/Pause/Resume/Split
    Task<Result> SetStreamingAsync(Guid broadcasterId, ObsToggle action, CancellationToken ct = default);
    Task<Result> SetReplayBufferAsync(Guid broadcasterId, ObsToggle action, CancellationToken ct = default);
    Task<Result> SaveReplayBufferAsync(Guid broadcasterId, CancellationToken ct = default);                           // SaveReplayBuffer (clip)
    Task<Result> SetVirtualCamAsync(Guid broadcasterId, ObsToggle action, CancellationToken ct = default);
    // ── Transitions / studio mode / media / hotkeys ──
    Task<Result> SetCurrentTransitionAsync(Guid broadcasterId, string transitionName, CancellationToken ct = default);
    Task<Result> TriggerStudioTransitionAsync(Guid broadcasterId, int? durationMs, CancellationToken ct = default);   // only works once studio mode is on
    Task<Result> SetStudioModeEnabledAsync(Guid broadcasterId, bool enabled, CancellationToken ct = default);         // turns studio mode on/off
    Task<Result> TriggerMediaAsync(Guid broadcasterId, string inputName, MediaAction action, CancellationToken ct = default); // TriggerMediaInputAction
    Task<Result> TriggerHotkeyAsync(Guid broadcasterId, string hotkeyName, CancellationToken ct = default);
    Task<Result<IReadOnlyList<string>>> GetHotkeyListAsync(Guid broadcasterId, CancellationToken ct = default);       // the picker source for TriggerHotkeyAsync
    Task<Result> RefreshBrowserAsync(Guid broadcasterId, string inputName, CancellationToken ct = default);           // PressInputPropertiesButton(refreshnocache)
    Task<Result<string>> ScreenshotAsync(Guid broadcasterId, string sourceName, string imageFormat, CancellationToken ct = default); // GetSourceScreenshot → data URI (data:image/png;base64,…), never persisted

    // ── Generic pass-through (full surface) ──
    Task<Result<ObsResponse>> RequestAsync(Guid broadcasterId, ObsRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ObsResponse>>> RequestBatchAsync(Guid broadcasterId, ObsRequestBatch batch, CancellationToken ct = default);
    Task<Result<ObsResponse>> CallVendorAsync(Guid broadcasterId, string vendorName, string requestType, IReadOnlyDictionary<string, object?>? data, CancellationToken ct = default);

    // ── State reads (dashboard) — each one is a live OBS request, not a cache read ──
    Task<Result<ObsStateDto>> GetStateAsync(Guid broadcasterId, CancellationToken ct = default);                      // one batch: GetCurrentProgramScene + GetStreamStatus + GetRecordStatus + GetReplayBufferStatus
    Task<Result<IReadOnlyList<ObsSceneDto>>> GetScenesAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ObsInputDto>>> GetInputsAsync(Guid broadcasterId, CancellationToken ct = default);      // global audio/video inputs only
    Task<Result<IReadOnlyList<ObsSceneItemDto>>> GetSceneItemListAsync(Guid broadcasterId, string sceneName, CancellationToken ct = default); // per-scene placement + visibility
    Task<Result<ObsVirtualCamStatusDto>> GetVirtualCamStatusAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<ObsStatsDto>> GetStatsAsync(Guid broadcasterId, CancellationToken ct = default);                      // GetStats: CPU/memory + render/output frame counters
    Task<Result<IReadOnlyList<ObsTransitionDto>>> GetSceneTransitionListAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ObsFilterDto>>> GetSourceFilterListAsync(Guid broadcasterId, string sourceName, CancellationToken ct = default);
    Task<Result<ObsStudioModeStatusDto>> GetStudioModeEnabledAsync(Guid broadcasterId, CancellationToken ct = default);
}

public enum ObsToggle { Start, Stop, Toggle }
public enum RecordAction { Start, Stop, Toggle, Pause, Resume, Split }
public enum MediaAction { Play, Pause, Stop, Restart, Next, Previous }   // → OBS_WEBSOCKET_MEDIA_INPUT_ACTION_*
public sealed record ObsRequest(string RequestType, IReadOnlyDictionary<string, object?>? RequestData);
public sealed record ObsRequestBatch(IReadOnlyList<ObsRequest> Requests, ObsBatchExecution Execution = ObsBatchExecution.SerialRealtime, bool HaltOnFailure = false);
public enum ObsBatchExecution { SerialRealtime = 0, SerialFrame = 1, Parallel = 2 }
public sealed record ObsResponse(bool Ok, IReadOnlyDictionary<string, object?>? ResponseData, string? Error);
public sealed record ObsStateDto(string? CurrentScene, bool Streaming, bool Recording, bool RecordPaused, bool ReplayBufferActive, string? RecordTimecode);
public sealed record ObsSceneDto(string Name, bool IsCurrent);
public sealed record ObsInputDto(string Name, string Kind, bool? Muted, double? VolumeDb);
public sealed record ObsSceneItemDto(int SceneItemId, string SourceName, bool Enabled);
public sealed record ObsVirtualCamStatusDto(bool OutputActive);
public sealed record ObsTransitionDto(string Name, bool IsCurrent);
public sealed record ObsFilterDto(string Name, string Kind, bool Enabled, int Index);
public sealed record ObsStudioModeStatusDto(bool Enabled);
public sealed record ObsStatsDto(double CpuUsage, double MemoryUsage, double ActiveFps, int RenderTotalFrames, int RenderSkippedFrames, int OutputTotalFrames, int OutputSkippedFrames);
```

Each typed op builds the exact OBS-WS request (D7 nuances applied — e.g. `SetSourceVisibleAsync` first issues `GetSceneItemId` then `SetSceneItemEnabled`) and dispatches via `IObsTransport` with a fresh `CommandId`. Failure (no connection / no leader / OBS error) is a `Result` failure with a stable code, never a throw. The codes: `OBS_DISABLED`, `OBS_NOT_CONNECTED`, `OBS_BRIDGE_OFFLINE`, `OBS_WRONG_MODE`, `OBS_TIMEOUT`, `OBS_ERROR`.

### 3.2 `IObsTransport` (per-channel `Mode` router)

```csharp
public interface IObsTransport
{
    Task<Result<ObsResponse>> SendAsync(Guid broadcasterId, Guid commandId, ObsRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(Guid broadcasterId, Guid commandId, ObsRequestBatch batch, CancellationToken ct = default);
}
```

- **`ObsTransportRouter`** (the registered `IObsTransport`, singleton) — on every call it opens a short DI scope, loads the channel's `ObsConnection`, and delegates. No row or `IsEnabled=false` → `OBS_DISABLED` (fail closed, before any transport runs). `Mode == "bridge"` → `BridgeObsTransport`; anything else → `DirectObsTransport`. The choice is per channel and per call, so changing `Mode` takes effect on the next command.
- **`DirectObsTransport`** — holds one OBS-WS v5 connection per channel to the channel's own `Host:Port` (no other host is ever dialed — no SSRF surface). Connects **lazily on the first send**: Hello (op 0) → Identify (op 1; when a password is set, `auth = base64(sha256(base64(sha256(password + salt)) + challenge))`, binary SHA-256, D7; subscribes with `EventSubscriptionsMask`) → Identified (op 2). Sends `Request`(op 6) / `RequestBatch`(op 8) and awaits the correlated response (op 7/9) with a 10 s timeout. Inbound `Event`(op 5) frames publish `ObsEventReceivedEvent` (§6). A dropped socket fails every in-flight request, records `LastError` on the row, and the next send re-dials. A successful connect publishes `ObsConnectionEstablishedEvent`.
- **`BridgeObsTransport`** — asks `IObsBridgeRegistry.GetLeaderAsync`; no leader → `OBS_BRIDGE_OFFLINE` (graceful, never silent). Otherwise it serialises the command to `{kind:"request"|"batch", …}` JSON, registers the `CommandId` in `ObsBridgeCommandBook`, pushes it through `IObsBridgePusher` to the leader connection, and awaits the ack for 15 s (D3). A batch travels as one payload; the bridge folds it into one ack, so a bridge batch returns a single-element `ObsResponse` list. The host's `ObsBridgePusher` sends over `IHubContext<OBSRelayHub, IOBSRelayClient>`, so cross-node delivery rides the SignalR backplane. Without the host, `UnavailableObsBridgePusher` is the standalone fallback.

### 3.3 `IObsBridgeRegistry` (single-executor leader — D2/D3)

```csharp
public interface IObsBridgeRegistry
{
    Task RegisterAsync(Guid broadcasterId, string connectionId, DateTime connectedAt, CancellationToken ct = default);  // on bridge connect
    Task UnregisterAsync(Guid broadcasterId, string connectionId, CancellationToken ct = default);                      // on disconnect
    Task<string?> GetLeaderAsync(Guid broadcasterId, CancellationToken ct = default);                                   // current executor connection id (null = offline)
    Task<ObsBridgeStatusDto> GetStatusAsync(Guid broadcasterId, CancellationToken ct = default);                        // instance count + hasLeader (dashboard)
}
public sealed record ObsBridgeStatusDto(int InstanceCount, bool HasLeader, DateTime? LeaderSince);

public interface IObsBridgePusher   // implemented in the API host over the SignalR hub context
{
    Task PushExecuteAsync(string connectionId, Guid commandId, string payloadJson, CancellationToken ct = default);
}
```

The registry keeps the entry list `(ConnectionId, ConnectedAt)` per channel in `ICacheService` (12 h TTL). The leader is **derived, not elected**: the entry with the lowest `ConnectedAt`, so a newly opened second OBS never steals execution mid-stream, and a standby takes over as soon as the leader's entry is removed. Register/Unregister publish `ObsBridgeStateChangedEvent`. The server pushes a command to one connection only (D2).

**`OBSRelayHub`** (`/hubs/obs`, `[AllowAnonymous]`, connect-time auth = `?token={BridgeToken}`; a missing, unknown or disabled token aborts the connection; never the user JWT):

- `OnConnectedAsync` resolves the channel from the token (the token is the tenant selector), registers the connection, then calls the client method `SetObsCredentials(string? obsPassword, int obsPort)` — the sealed OBS-WS password (null when passwordless) and the channel's local port (default 4455), delivered over the authenticated relay and never in the URL. `OnDisconnectedAsync` unregisters.
- Server methods the bridge calls: `AckCommand(Guid commandId, bool ok, string? responseDataJson, string? error)` and `ForwardObsEvent(string eventType, string? eventDataJson)`. The same relay also carries `ForwardVtsEvent(string eventType, string? payloadJson)` for VTube Studio (`vtube-studio.md` D1).
- Client method the server calls: `ExecuteObsRequest(Guid commandId, string payloadJson)` (`IOBSRelayClient`).

### 3.4 `IObsConnectionService` (config CRUD)

```csharp
public interface IObsConnectionService
{
    Task<Result<ObsConnectionDto>> GetAsync(Guid broadcasterId, CancellationToken ct = default);            // defaults when none stored; password → HasPassword:bool only; reads never write
    Task<Result<ObsConnectionDto>> UpsertAsync(Guid broadcasterId, UpsertObsConnectionRequest request, CancellationToken ct = default);  // AEAD-seals the password; null keeps, "" clears
    Task<Result<ObsBridgeSetupDto>> RotateBridgeTokenAsync(Guid broadcasterId, string backendUrl, CancellationToken ct = default);  // new BridgeToken; the old setup URL stops authenticating at once
    Task<Result<ObsBridgeSetupDto>> GetBridgeSetupAsync(Guid broadcasterId, string backendUrl, CancellationToken ct = default);     // the bridge URL; mints a token on first ask
    Task<string?> GetPasswordForTransportAsync(Guid broadcasterId, CancellationToken ct = default);          // the opened password for a TRANSPORT only (direct socket, or the relay push); never on an API response
}

public sealed record ObsConnectionDto(string Mode, string? Host, int? Port, bool HasPassword, bool HasBridgeToken, int EventSubscriptionsMask, bool IsEnabled, DateTime? LastConnectedAt, string? LastError);
public sealed record UpsertObsConnectionRequest   // [Required] Mode matches ^(direct|bridge)$; Host ≤255; Port 1–65535; Password ≤255, write-only
{
    public string Mode { get; init; }
    public string? Host { get; init; }
    public int? Port { get; init; }
    public string? Password { get; init; }
    public int? EventSubscriptionsMask { get; init; }
    public bool IsEnabled { get; init; }
}
public sealed record ObsBridgeSetupDto(string BridgeUrl);
public sealed record ObsProbeDto(bool Connected, string? ErrorCode, string? Error);   // GET probe — an active reachability check (§7)
```

`backendUrl` is the public origin the controller resolves (`Request.ResolvePublicOrigin(configuration)`), so the bridge URL points at the address the streamer's browser source can actually reach. Connection testing is the `GET probe` route, which sends a harmless `GetVersion` through `IObsControlService.RequestAsync` and reports the real outcome for the direct socket and the bridge leader alike; there is no `TestConnectionAsync`.

---

## 4. The browser-source bridge — reliability, setup, anti-racing (bridge mode)

The bridge is a first-party **control-only browser source** (renders nothing, 1×1) served at `{baseUrl}/obs-bridge?token={BridgeToken}`. In OBS it connects to `OBSRelayHub` (auth = `BridgeToken`, **not** the user JWT, **not** `OverlayToken`) and to local `ws://127.0.0.1:{port}` obs-websocket (auth = the vaulted password, delivered to the authenticated bridge over the relay — **never** in the URL).

**Recommended setup — one always-loaded source (the simplest reliable path).** In OBS it is *sources* that load/unload, **not** scenes: a Browser Source stays alive across scene switches **as long as "Shutdown source when not visible" is unchecked** — it does not need to be in the active scene. So the primary instruction is **one** bridge source, added once to a base/main scene with that setting off — it stays connected permanently regardless of which scene is live. One instance, no contention, always reachable.

**Robust to mistakes — single-executor leader (the safety net).** Users will still sometimes drop the source into several scenes, or leave "shutdown when not visible" on. So the bridge never *relies* on the instruction being followed: every connected instance registers with `IObsBridgeRegistry`, which derives exactly **one leader**; the server pushes commands to the leader only, standbys idle, and when the leader unloads the next-oldest connection becomes leader on the next command. Net: the *recommended* setup is one stable source; the leader rule means any setup — multi-scene, reloaded, or misconfigured — still never races a command.

**Setup steps (the dashboard renders these; `GetBridgeSetupAsync` supplies the bridge URL):**
1. OBS → **Tools → WebSocket Server Settings** → enable the server → **Show Connect Info** → copy the password.
2. Dashboard → OBS → paste the password (vaulted), choose **Bridge** mode, **Save**.
3. OBS → **Sources → + → Browser** → name it `NomNomz OBS Bridge` → URL = the shown bridge URL → size `1×1` → **uncheck "Shutdown source when not visible."** Add it **once** to your base/main scene (recommended) — adding it to more scenes is harmless (election dedups).
4. Verify the dashboard shows **"OBS bridge connected — N instances, 1 active."** Zero = misconfigured (the indicator makes failure visible, never silent).

A channel in `Mode=direct` skips the bridge entirely (`DirectObsTransport` to the configured `Host:Port`, the default for a new connection). Bridge mode is available on every deployment when OBS runs on a different machine.

---

## 5. Pipeline actions

`ICommandAction` (canonical contract, commands-pipelines §3.13): `string ActionType`, `LocalizedText Category` (every OBS action shares `pipeline.category.obs`), `LocalizedText Description`, optional `Fields` (the typed-field schema the builder renders) and `ResolvesOwnTemplates`, and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`. All 19 OBS actions derive from `ObsActionBase` and are found by the `ICommandAction` scan, registered `Transient`. Config values are template-resolved by the engine; a whole-value `{variable}` reference resolves against `ctx.Variables`. The actions carry no floor of their own; the D6 floors gate the REST surface (§7).

| Type | Config | OBS-WS request(s) |
|---|---|---|
| `obs_switch_scene` | `scene` | SetCurrentProgramScene |
| `obs_set_preview_scene` | `scene` | SetCurrentPreviewScene |
| `obs_set_source` | `scene`, `source`, `visible:bool` | GetSceneItemId → SetSceneItemEnabled |
| `obs_input_mute` | `input`, `muted:bool` (or `toggle:true`) | SetInputMute / ToggleInputMute |
| `obs_input_volume` | `input`, `volume_db` **or** `volume_mul` | SetInputVolume |
| `obs_filter` | `source`, `filter`, `enabled:bool` | SetSourceFilterEnabled |
| `obs_transition` | `transition?`, `studio:bool`, `duration_ms?` | SetCurrentSceneTransition / TriggerStudioModeTransition |
| `obs_media` | `input`, `action: play\|pause\|stop\|restart\|next\|previous` | TriggerMediaInputAction |
| `obs_hotkey` | `hotkey_name` | TriggerHotkeyByName |
| `obs_refresh_browser` | `input` | PressInputPropertiesButton(`refreshnocache`) |
| `obs_screenshot` | `source`, `format` | GetSourceScreenshot |
| `obs_save_replay` | — | SaveReplayBuffer (path via `ReplayBufferSaved` event) |
| `obs_recording` | `action: start\|stop\|toggle\|pause\|resume\|split` | Start/Stop/Toggle/Pause/Resume Record, SplitRecordFile |
| `obs_streaming` | `action: start\|stop\|toggle` | Start/Stop/Toggle Stream |
| `obs_replay_buffer` | `action: start\|stop\|toggle` | Start/Stop/Toggle ReplayBuffer |
| `obs_virtual_cam` | `action: start\|stop\|toggle` | Start/Stop/Toggle VirtualCam |
| `obs_request` | `request_type`, `request_data:json?` | **any** request (full surface) |
| `obs_request_batch` | `requests[]`, `execution?`, `halt_on_failure?` | RequestBatch |
| `obs_call_vendor` | `vendor`, `request_type`, `request_data:json?` | CallVendorRequest |

All fail closed (`ActionResult.Failure(...)`) when disconnected / no leader / OBS error, and on failure write the outcome into `ctx.Variables["obs.last_error"]` so a pipeline can react.

---

## 6. OBS events as event-response triggers (the automation half)

OBS events are dispatched by `ObsEventTriggerSource` (an `IEventHandler<ObsEventReceivedEvent>`) through `IEventResponseExecutor` under the key `obs.<EventType>`; an event response bound to that key runs. There is no separate `TriggerKind`. The executor call passes no user. Event payload fields are exposed as `{obs.event.<field>}`: flat fields become one variable each (strings as-is, `null` as empty, numbers/booleans as their text), nested objects ride as raw JSON, and `{obs.event.type}` always carries the event type. A malformed payload still fires the trigger with the type variable alone. The template helper is registered as the prefix family `obs.event.<field>` (event-source contexts only), so a field is not a fixed list.

**Default-subscribed trigger events** (`eventSubscriptions=All`, bits 0–11):

| Event type | Useful filter | Fires when | Key `{obs.event.*}` |
|---|---|---|---|
| `CurrentProgramSceneChanged` | `scene_name` | program scene switches | `sceneName` |
| `CurrentPreviewSceneChanged` | `scene_name` | preview scene switches | `sceneName` |
| `SceneItemEnableStateChanged` | `scene`, `source` | a source is shown/hidden | `sceneName`, `sceneItemId`, `sceneItemEnabled` |
| `InputMuteStateChanged` | `input_name` | an input is muted/unmuted | `inputName`, `inputMuted` |
| `StreamStateChanged` | `state` (e.g. `STARTED`) | stream starts/stops | `outputActive`, `outputState` |
| `RecordStateChanged` | `state` | recording starts/stops/pauses | `outputActive`, `outputState`, `outputPath` |
| `ReplayBufferStateChanged` | `state` | replay buffer toggles | `outputActive`, `outputState` |
| `ReplayBufferSaved` | — | a clip is saved | `savedReplayPath` |
| `StudioModeStateChanged` | — | studio mode toggles | `studioModeEnabled` |
| `CurrentSceneTransitionChanged` | — | active transition changes | `transitionName` |
| `MediaInputPlaybackStarted` / `MediaInputPlaybackEnded` | `input_name` | a media source starts/ends | `inputName` |
| `VirtualcamStateChanged` | — | virtual cam toggles | `outputActive`, `outputState` |
| `VendorEvent` | `vendor`, `event_type` | a plugin (advanced-scene-switcher, Tuna…) emits | `vendorName`, `eventType`, `eventData` |
| `ExitStarted` | — | OBS is closing | — |

**High-volume (opt-in only — set the bit on `EventSubscriptionsMask`, D5):** `InputVolumeChanged`, `InputActiveStateChanged`, `InputShowStateChanged`, `SceneItemTransformChanged`, `InputVolumeMeters`. The dashboard warns on enable (`InputVolumeMeters` ≈ 20 events/s per active input).

**No state template vars.** Only `{obs.event.<field>}` is registered. There are no `{obs.scene}` / `{obs.streaming}` / `{obs.recording}` variables; a pipeline that needs the live state calls a state read (§3.1) or reacts to the state event.

---

## 7. REST surface

Controller `ObsController`, `[Route("api/v{version:apiVersion}/channels/{channelId:guid}/obs")]` (channel-routed like every other management controller so the tenant rides the route). `[Authorize]`; Gate-2 keys via `[RequireAction]`. Cells `<plane> / <Role> · action:key`. Reads of OBS state (`state`, `scenes`, `inputs`, `scene-items`, `virtual-cam/status`, `stats`, `scene-transitions`, `source-filters`, `studio-mode`, `hotkeys`) return an empty/disconnected payload at **200** when OBS is simply unreachable (`OBS_DISABLED`, `OBS_NOT_CONNECTED`, `OBS_BRIDGE_OFFLINE`, `OBS_WRONG_MODE`), so the dashboard shows its connect prompt instead of a 500; a 200 there is not proof of connectivity — use `GET probe`. Genuine failures still surface.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/connection` | — | `StatusResponseDto<ObsConnectionDto>` | management / Broadcaster · `obs:config:read` |
| PUT | `/connection` | `UpsertObsConnectionRequest` | `StatusResponseDto<ObsConnectionDto>` | management / Broadcaster · `obs:config:write` |
| GET | `/bridge/setup` | — | `StatusResponseDto<ObsBridgeSetupDto>` | management / Broadcaster · `obs:config:write` |
| POST | `/bridge/rotate-token` | — | `StatusResponseDto<ObsBridgeSetupDto>` | management / Broadcaster · `obs:config:write` |
| GET | `/bridge/status` | — | `StatusResponseDto<ObsBridgeStatusDto>` | management / Broadcaster · `obs:config:read` |
| GET | `/probe` | — | `StatusResponseDto<ObsProbeDto>` | management / Moderator · `obs:control` |
| GET | `/state` | — | `StatusResponseDto<ObsStateDto>` | management / Moderator · `obs:control` |
| GET | `/scenes` | — | `StatusResponseDto<IReadOnlyList<ObsSceneDto>>` | management / Moderator · `obs:control` |
| GET | `/inputs` | — | `StatusResponseDto<IReadOnlyList<ObsInputDto>>` | management / Moderator · `obs:control` |
| GET | `/scene-items?sceneName=` | — | `StatusResponseDto<IReadOnlyList<ObsSceneItemDto>>` | management / Moderator · `obs:control` |
| GET | `/virtual-cam/status` | — | `StatusResponseDto<ObsVirtualCamStatusDto>` | management / Moderator · `obs:control` |
| GET | `/stats` | — | `StatusResponseDto<ObsStatsDto>` | management / Moderator · `obs:control` |
| GET | `/scene-transitions` | — | `StatusResponseDto<IReadOnlyList<ObsTransitionDto>>` | management / Moderator · `obs:control` |
| GET | `/source-filters?sourceName=` | — | `StatusResponseDto<IReadOnlyList<ObsFilterDto>>` | management / Moderator · `obs:control` |
| GET | `/studio-mode` | — | `StatusResponseDto<ObsStudioModeStatusDto>` | management / Moderator · `obs:control` |
| GET | `/hotkeys` | — | `StatusResponseDto<IReadOnlyList<string>>` | management / Moderator · `obs:control` |
| POST | `/scene` | `ObsSceneRequest(Scene)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/scene/preview` | `ObsSceneRequest(Scene)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/scene-items/visibility` | `ObsSourceVisibilityRequest(SceneName, SourceName, Visible)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/scene-transitions/current` | `ObsCurrentTransitionRequest(TransitionName)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/studio-mode` | `ObsStudioModeRequest(Enabled)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/studio-mode/transition` | `ObsStudioTransitionRequest(DurationMs?)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/source-filters/enabled` | `ObsFilterEnabledRequest(SourceName, FilterName, Enabled)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/inputs/mute` | `ObsInputMuteRequest(InputName, Muted)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/inputs/volume` | `ObsInputVolumeRequest(InputName, VolumeDb)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/inputs/media` | `ObsMediaActionRequest(InputName, Action)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/inputs/refresh-browser` | `ObsRefreshBrowserRequest(InputName)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/hotkeys/trigger` | `ObsHotkeyTriggerRequest(HotkeyName)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/source-screenshot` | `ObsScreenshotRequest(SourceName, ImageFormat)` | `StatusResponseDto<string>` (data URI) | management / Moderator · `obs:control` |
| POST | `/replay-buffer` | `ObsToggleRequest(Action)` | `StatusResponseDto` | management / Moderator · `obs:control` (write-expensive rate tier) |
| POST | `/replay-buffer/save` | — | `StatusResponseDto` | management / Moderator · `obs:control` (write-expensive rate tier) |
| POST | `/virtual-cam` | `ObsToggleRequest(Action)` | `StatusResponseDto` | management / Moderator · `obs:control` |
| POST | `/streaming` | `ObsToggleRequest(Action)` | `StatusResponseDto` | management / Broadcaster · `obs:control:broadcast` |
| POST | `/recording` | `ObsRecordRequest(Action)` | `StatusResponseDto` | management / Broadcaster · `obs:control:broadcast` |
| POST | `/request` | `ObsRequest` | `StatusResponseDto<ObsResponse>` | management / Broadcaster · `obs:control:broadcast` |
| POST | `/request/batch` | `ObsRequestBatch` | `StatusResponseDto<IReadOnlyList<ObsResponse>>` | management / Broadcaster · `obs:control:broadcast` |
| POST | `/request/vendor` | `ObsVendorRequest(VendorName, RequestType, RequestData?)` | `StatusResponseDto<ObsResponse>` | management / Broadcaster · `obs:control:broadcast` |

`OBSRelayHub` methods and the bridge connect-time auth are specified in §3.3. The actions `obs:config:read`, `obs:config:write`, `obs:control`, `obs:control:broadcast` are seeded by `ActionDefinitionSeeder` (`obs:control` at Moderator; `obs:control:broadcast` at Broadcaster, `DangerTier.Critical`).

---

## 8. DI registration

Registered in `NomNomzBot.Infrastructure/DependencyInjection.cs` (there is no `AddObsControl()`). The two services are bound by the `I<X>Service` convention scan; the transports, registry and command book are explicit singletons.

| Interface | Implementation | Lifetime | Note |
|---|---|---|---|
| `IObsControlService` | `ObsControlService` | convention-bound | — |
| `IObsConnectionService` | `ObsConnectionService` | convention-bound | seals the password via `IFieldCipher` |
| `IObsTransport` | `ObsTransportRouter` | Singleton | per-channel `ObsConnection.Mode` selects the transport (D1); `OBS_DISABLED` when the connection is missing or disabled |
| `DirectObsTransport` | (concrete, resolved by the router) | Singleton | holds the per-channel OBS-WS sockets; `IObsSocketFactory` → `ClientObsSocketFactory` (Singleton) |
| `BridgeObsTransport` | (concrete, resolved by the router) | Singleton | routes to the leader bridge |
| `IObsBridgeRegistry` | `ObsBridgeRegistry` | Singleton | entry list via `ICacheService` (Redis on SaaS) |
| `ObsBridgeCommandBook` | (concrete) | Singleton | in-flight bridge commands, shared with the VTS bridge; per node |
| `IObsBridgePusher` | `ObsBridgePusher` (API host, `Program.cs`) | Singleton | `UnavailableObsBridgePusher` is the `TryAdd` standalone fallback |
| `ICommandAction` (19 obs actions) | `ObsSwitchSceneAction`, … | Transient | found by the `ICommandAction` scan |
| `IEventHandler<ObsEventReceivedEvent>` | `ObsEventTriggerSource` | scan | dispatches `obs.<EventType>` event responses |
| `IEventHandler<ObsEventReceivedEvent>` | `ObsAutomationStateForwarder` | scan | projects state events for the public automation API |

`OBSRelayHub` (`/hubs/obs`, §3.3) is mapped in `Program.cs`. The bridge page (`/obs-bridge?token=…`) is served by `ObsBridgeHostController` in the API project (`[Route("obs-bridge")]`, `[AllowAnonymous]`, anonymous rate-limit policy, hidden from the OpenAPI document). It is one inline `<script>` with a per-response CSP nonce, renders a 1×1 transparent surface, and carries no secret: the `?token=` only gates the hub connection. The script speaks the SignalR JSON hub protocol by hand, opens the local `ws://127.0.0.1:{port}` OBS-WS v5 connection (Hello → Identify, with the auth hash when the password arrives via `SetObsCredentials`), runs `request`/`batch` payloads, acks with `AckCommand`, and forwards events via `ForwardObsEvent`. The same page carries the VTube Studio leg.

---

## 9. Testing — prove behavior

- **Typed action → exact request** — `obs_set_source "Cam" in "Main" visible=false` issues `GetSceneItemId(Main,Cam)` **then** `SetSceneItemEnabled(Main, <id>, false)` (assert both, in order, with the resolved numeric id — D7); `obs_input_volume volume_db=-6` sends `inputVolumeDb=-6` and **omits** `inputVolumeMul` (xor).
- **Single-executor leader** — three bridge connections register; exactly one (the lowest `ConnectedAt`) is leader; a command is pushed to the leader **only** (assert standbys receive nothing); unregistering the leader makes the next-oldest connection leader and the next command reaches it; a duplicate ack for a settled `CommandId` is a no-op, and an ack from another channel's bridge cannot settle it.
- **Event → trigger** — a forwarded `CurrentProgramSceneChanged{sceneName:"BRB"}` runs the event response bound to `obs.CurrentProgramSceneChanged` and exposes `{obs.event.sceneName}="BRB"` and `{obs.event.type}`; a `ReplayBufferSaved` exposes `savedReplayPath`; a high-volume event does **not** arrive unless its mask bit is set; a malformed payload still fires with the type variable alone.
- **Mode routing + degradation** — a `direct` connection resolves `DirectObsTransport` and a `bridge` connection resolves `BridgeObsTransport` (assert which transport ran); a missing or `IsEnabled=false` connection returns `OBS_DISABLED` before any transport runs; a `bridge` channel with no leader returns `OBS_BRIDGE_OFFLINE` from every control op and from `GET probe` (assert the code; never silent success); an unanswered bridge command returns `OBS_TIMEOUT`.
- **Secret custody** — `UpsertAsync` stores `PasswordCipher` as AEAD ciphertext (never plaintext); `GetAsync` returns `HasPassword=true` with no password field; the bridge URL carries only the `BridgeToken`, never the password.
- **Impact gating** — a Moderator passes `POST /scene` and `POST /replay-buffer/save` but is rejected on `POST /streaming`, `POST /recording` and `POST /request` (Broadcaster floor, `obs:control:broadcast`).

---

## 10. Decisions (resolved)

Two transports selected per channel by `ObsConnection.Mode` through `ObsTransportRouter` — direct OBS-WS v5 or the browser-source bridge — failing closed with `OBS_DISABLED` (D1); a derived single leader makes a multi-scene bridge safe for commands (D2) with `CommandId`-correlated acks and a 15 s timeout (D3); full surface via 19 actions: 16 typed plus generic `obs_request`/batch/vendor (D4); OBS events as `obs.<EventType>` event-response triggers with `{obs.event.<field>}` vars, high-volume opt-in (D5); AEAD-encrypted password + REST impact gating (D6); protocol nuances baked in — `sceneItemId` resolution, volume xor, filter-by-source-name, paths-via-events, default `All` subscription (D7); schema delta P.14 `ObsConnection` with bridge token + event mask (D8).

---

<!-- merged-from: design/spec/vtube-studio.md | last change 2026-09-30 -->

# Interface Specification — VTube Studio Control

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** VTube Studio Public API (DenchiSoft — default `ws://localhost:8001`; one-time `AuthenticationTokenRequest` → user approves an in-app popup → stored plugin token → per-session `AuthenticationRequest`; requests for models/hotkeys/expressions/movement/color-tint; events via `EventSubscriptionRequest`). Corpus: **`obs-control.md`** (the IDENTICAL transport problem + solution — a localhost WebSocket app reached **directly** on self-host and via a **single-executor overlay relay** on SaaS; this spec reuses that transport/bridge wholesale); `commands-pipelines.md` (§3.13 `ICommandAction`, trigger registry, `event` kind); `platform-conventions.md` (`IDeploymentProfileService`, `IFieldCipher` AEAD, `IRunOnceGuard`, `IEventBus`); `widgets-overlays.md`/`OverlayHub` (the relay channel); `roles-permissions.md` (Gate-2, mirrors the `obs:*` keys). Locked schema `2026-06-16-database-schema.md` (Domain P — beside `ObsConnection` P.14).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; UUIDv7 `Guid` PKs; `BroadcasterId Guid` tenant scope; soft-delete filter; Newtonsoft.Json; secrets AEAD via `IFieldCipher`.

> **Why.** VTubers are a huge segment, and VTube Studio is the standard rig. Controlling it from the bot (swap models, trigger expressions/hotkeys on a redemption, color-tint on a cheer, react to tracking loss) is high-value. The "how do we reach a localhost app from the cloud" question is **already solved** for OBS — VTS is the same shape (a localhost WebSocket API), so this spec is a near-mechanical parallel of `obs-control.md`: **direct** connection on self-host, the **same single-executor overlay relay** on SaaS (the relay proxies any localhost WS service — OBS-WS *and* VTS-WS). Full surface mirrored per the external-API-coverage rule, with a generic `vts_request` escape hatch.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Transport mirrors `obs-control.md` exactly.** `IVtsTransport` with `DirectVtsTransport` (self-host → `ws://localhost:8001`) and `BridgeVtsTransport` (SaaS → the existing overlay relay). The SaaS bridge **reuses the OBS relay**: the single always-loaded relay overlay page (OBS browser source) proxies localhost WS services generally, so one relay carries both OBS-WS and VTS-WS, with the same single-executor election (one leader per channel) + idempotent `CommandId`. No second bridge mechanism. |
| D2 | **Plugin-token auth, AEAD-stored.** On first connect the bot runs VTS's `AuthenticationTokenRequest` (the streamer approves the in-VTS popup once); the returned plugin token is stored **AEAD** (`IFieldCipher`) on `VtsConnection` and replayed via `AuthenticationRequest` each session. Token loss/expiry → re-approve. |
| D3 | **Full surface + generic escape hatch.** Typed pipeline actions for the common operations — load model, trigger hotkey, set expression, move model, color tint — **plus `vts_request`** (raw VTS request type + JSON payload) so the entire API is reachable without a spec change (the `obs_request` pattern). |
| D4 | **Events as triggers.** VTS events (model loaded/unloaded, hotkey triggered, model clicked, tracking lost/found) subscribe via `EventSubscriptionRequest` and surface as `vts_event` pipeline triggers (the `obs_event` pattern). Default-subscribed to the low-volume set; opt-in for high-frequency (e.g. per-frame tracking params). |
| D5 | **Schema P.19 `VtsConnection`** (parallel to `ObsConnection` P.14). One connection per channel. Off until configured (default-deny). |

---

## 1. Entities

Domain P. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`VtsConnection`** | **P.19 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index **Unique** (one per channel); `Mode string(20)` **[VC:enum]** (`direct`\|`bridge`); `Endpoint string(200)` (default `ws://localhost:8001`; direct only); `PluginTokenCipher text?` **[PII]** (AEAD — the VTS auth token); `BridgeToken string(64)?` (SaaS relay, rotatable); `EventSubscriptionsMask int` (which `vts_event`s are subscribed); `IsEnabled bool` (default false); `Status string(20)`; `LastConnectedAt DateTime?`; `CreatedAt/UpdatedAt/DeletedAt`. |

---

## 2. Domain events (→ pipeline triggers)

Inherit `DomainEventBase`. `VtsEventReceived { string EventType; string PayloadJson; }` published via `IEventBus`, matched to `vts_event` triggers by sub-type (model_loaded / hotkey_triggered / model_clicked / tracking_changed / …). Connection lifecycle (`VtsConnectedEvent`/`VtsDisconnectedEvent`) mirrors OBS.

---

## 3. Service interfaces

Namespace `NomNomzBot.Application.Vts`. `Task<Result<T>>`. Impl in `NomNomzBot.Infrastructure/Vts/`. Mirrors `obs-control.md` §3.

```csharp
public interface IVtsControlService
{
    Task<Result<VtsRequestResult>> SendAsync(Guid broadcasterId, string requestType, string payloadJson, CancellationToken ct = default); // generic (D3)
    Task<Result> LoadModelAsync(Guid broadcasterId, string modelIdOrName, CancellationToken ct = default);
    Task<Result> TriggerHotkeyAsync(Guid broadcasterId, string hotkeyIdOrName, CancellationToken ct = default);
    Task<Result> SetExpressionAsync(Guid broadcasterId, string expressionFile, bool active, CancellationToken ct = default);
    Task<Result> MoveModelAsync(Guid broadcasterId, VtsMove move, CancellationToken ct = default);     // position/rotation/size/time
    Task<Result> ColorTintAsync(Guid broadcasterId, VtsColorTint tint, CancellationToken ct = default);
    Task<Result<VtsModelInventory>> GetInventoryAsync(Guid broadcasterId, CancellationToken ct = default); // models + hotkeys + expressions (for the editor pickers)
}

// Transport split — DirectVtsTransport (self-host) | BridgeVtsTransport (SaaS, via the OBS relay). Mirrors IObsTransport.
public interface IVtsTransport
{
    Task<Result<string>> RequestAsync(Guid broadcasterId, string requestType, string payloadJson, CancellationToken ct = default);
}

public interface IVtsConnectionService
{
    Task<Result<VtsConnectionDto>> GetAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<VtsConnectionDto>> UpsertAsync(Guid broadcasterId, UpsertVtsConnectionRequest request, CancellationToken ct = default);
    Task<Result> AuthorizeAsync(Guid broadcasterId, CancellationToken ct = default);   // runs AuthenticationTokenRequest, stores the AEAD token (D2)
    Task<Result<VtsConnectionDto>> RotateBridgeTokenAsync(Guid broadcasterId, CancellationToken ct = default);
}

public sealed record VtsMove(double? X, double? Y, double? Rotation, double? Size, double? TimeSeconds, bool Relative);
public sealed record VtsColorTint(byte R, byte G, byte B, byte A, string? MatchArtMeshTag);
public sealed record VtsConnectionDto(string Mode, string Endpoint, bool HasPluginToken, bool HasBridgeToken, int EventSubscriptionsMask, bool IsEnabled, string Status, DateTime? LastConnectedAt);
// A record with init properties: Mode is required (`direct`|`bridge`); Endpoint (max 200) and EventSubscriptionsMask are optional (a null mask keeps the stored one).
public sealed record UpsertVtsConnectionRequest { public string Mode { get; init; } public string? Endpoint { get; init; } public int? EventSubscriptionsMask { get; init; } public bool IsEnabled { get; init; } }
```

---

## 4. Pipeline actions & triggers

| Action `Type` | Parameters | Behavior |
|---|---|---|
| **`vts_request`** | `{ string RequestType, string PayloadJson }` | raw VTS request (full-surface escape hatch). |
| **`vts_load_model`** | `{ string Model }` | load a model by id/name. |
| **`vts_trigger_hotkey`** | `{ string Hotkey }` | trigger a hotkey by id/name. |
| **`vts_set_expression`** | `{ string Expression, bool Active }` | toggle an expression. |
| **`vts_move_model`** | `{ VtsMove }` | move/rotate/scale the model. |
| **`vts_color_tint`** | `{ VtsColorTint }` | tint art meshes. |

**Trigger:** `vts_event` (sub-types: `model_loaded`, `hotkey_triggered`, `model_clicked`, `tracking_changed`, …), registered as an `event` kind. Default-subscribed to low-volume events; high-frequency tracking opt-in (D4).

---

## 5. REST surface

Controller `VtsController`, `[Route("api/v{version:apiVersion}/channels/{channelId:guid}/vts")]` — the channel is a route segment (`channelId` = the target tenant), and the paths below are relative to that prefix. `[Authorize]`; Gate-2 keys (mirror the `obs:*` keys).

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/connection` | — | `StatusResponseDto<VtsConnectionDto>` | management / Moderator · `vts:config:read` |
| PUT | `/connection` | `UpsertVtsConnectionRequest` (`Mode`, `Endpoint?`, `EventSubscriptionsMask?`, `IsEnabled`) | `StatusResponseDto<VtsConnectionDto>` | management / Broadcaster · `vts:config:write` |
| POST | `/connection/authorize` | — | `StatusResponseDto<bool>` | management / Broadcaster · `vts:config:write` |
| POST | `/connection/rotate-bridge-token` | — | `StatusResponseDto<VtsConnectionDto>` | management / Broadcaster · `vts:config:write` |
| GET | `/inventory` | — | `StatusResponseDto<VtsModelInventory>` | management / Moderator · `vts:config:read` |
| POST | `/control` | `{ string RequestType, string PayloadJson }` | `StatusResponseDto<VtsRequestResult>` | management / Moderator · `vts:control` |

Seed in `roles-permissions.md`: **`vts:config:read`** (Moderator 10, `Low`), **`vts:config:write`** (Broadcaster 40, `Low`), **`vts:control`** (Moderator 10, `Low`).

---

## 6. DI & testing

No per-module installer (there is no `AddVts()`): the `AddInfrastructure` scans bind the module (backend-structure.md §4), plus one explicit block in `AddInfrastructure` for the transport. `IVtsControlService`→`VtsControlService` and `IVtsConnectionService`→`VtsConnectionService` (Scoped by the `I<X>Service` convention; no per-entity repository class); `IVtsTransport`→`VtsTransportRouter` (Singleton, the per-channel Mode router over `DirectVtsTransport`/`BridgeVtsTransport`); the six pipeline actions + `vts_event` trigger source auto-discovered; the bridge reuses the OBS relay/election (`obs-control.md` §4). AEAD via `IFieldCipher`.

**Tests (prove behavior):** `AuthorizeAsync` performs the token handshake and persists the token **AEAD** (ciphertext, not plaintext); a session authenticates with the stored token before any control request; `vts_load_model` issues the right VTS request and a generic `vts_request` passes an arbitrary type through unchanged; on SaaS, control routes through the bridge with a single-executor leader and an idempotent `CommandId` (a duplicate relay delivery executes once); `vts_event` fires the bound pipeline on a subscribed event and high-frequency tracking events are **not** delivered unless opted in; a disabled/unconfigured connection rejects control with a typed failure (no transport call); rotating the bridge token invalidates the old one.

---

## 7. Decisions (resolved)

Transport mirrors `obs-control.md` (direct self-host / shared overlay relay SaaS) (D1); plugin-token auth stored AEAD (D2); full typed surface + generic `vts_request` (D3); VTS events as `vts_event` triggers, low-volume default-subscribed (D4); schema delta **P.19 `VtsConnection`**, one per channel, opt-in (D5).

---

<!-- merged-from: design/spec/stream-deck.md | last change 2026-09-30 -->

# Interface Specification — Stream Deck Integration (+ generic device pairing)

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** Elgato Stream Deck SDK (a plugin connects to a backend and binds keys to actions + key feedback — the client artifact). Corpus: `automation-api.md` (THE surface this rides — `invoke`/`events`/`read` scopes, `AutomationApiToken` P.17, `IAutomationApiTokenService`, the WS `op`/`event` protocol); `platform-conventions.md` (`ICacheService` for ephemeral codes, `IDeploymentProfileService` for the backend URL); `scaling-qos.md` (`IRateLimiter` — brute-force guard on codes); `roles-permissions.md` (Gate-2). Locked schema `2026-06-16-database-schema.md` (Domain P — reuses P.17, no new table).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json.

> **Why.** A first-party Stream Deck integration is "a good first-party solution" precisely because the hard part already exists: the **Automation API** lets any external tool run pipelines, subscribe to events, and read state. So this is **not** a new control plane — it's (1) a thin **Elgato Stream Deck plugin** that consumes the Automation API (keypress → `invoke`; event → key title/value/state), and (2) the one backend convenience that makes it frictionless: **device pairing** so the user never copy-pastes a token or URL. The pairing flow is **generic** — Stream Deck is the first consumer; Touch Portal, Companion, and a mobile remote use the same flow.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **The plugin is a client of the Automation API — no new control plane.** Keypress → `POST /automation/v1/invoke` (scope `invoke`); the music plugin ships 23 static actions (`streamdeck-plugin.md` P1) and the OBS plugin ships 23 (`obs-control.md` §5). A generic "Run pipeline" action whose picker is populated from `GET /automation/v1/pipelines` (scope `read`) is **not built** (open, S110); live key feedback (title/value/state) is driven client-side from the WS event stream (scope `events`) against the public event catalog. Server-driven "Decks" layouts (Streamer.bot-style) are **not built** — key mapping + feedback live in the plugin, by decision. |
| D2 | **Generic device pairing — no token copy-paste.** The dashboard "Connect a device" mints a **short-lived single-use pairing code** (8 chars, ~5-min TTL, in `ICacheService`); the device exchanges it at `POST /automation/v1/pair` for `{ backendUrl, token, scopes }`. The redeemed token is a freshly-minted `AutomationApiToken` (P.17) scoped `invoke`+`events`+`read`, **named after the device**. Codes are single-use and rate-limited (brute-force guard). |
| D3 | **Paired devices are normal tokens.** A paired device appears in the `automation:tokens` list and is **revoked** like any token (revoking unpairs the device). No separate device registry, no new table — pairing is a distribution convenience over P.17. |
| D4 | **Key feedback rides the event stream.** The plugin subscribes to chosen public events (`GET /api/v1/automation/events/catalog`) and updates keys itself; the backend only streams events (no Stream-Deck-specific push). |
| D5 | **The plugins are client artifacts** (Elgato SDK / TypeScript, one npm workspace under `tools/streamdeck/`: `music/` (`NomNomzBot Music`, 23 actions), `obs/` (`NomNomzBot OBS`, 23 actions) and the non-installable `shared/` connection/pairing/token library), each distributed via the Elgato Marketplace + our releases. This spec defines the **integration contract + pairing** (the backend surface), not the plugins' internal code. |
| D6 | **Schema: none.** Pairing codes are ephemeral (`ICacheService`); the credential is `AutomationApiToken` (P.17). Adds three endpoints: mint-code (management), redeem (data plane, code-gated), refresh (data plane, token-authed — D8). |
| D7 | **Automatic local-loopback handoff — no typed code on the golden path.** The plugin runs a local HTTP listener (`127.0.0.1:{ephemeralPort}`, CORS-restricted to the resolved dashboard origin) from the moment it starts. Its onboarding state (first run / not-yet-paired) registers the listener's port via `localStorage`/a well-known discovery file the dashboard's "Connect a device" button probes (`fetch('http://127.0.0.1:{port}/nomnomz/pair-handoff')` across a small fixed candidate-port range — the same loopback-discovery pattern used by Docker Desktop / Spotify Desktop / 1Password browser↔app handoff). On click: the dashboard mints the code exactly as D2 describes, then **posts the code + the dashboard's own resolved origin** straight to the listener instead of only displaying it. The plugin receives `{ code, backendUrl }`, redeems it against `POST /automation/v1/pair` itself, and finishes onboarding with zero user typing. **Manual code entry (D2) is retained as the fallback** — it's the only path when the plugin isn't reachable on loopback (a different machine, a remote/LAN self-host device, Touch Portal on a phone) — so nothing here removes the generic primitive, it only adds an automated delivery transport for the common same-machine case. The loopback listener trusts nothing by identity — the code itself is still the single-use, rate-limited, ~5-min-TTL credential (D2); a page other than the real dashboard POSTing a guessed code gains nothing beyond what guessing the code already risked. |
| D8 | **Tokens live 30 days and self-refresh — no re-pairing on a healthy device.** A token minted via `RedeemCodeAsync` (D2) gets `ExpiresAt = now + 30 days` (previously unset/no-expiry — a headless device token should expire if abandoned, unlike a human-managed dashboard-created token, which keeps choosing its own `ExpiresAt`/no-expiry via the existing management-plane `CreateAsync`). New self-service data-plane endpoint `POST /automation/v1/refresh` (token-authed by the token being refreshed, any scope) rotates the secret **in place** — same `Id`/`Name`/`Scopes`/`AllowedPipelineIds`, new `TokenHash`/`TokenPrefix`, `ExpiresAt` reset to `now + 30 days` — and returns the new one-time secret; the old secret stops authenticating immediately. The plugin checks its stored token's remaining lifetime on every startup and roughly daily while running, refreshing proactively once under a 7-day threshold. A token that expires **without** ever refreshing (device offline for 30+ days) fails auth on next use with a typed `TOKEN_EXPIRED` result — the plugin's error path re-runs the D7 handoff automatically rather than surfacing a dead key to the user. |

**Open — pairing row.** The as-built device-initiated pairing (`POST /automation/v1/pair/device/init` + `/pair/device/poll` on the data plane, `GET|POST /api/v1/automation/pair/device/approve` on the management plane; `streamdeck-plugin.md` P3) is referenced as "D9" in the plugin code but has no row in this table yet. The row is written once the Stream Deck owner question on it is answered; until then D2/D7 above describe the shipped backend codes, and `streamdeck-plugin.md` P3 describes the as-built device flow.

---

## 1. Entities

**None.** Reuses `AutomationApiToken` (P.17, `automation-api.md`). Pairing codes live in `ICacheService` (key `pair:{code}` → `{ broadcasterId, deviceLabel, scopes, expiresAt }`, single-use, ~5-min TTL).

---

## 2. Domain events

Reuses `AutomationTokenCreatedEvent` (`automation-api.md` §2) — a redeemed pairing mints a token, which emits the existing audit event (with the device label as the token name). No new events.

---

## 3. Service interface

Namespace `NomNomzBot.Application.AutomationApi` (beside the automation services). `Task<Result<T>>`.

```csharp
public interface IAutomationPairingService
{
    // Dashboard: mint a single-use code (cached, TTL). The device will redeem it for a scoped token.
    Task<Result<PairingCodeDto>> MintCodeAsync(Guid broadcasterId, Guid actorUserId, MintPairingCodeRequest request, CancellationToken ct = default);

    // Device: redeem the code → backend URL + a freshly-minted AutomationApiToken (via IAutomationApiTokenService).
    // Single-use (consumed on success); rate-limited; invalid/expired/used → typed failure.
    // ExpiresAt on the minted token is now+30 days (D8) — a paired device token is not the no-expiry
    // default a human-managed dashboard-created token gets.
    Task<Result<PairingRedemptionDto>> RedeemCodeAsync(string code, DeviceInfo device, CancellationToken ct = default);
}

public sealed record MintPairingCodeRequest(string DeviceLabel, IReadOnlyList<string> Scopes); // scopes ⊆ invoke|events|read
public sealed record PairingCodeDto(string Code, DateTime ExpiresAt);
public sealed record DeviceInfo(string Kind, string? Name);   // Kind: "streamdeck" | "touchportal" | "mobile" | …
public sealed record PairingRedemptionDto(string BackendUrl, string Token, IReadOnlyList<string> Scopes, DateTime TokenExpiresAt);

// ── Self-refresh (D8) — data plane, token-authed by the token being refreshed ──────────────────
public interface IAutomationApiTokenService
{
    // ...existing ListAsync/CreateAsync/RotateAsync/RevokeAsync/GetEventCatalogAsync (automation-api.md §3)...

    // Rotates the CALLING token's secret in place: same Id/Name/Scopes/AllowedPipelineIds, new
    // TokenHash/TokenPrefix, ExpiresAt reset to now+30 days. Old secret invalidated immediately.
    // No Gate-2 check — a valid token may always refresh itself; this is not a management operation.
    Task<Result<IssuedAutomationTokenDto>> RefreshSelfAsync(AutomationPrincipal principal, CancellationToken ct = default);
}
```

`MintCodeAsync` defaults scopes to `invoke`+`events`+`read` (never `chat` for a key-bound device unless explicitly added). `RedeemCodeAsync` calls `IAutomationApiTokenService.CreateAsync` with `ExpiresAt = now + 30 days` (D8) (token name = `"{DeviceInfo.Kind}: {DeviceLabel}"`, falling back to the mint-time label; a same-name re-pair disambiguates with the code's tail instead of failing) and returns the one-time secret + the resolved `BackendUrl` — **as built 2026-07-17: from `HttpRequest.ResolvePublicOrigin(configuration)`** (`PublicOriginExtensions`), the platform's access-origin source (`App:BaseUrl` → forwarded request origin → loopback), because `IDeploymentProfileService.Current` carries no URL; the controller resolves it from the redeeming request and passes it in.

---

## 4. REST surface

`AutomationPairingController`. Three endpoints across the two planes (see `automation-api.md` §4–§5).

| Verb | Path | Auth | Request | Response | Gate / guard |
|---|---|---|---|---|---|
| POST | `/api/v1/automation/pair-codes` | JWT | `MintPairingCodeRequest` | `StatusResponseDto<PairingCodeDto>` | management / Broadcaster · `automation:tokens:write` (minting a pairing code = minting a token) |
| POST | `/automation/v1/pair` | **code only** | `{ string Code, DeviceInfo Device }` | `StatusResponseDto<PairingRedemptionDto>` | unauthenticated-but-code-gated; `IRateLimiter` brute-force guard (per-IP + global code-attempt bucket) |
| POST | `/automation/v1/refresh` | API token (any scope) | `{}` | `StatusResponseDto<IssuedAutomationTokenDto>` | token-authed (`IAutomationTokenAuthenticator`); D8 self-refresh, no Gate-2 |

The plugin-side loopback listener (D7) is **not** a backend route — it's an HTTP server the plugin itself runs locally; the dashboard's browser JS is the client calling it (`fetch('http://127.0.0.1:{port}/nomnomz/pair-handoff', { method: 'POST', body: { code, backendUrl } })`), CORS-restricted to accept only the resolved dashboard origin.

No new Gate-2 keys — pairing reuses `automation:tokens:write` (mint) and the code itself authorizes redemption; refresh needs no Gate-2 (a valid token refreshing itself is not a privilege-escalating action).

---

## 5. DI & testing

`AddAutomationApi()` (`automation-api.md`) also registers `IAutomationPairingService`→`AutomationPairingService` (Scoped). The `/automation/v1/pair` route is on the data-plane route group but **before** the API-token auth handler (it has no token yet — the code is the credential).

**Tests (prove behavior):** `MintCodeAsync` returns a code that resolves (within TTL) to the right broadcaster + scopes in cache; `RedeemCodeAsync` with a valid code mints an `AutomationApiToken` named for the device with exactly the minted scopes (default excludes `chat`) and `ExpiresAt = now+30d`, returns the backend URL + one-time secret, and **consumes** the code (a second redeem of the same code fails); an expired or unknown code fails with no token minted; the brute-force guard denies after N bad attempts with `Retry-After`; revoking the paired token (via the existing token API) invalidates the device's access (subsequent `invoke` is rejected); a device requesting `chat` scope without it being granted at mint time does not receive it; `RefreshSelfAsync` rotates the secret in place (same `Id`, new `TokenHash`/`TokenPrefix`, `ExpiresAt` pushed out another 30 days) and the **old** secret stops authenticating immediately after; refreshing a revoked or fully-expired token fails typed (`TOKEN_REVOKED`/`TOKEN_EXPIRED`), never silently re-minting.

---

## 6. Decisions (resolved)

Plugins are thin Automation-API clients (music 23 actions, OBS 23 actions; generic Run pipeline not built, S110), no new control plane, no server-driven Decks (D1); generic single-use rate-limited pairing code → scoped token, no copy-paste (D2); paired devices are ordinary revocable P.17 tokens (D3); key feedback via the event stream + public catalog (D4); the plugins are client artifacts in the `tools/streamdeck/` workspace (D5); no schema — codes in cache, credential is P.17, three endpoints added: mint, redeem, refresh (D6); automatic same-machine loopback handoff with manual-code fallback retained for remote/other-machine devices (D7); 30-day self-refreshing device tokens via a token-authed `POST /automation/v1/refresh`, proactive refresh under a 7-day threshold, auto-re-handoff on hard expiry (D8).

---

<!-- merged-from: design/spec/streamdeck-plugin.md | last change 2026-09-30 -->

# Interface Specification — Elgato Stream Deck Plugin (client artifact)

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** Elgato Stream Deck SDK v2 (`com.elgato.streamdeck`, Node.js/TypeScript plugin runtime, `manifest.json` action registry, property inspector = per-action HTML page, `setImage`/`setTitle`/`setState`/`sendToPropertyInspector` websocket protocol between the Stream Deck app and the plugin process). Corpus: `stream-deck.md` (the backend contract — pairing D2/D7, token lifecycle D8; this plugin is the device side and restates none of it); `music-automation-controls.md` (the `music_*` pipeline actions — 19 specified there, plus `music_volume_up`/`music_volume_down`/`music_volume_mute` added since — + `GetNowPlayingAsync`/`GetDevicesAsync`/`GetPlaylistsAsync` reads + `song.changed` event this plugin's keys drive/display); `automation-api.md` (§1 WS protocol `op`/`id`/`response`/`event` shape, `D3` auth-transport: native tools use `Authorization: Bearer`).
**Conventions (binding):** TypeScript, strict mode, `tools/streamdeck/` (D5, `stream-deck.md`) — an npm workspace with three packages: `shared/` (the connection/pairing/token layer, not itself an installable plugin), `music/` (installable plugin, UUID `bot.nomnomzbot.streamdeck.music`), and `obs/` (installable plugin, UUID `bot.nomnomzbot.streamdeck.obs`). No React/framework needed for property inspector pages — Elgato's own `sdpi-components` web components (their documented PI toolkit) keep the PI dependency-free and consistent with every other Elgato plugin's look.

> **Why.** `stream-deck.md`/`music-automation-controls.md` built the entire backend contract this plugin rides — a token, a WS event stream, a REST invoke/read surface. This spec is the client: what ships to the Elgato Marketplace, how the backend music actions become clearly-labeled Stream Deck actions — 23 in the shipped manifest (owner: no partial grouping — every capability gets its own tray entry with its own description, plain streamer-friendly language over technical terms); the generic Run pipeline key is not built yet (open, S110), and how a key shows *live* state (elapsed time, shuffle/repeat/favorite) without polling.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| P1 | **23 static music actions, one tray entry each.** The shipped `music/` manifest (`bot.nomnomzbot.streamdeck.music.sdPlugin/manifest.json`) declares **23** actions under the plugin-level category **"NomNomzBot Music"** (manifest `Category`; the OBS plugin's manifest uses **"NomNomzBot OBS"**). They are the 19 `music-automation-controls.md` §3.1 types plus **Now Playing** (cover art + scrolling title/artist marquee, tap toggles playback — invokes `music_play_pause`), **Volume Up**, **Volume Down** and **Volume Mute/Unmute** (`music_volume_up` / `music_volume_down` / `music_volume_mute`). Every action ships its own icon, name and a one-line tooltip stating exactly what it does (e.g. Save Track: *"Adds the currently playing track to your Liked Songs."*). Discrete and toggle/cycle variants (`music_play` vs `music_play_pause`, `music_save_track` vs `music_toggle_saved`, …) are **both** present as distinct tray entries — never merged, per owner direction. **Open — S110:** the generic **"Run pipeline"** action (category "NomNomzBot"; a property-inspector picker fed from `GET /automation/v1/pipelines`, key invokes the chosen `pipelineId` with optional `{var}` params) is **not built** — no manifest row, no action class, no picker page exist today. `GET /automation/v1/pipelines` and `POST /automation/v1/invoke` are ready on the backend; only the plugin side is missing. |
| P2 | **One shared connection, many key instances.** The Elgato plugin process is a **singleton** per running Stream Deck app (SDK contract) — it owns exactly one WS connection to `/automation/v1/stream` and one in-memory `NowPlayingState` (from `GetNowPlayingAsync` on connect, then kept live by `song.changed` events). Every action instance (however many keys use NomNomzBot actions) reads from this one shared state — no per-key polling, no per-key WS connection. |
| P3 | **Onboarding is plugin-driven device-flow pairing (`stream-deck.md` D9; the D7 loopback handoff and the D2 code fallback are not what shipped).** On launch, and again whenever pairing is lost, the plugin calls `runDeviceFlowLoop` (`shared/src/pairing.ts`). If it holds no pairing it opens its own local page (`shared/src/authWindow.ts`, an HTTP server on `127.0.0.1:21617`, opened in the operator's default browser) with a "Bot URL" field (default `http://localhost:5080`) and an **Authorize** button. Authorize calls `POST /automation/v1/pair/device/init`, opens the returned `verificationUri` (the backend's own approval page, `/api/v1/automation/pair/device/approve?code=…`) in a second tab, and polls `POST /automation/v1/pair/device/poll` at the server-given interval until an operator approves. On approval it stores `{ backendUrl, token, tokenExpiresAt, deviceKind }` in Stream Deck global settings and starts the WS stream. There is **no "Not connected" key face** and no in-key connect button: a key pressed while unpaired calls `showAlert()`. The property inspector (`ui/settings.html`) shows pairing status (starting / waiting for approval with the link / last error and retry / paired with expiry) and the Host field; it never redeems anything itself. |
| P4 | **Key feedback: SVG data-URI via `setImage`, no native canvas.** Every key image is an SVG built in `nowPlaying/keyRenderer.ts` (icon + optional text such as `mm:ss`, per-key background colour) and pushed as `data:image/svg+xml;base64,…` through the SDK's `setImage`. SVG needs no native image library, so a fresh install works with no bundled Cairo/Skia. Play/Pause-with-elapsed-time redraws on a 1 s `setInterval` that extrapolates position from the last `song.changed` anchor (`positionMs` + `receivedAt` + `Date.now()`; `widget-sdk.md` §9 pattern reused client-side). Toggle keys (Favorite, Shuffle, Volume Mute) swap between icon variants (`favorite-outline`/`favorite-filled`, `shuffle-off`/`shuffle-on`, `volume`/`volume-mute`) on every `song.changed` push, and a key whose provider-side `actions.disallows` flag blocks it renders dimmed. The manifest still declares `States` for the two-state actions. |
| P5 | **Device/playlist pickers live in the property inspector, fetched once pairing exists.** `music_transfer_device` and `music_add_to_playlist`/`music_remove_from_playlist` PIs call `GET /automation/v1/music/devices` / `/music/playlists` (via the plugin's Node backend proxying — PI pages can't hold the bearer token themselves, they message the plugin process via the SDK's `sendToPlugin`, which does the authed fetch and relays results back) and render a native `sdpi-select` dropdown (device name / playlist name + track count). Selecting an entry stores its id in the action's per-key `Settings` (`playlistId`/`deviceId`), used as the `{var}`-substituted param on invoke. |
| P6 | **Invoke path: REST, not WS.** Keypresses call `POST /automation/v1/invoke` with the action's `Type` + resolved params (WS is for the event subscription only, per `automation-api.md` D1/D4's plane split) — matches how the backend already expects `invoke` scope to be used; no new invocation path. |
| P7 | **Token lifecycle owned by the plugin process, not per-key (`stream-deck.md` D8).** The plugin implements the D8 device side (startup + daily check, proactive refresh under the D8 threshold) and persists the secret to Stream Deck **global settings** (`setGlobalSettings`, the SDK's per-plugin encrypted-at-rest-by-the-OS-keychain-where-available store — matches the native dashboard app's own keychain-token pattern). An HTTP 401 on any call (an expired or revoked token — the wire carries no `TOKEN_*` code, only the status) or a hard-expired token at the startup/daily check clears the stored pairing (keeping the Host setting) and fires `onDisconnected`, which re-runs the P3 device flow. |

---

## 1. Action manifest (tray entries)

`manifest.json` `Actions[]`: **23** rows under the plugin-level category `"NomNomzBot Music"` (the 19 `music-automation-controls.md` §3.1 pipeline actions plus Now Playing and the three volume-step/mute keys, P1). The generic **Run pipeline** row is **not built** (open, S110) and is listed last for reference only. `Name`/`Tooltip` are the plain-language surface (not the backend `Type` string), `UUID = bot.nomnomzbot.streamdeck.music.<slug>` in the `music/` plugin's own manifest (OBS actions carry `bot.nomnomzbot.streamdeck.obs.<slug>` in the `obs/` plugin's manifest — 23 actions under category `"NomNomzBot OBS"`, specified in `obs-control.md` §5 (the pipeline actions its keys invoke); each plugin ships its own `manifest.json`, per §2).

| Backend `Type` | Stream Deck `Name` | Tooltip | Key rendering | PI fields |
|---|---|---|---|---|
| `music_play` | Play | "Resumes playback." | static icon | — |
| `music_pause` | Pause | "Pauses playback." | static icon | — |
| `music_play_pause` | Play/Pause | "Toggles playback and shows the elapsed time of the current track." | dynamic SVG (P4) | — |
| `music_next` | Next Song | "Skips to the next track." | static icon | — |
| `music_previous` | Previous Song | "Goes back to the previous track." | static icon | — |
| `music_play_pause` | Now Playing | "Real cover art with a scrolling title/artist marquee; taps toggle playback." | dynamic SVG, cover art (P4) | — |
| `music_set_volume` | Set Volume | "Sets playback volume to a fixed level." | static icon + title `{volume}%` | volume slider (0-100) |
| `music_volume_up` | Volume Up | "Raises playback volume by a step." | static icon | step (default 10) |
| `music_volume_down` | Volume Down | "Lowers playback volume by a step." | static icon | step (default 10) |
| `music_volume_mute` | Volume Mute/Unmute | "Mutes if audible, or unmutes to a configured level if muted. Icon reflects the real current volume." | 2-state, live (P4) + title = volume % | unmute level (default 50) |
| `music_seek` | Seek | "Jumps to a specific point in the current track." | static icon | position (seconds) input |
| `music_set_shuffle` | Set Shuffle | "Turns shuffle on or off." | 2-state (P4) | on/off select |
| `music_toggle_shuffle` | Toggle Shuffle | "Switches shuffle on/off and shows the current state." | 2-state, live (P4) | — |
| `music_set_repeat` | Set Repeat Mode | "Sets repeat to Off, Track, or Playlist/Album." | title = mode | mode select |
| `music_cycle_repeat` | Cycle Repeat Mode | "Cycles repeat Off → Track → Playlist/Album and shows the current mode." | title, live | — |
| `music_transfer_device` | Switch Playback Device | "Moves playback to a chosen device." | static icon | device picker (P5) |
| `music_save_track` | Save Track | "Adds the currently playing track to your Liked Songs." | static icon | — |
| `music_unsave_track` | Remove Saved Track | "Removes the currently playing track from your Liked Songs." | static icon | — |
| `music_toggle_saved` | Favorite Toggle | "Adds/removes the current track from your Liked Songs and shows whether it's saved." | 2-state, live (P4) | — |
| `music_add_to_playlist` | Add to Playlist | "Adds the currently playing track to a chosen playlist." | static icon | playlist picker (P5) |
| `music_remove_from_playlist` | Remove from Playlist | "Removes the currently playing track from a chosen playlist." | static icon | playlist picker (P5) |
| `music_follow_artist` | Follow Artist | "Follows the current track's artist." | static icon | — |
| `music_unfollow_artist` | Unfollow Artist | "Unfollows the current track's artist." | static icon | — |
| *(pipeline invoke: `pipelineId` + params)* — **NOT BUILT, open (S110)** | Run pipeline | "Runs one of your bot's pipelines (a command, event response or timer action chain)." | static icon + title = pipeline name | pipeline picker (from `GET /automation/v1/pipelines`, P1) + optional `{var}` params |

---

## 2. Plugin process architecture

An npm workspace of three packages — one shared library plus one installable plugin per action
group, each with its own `manifest.json`, so Music and OBS ship and version independently:

```
tools/streamdeck/
  package.json                 # workspace root: {"workspaces": ["shared", "music", "obs"]}
  shared/                      # @nomnomzbot/streamdeck-shared — NOT an installable plugin
    src/
      automationClient.ts      # WS subscribe (song.changed) + REST invoke/read/refresh (P6, P7)
      pairing.ts                # runDeviceFlowLoop entry point (P3)
      tokenStore.ts             # global-settings read/write, refresh-timer (P7)
      deviceFlow.ts             # /pair/device/init + /pair/device/poll client (P3)
      deviceFlowState.ts        # status the property inspector reads
      authWindow.ts             # local 127.0.0.1:21617 Authorize page (P3)
      index.ts                  # barrel
    tests/
  music/                        # installable plugin, UUID bot.nomnomzbot.streamdeck.music
    bot.nomnomzbot.streamdeck.music.sdPlugin/
      manifest.json             # SDK manifest: 23 music actions + plugin metadata (no Run pipeline yet, S110)
      ui/                       # property-inspector pages (see below)
    src/
      plugin.ts                 # SDK entrypoint — singleton connection owner (P2)
      nowPlaying/
        state.ts                 # shared NowPlayingState (P2), anchor+extrapolation (P4)
        keyRenderer.ts            # SVG data-URI renderer for icon, play/pause+time and cover-art keys
      actions/
        <one file per manifest action>.ts   # SDK action class: onKeyDown → invoke; onWillAppear → subscribe to state
    tests/
  obs/                          # installable plugin, UUID bot.nomnomzbot.streamdeck.obs
    bot.nomnomzbot.streamdeck.obs.sdPlugin/
      manifest.json
    src/
      plugin.ts
      keyRenderer.ts             # generic icon-key SVG renderer (no now-playing state)
      actions/
    tests/
```

Both plugins' `ui/` folders (property inspector pages) hold `settings.html` (the plugin-level
pairing status + Host page) + `shared.js` (`sdpi-components` base), `appearance-only.html` (background
colour only) and `simple-param.html` (one numeric/select field), plus per-action picker pages selected
by each action's own `PropertyInspectorPath` in its plugin's `manifest.json`:
- `music/ui/`: `device-picker.html`, `playlist-picker.html`.
- `obs/ui/`: `scene-picker.html`, `input-picker.html`, `input-volume-picker.html`, `media-picker.html`,
  `scene-source-picker.html`, `screenshot-picker.html`, `source-filter-picker.html`,
  `transition-picker.html`.
- No `pipeline-picker.html` exists — it arrives with Run pipeline (S110).

Every action file follows the same shape: `onWillAppear` registers the key with `keyRenderer`/`state` for live repaint; `onKeyDown` resolves its `Settings` (device/playlist id, volume, etc.) and calls `automationClient.invoke(Type, params)`; a shared error path flashes the key via `showAlert()` (SDK built-in) and logs the backend's reason (`AutomationApiError.errorCode ?? message`) to the plugin log — never a silent no-op, matching the project's "truthful data, not fake enforcement" standard. The wire carries the error kind as an HTTP status plus a `message`, not a typed code: a 401 is the one status that means "token dead" and triggers the P7 re-pair. The reason is not shown on the key; the plugin log is where it lives.

---

## 3. Distribution

Elgato Marketplace submission (`.streamDeckPlugin` package, Elgato's signing/review process) + attached to our own GitHub releases (mirrors `stream-deck.md` D5). No auto-update mechanism beyond what the Marketplace/Elgato's own plugin updater provides — the plugin has no opinion on its own distribution channel beyond packaging correctly for both.

---

## 4. Testing

Elgato plugins run inside the Stream Deck app, not a normal test runner — testing is necessarily more integration-flavored than the C# backend's unit-test standard:
- `automationClient`/`state`/`keyRenderer`/`tokenStore`/`deviceFlow` are plain TypeScript modules with no SDK dependency — **unit-testable in isolation** (Vitest): anchor+extrapolation math produces the right `mm:ss` at a given offset; refresh-timer fires under the 7-day threshold and not above it; a 401 response clears the stored pairing and fires the disconnect listeners.
- Action classes (`onKeyDown`/`onWillAppear`) are thin SDK glue — verified by a manual pass against a real Stream Deck + a real paired dev-channel bot (this project's standard "validate every element live" bar applies here exactly as it does to dashboard UI): every one of the 23 music keys pressed once (plus a Run pipeline key once S110 lands), live state confirmed against the dashboard's own now-playing display, favorite/shuffle keys toggled and re-toggled to confirm the icon matches server truth after a refresh.

---

## 5. Decisions (resolved)

23 plain-language, individually-described music tray actions; the generic Run pipeline action is open (S110) (P1); one shared singleton connection + state for all key instances (P2); plugin-driven device-flow pairing through a local Authorize page (P3); SVG data-URI keys via `setImage`, 2-state icon swaps for booleans (P4); device/playlist pickers in the PI via plugin-proxied authed reads (P5); invoke rides REST, WS is subscribe-only (P6); token refresh owned by the plugin process on a daily timer + 7-day threshold (P7).

---

<!-- merged-from: design/spec/webhooks.md | last change 2026-09-30 -->

# Webhooks — Interface Specification (implementable)

**Subsystem area:** user / third-party **webhooks**, both directions —
- **Inbound:** an external service (Ko-fi, GitHub, Zapier/IFTTT/Make, Stream Deck, any Standard-Webhooks sender) `POST`s to a per-channel opaque URL; the request is verified per-adapter, deduped, journaled as a first-class event, and fanned out to the channel's pipelines/event-responses.
- **Outbound:** the channel emits signed `POST`s to author-configured endpoints (Standard Webhooks signing) when a pipeline action fires, with at-least-once delivery, retry, dead-letter, and auto-disable.

**Out of scope here — provider-specific webhook controllers.** Kick's chat/event webhook (`KickWebhookController`, `POST /api/v1/webhooks/kick`, verified by `IKickWebhookVerifier` against Kick's RSA public key) and Stripe's billing webhook (`BillingWebhookController`, `POST /api/v1/billing/webhooks/stripe`, `IStripeWebhookHandler` + `StripeWebhookSignature`) each have their own controller, verifier and handler. They do **not** go through the token-addressed ingest plane, the `WebhookAdapterKind` seam or `InboundWebhookEndpoint` rows described below.

This is **distinct from Twitch EventSub** (`twitch-eventsub.md`) — that is the platform's *own* first-party ingest of Twitch's events. This subsystem is the *user-facing* integration surface for arbitrary third parties. The two share only the journal (`event-store.md`) and the in-box HMAC verifier *pattern*; they are separate subsystems with separate addressing, separate registries, and separate adapters.

**Status:** implemented (shipped) — see the *Implementation status* note below for where the code departs from this spec. Namespace is `NomNomzBot.*` in every `.cs` file; folders/products are `NomNomzBot.*`.

**Grounding:**
- Locked schema — new Domain H sub-block H.8–H.10 (Webhooks); reuses O.1 `EventJournal` (+`Source="webhook"`), O.4 `IdempotencyKey`, H.7 `HttpEgressAllowlist`. `.claude/docs/design/2026-06-16-database-schema.md`.
- Reused contracts (do **not** reinvent): `event-store.md` (§3.1 `IEventJournal`, §3.7 `ITenantSequenceAllocator`, §3.10 `IIdempotencyGuard`), `commands-pipelines.md` (§3.8 `IEventResponseService.TriggerAsync`, §6.1 `ICommandAction`, §6.3 template engine, H.1 `Pipeline.TriggerKind`, I.2 `EventResponse`), `code-execution-sandbox.md` (§7 SSRF egress: `egress-allowlisted` named client + `ConnectCallback` pinned-IP connect, H.7 allowlist — built as `NomNomzBot.Infrastructure/Sandbox/EgressHttpClient.cs` + `EgressAddressGuard.cs`; note there is **no `http_request` pipeline action** in the code — the egress client's callers are listed in `code-execution-sandbox.md` §7.1), `gdpr-crypto.md` (§3.1 `IKeyVault`, §3.2 `IFieldCipher`, §3.4 `ISubjectKeyService`), `platform-conventions.md` (Channels.OverlayToken addressing model, §3.7 `IRateLimiterPartitionStore`, §3.8 `IRunOnceGuard`, `ExposureModel`), `twitch-eventsub.md` (§3.6 `IWebhookSignatureVerifier` in-box HMAC pattern — mirrored, not shared).
- Stack — `.claude/docs/design/2026-06-16-stack-and-dependencies.md` (in-box crypto only, hand-rolled HTTP egress, EF Core 10, profile adapters, Newtonsoft for `[VC:JSON]`).

### Binding conventions applied here
- .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (no `.Result`/`.Wait`).
- `Result<T>` (`NomNomzBot.Application.Common.Models`) over exceptions/null. `Result` for void-success. Never return null.
- Repository + `IUnitOfWork` (`NomNomzBot.Application.Contracts.Persistence`) — no raw `DbContext` in services/controllers.
- DI via typed interfaces; **no MediatR, no Roslyn**.
- Responses: `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/...")]`.
- App JSON: **Newtonsoft.Json** for `[VC:JSON]` EF converters (schema §1.4). **Inbound webhook bodies are untrusted** — they are read as a **raw buffered byte body** for signature verification, then parsed with `System.Text.Json` in `.Strict` mode (hot, untrusted path), exactly as `twitch-eventsub.md` parses wire frames. App-facing DTOs ride the host's System.Text.Json.
- Surrogate PKs = `Guid` via `Guid.CreateVersion7()`; append-only delivery log uses `bigint` identity PK. Twitch ids are indexed attribute columns, never keys. Tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`).
- Soft-delete (`IsDeleted`/`DeletedAt`) global filter on `[soft-delete]` tables; append-only tables carry `CreatedAt` only and do **not** inherit `UpdatedAt`/soft-delete.
- **In-box crypto only.** `System.Security.Cryptography.HMACSHA256` + `CryptographicOperations.FixedTimeEquals`; **no 3rd-party** signing/verification library. Signing/verification secrets are stored as AEAD ciphertext via `gdpr-crypto.md`'s `IFieldCipher`/`ISubjectKeyService` (AES-256-GCM, AAD binds tenant+endpoint), exactly as integration tokens are.

> **Implementation status: shipped.** The subsystem is live in `server/src` (inbound ingest, outbound delivery, retry drain, `send_webhook` action, management controller, dashboard endpoints). This spec was written clean-slate, so where the code departs from it the **code is the as-built truth** and each departure is called out in the section it touches. The consolidated list of deviations:
>
> 1. **Module-first layout, not layer-first.** Domain: `NomNomzBot.Domain/Webhooks/{Entities,Enums,Events}/` (namespaces `NomNomzBot.Domain.Webhooks.*`). Contracts: `NomNomzBot.Application/Contracts/Webhooks/` (all six interfaces, including both endpoint services — there is no `NomNomzBot.Application.Services.Webhooks`). DTOs: one file, `NomNomzBot.Application/DTOs/Webhooks/WebhookDtos.cs`. Infrastructure: `NomNomzBot.Infrastructure/Webhooks/` (dispatchers, endpoint services, signer, verifier, renderer, catalogue, fan-out hook, `Adapters/`, `EventHandlers/`, `PipelineActions/`) plus `NomNomzBot.Infrastructure/BackgroundServices/WebhookDeliveryWorker.cs`. EF configurations sit flat in `NomNomzBot.Infrastructure/Platform/Persistence/Configurations/`.
> 2. **Seven adapter kinds, one class per provider** (§2, §9): `Kofi`, `Github`, `Generic`, `Fourthwall`, `Shopify`, `Patreon`, `Buymeacoffee`. There is no `Supporter` umbrella adapter and no `CustomData` kind.
> 3. **Secrets use `ITokenProtector`, not `ISubjectKeyService.ProtectAsync`** (§1, §3.1, §8). One sealed-envelope column per secret; there are no separate cipher/nonce columns.
> 4. **`IWebhookDeliveryWorker` does not exist.** Retry is `WebhookRetryProcessor` (scoped) driven by `WebhookDeliveryWorker` (a `BackgroundService`) — §3.7.
> 5. **Inbound dedup rides the journal, not `IIdempotencyGuard`** (§3.2). Outbound enqueue takes **no** idempotency claim. Idempotency is an open owner question.
> 6. **Inbound rate limiting is the ASP.NET `Anonymous` rate-limit policy on the controller**, not the two-tier `IRateLimiterPartitionStore` design (§5.2). Rate limiting is an open owner question.
> 7. **`payload.*` taint (§7.1) is not built.** No `TaintedVariables` sub-bag, no `tainted_payload_in_sensitive_param` validator rule. Taint is an open owner question.
> 8. **The delivery retry cap is not built** (§11.2). Backoff is 30 s doubling to a 1 h ceiling with jitter and each delivery keeps retrying until the endpoint's consecutive-failure counter reaches 20 and auto-disables it. There is no per-delivery `MaxAttempts` dead-letter. The retry cap is an open owner question.
> 9. **No `IIdempotencyGuard`, no `WebhookSystemActor`, no `CausationId` cycle guard** — see §3.2, §3.2.2 and §9.
> 10. **Prerequisite gap: nothing creates `HttpEgressAllowlist` rows — S-EGRESS-ALLOWLIST-CRUD.** `OutboundWebhookEndpointService.CreateAsync` requires an enabled H.7 row for the FQDN and fails `EGRESS_NOT_ALLOWED` otherwise; today no service, controller or seeder inserts one, so outbound endpoints can be created only where a row already exists.
> 11. **The two-policy header/body split and the byte clamps (§3.6, §8, §8.1) are design intent, not code** — see §8.1.
> 12. **Outbound endpoints add `BodyIsJson`; deliveries add `RenderedBody`** (§1); routes add blast-radius, event-catalogue and delivery-retry (§5.1).
> 13. **Services read and write through `IApplicationDbContext` directly** (no `IUnitOfWork` repository layer), and the inbound/outbound endpoint services do not enforce `(BroadcasterId, Name)` uniqueness (§1).

---

## 1. Entities (locked-schema, this subsystem owns)

New Domain H sub-block **H.8–H.10**, placed beside `HttpEgressAllowlist` (H.7) — webhooks are the user-facing egress/ingress surface that reuses H.7's SSRF boundary, so they live in the same domain. Defined in `.claude/docs/design/2026-06-16-database-schema.md`. **As built, the code differs from the schema on the secret columns and adds two columns** (called out below) — the entity classes are the truth. EF entity classes live in `NomNomzBot.Domain/Webhooks/Entities/` (namespace `NomNomzBot.Domain.Webhooks.Entities`); the three configurations live flat in `NomNomzBot.Infrastructure/Platform/Persistence/Configurations/`.

**Sealed secret envelope (as built).** Every secret is one column holding an `ITokenProtector` sealed envelope — key id, nonce, ciphertext and tag are serialized inside the single string. The schema's separate `*Cipher` + `*Nonce` column pairs do **not** exist. `EncryptionKeyId` is kept on each endpoint row as the id of the tenant's webhook DEK. Reading a secret is `ITokenProtector.TryUnprotectAsync(envelope, context)`, which returns `null` (never throws) when the envelope is malformed, the DEK was crypto-shredded, or authentication fails; the dispatchers treat `null` as "secret cannot be decrypted" (inbound: reject; outbound: the attempt fails with `Signing secret could not be decrypted.`).

| # | Entity | PK | Kind | Key fields (from schema) |
|---|--------|----|------|--------------------------|
| H.8 | `OutboundWebhookEndpoint` | `Id guid` | `[soft-delete]` | `BroadcasterId guid`; `Name string(200)`; `Fqdn string(253)` (mirror of the H.7 `HttpEgressAllowlist.Fqdn` this endpoint must match); `HttpEgressAllowlistId guid?` (FK→H.7, the approved egress row); `Path string(255)?`; `SubscribedEventTypesJson text` **[VC:JSON]** `List<string>` (event types this endpoint receives — `*` = all); `BodyTemplate text?` (author template rendered by `ITemplateEngine`); `CustomHeadersJson text?` **[VC:JSON]** `Dictionary<string,string>` (author headers, also templated); `BodyIsJson bool` (default `true`; whether `BodyTemplate` is authored as JSON — validated at save time and rendered through the JSON-safe leaf-substitution path, else plain text; added by S-WEBHOOK-JSON-FALLBACK, not in the schema); `SigningSecretEnvelope string(1024)` **[PII-shred]** (`ITokenProtector`-sealed `whsec_` secret); `SecondarySigningSecretEnvelope string(1024)?` **[PII-shred]** (overlap-valid sealed secret during rotation → multi-sig); `EncryptionKeyId guid` (the tenant's webhook DEK id); `IsEnabled bool`; `ConsecutiveFailureCount int`; `DisabledAt timestamp?` (set when auto-disabled); `DisabledReason string(255)?`; `LastDeliveryAt timestamp?`; `LastSuccessAt timestamp?`. **Index (NOT unique)** `(BroadcasterId, Name)` — the configuration carries a plain index (the entity is soft-deletable) and **no service enforces name uniqueness either**, despite the configuration comment; duplicate names are currently allowed. |
| H.9 | `OutboundWebhookDelivery` | `Id bigint` | `[APPEND-ONLY]` | `BroadcasterId guid`; `EndpointId guid` (FK→H.8); `WebhookMessageId guid` (the `webhook-id` we sent — dedupe key the receiver sees); `JournalEventId guid?` (FK→`EventJournal.EventId` — the event that triggered this send); `EventType string(150)`; `RenderedBody text` (the exact body that was sent, stored so a retry or manual replay re-sends the same bytes and re-signs them — added, not in the schema); `Attempt int` (1-based); `Status string(20)` **[VC:enum]** (`pending`\|`delivered`\|`failed`\|`dead_letter`); `ResponseCode int?`; `DurationMs int?`; `NextRetryAt timestamp?`; `Error string(1000)?` (scrubbed transport/HTTP error). **Index** `(EndpointId, CreatedAt)`, `(Status, NextRetryAt)` (the retry-drain scan). |
| H.10 | `InboundWebhookEndpoint` | `Id guid` | `[soft-delete]` | `BroadcasterId guid`; `Name string(200)`; `Token string(64)` **Unique** (opaque unguessable per-endpoint token, OverlayToken model — the URL path segment; not PII; minted as 32 random bytes → 64 lowercase hex chars); `AdapterKind string(20)` **[VC:enum → string]** (`Kofi`\|`Github`\|`Generic`\|`Fourthwall`\|`Shopify`\|`Patreon`\|`Buymeacoffee` — see §2); `VerificationSecretEnvelope string(1024)` **[PII-shred]** (`ITokenProtector`-sealed per-provider secret/token); `EncryptionKeyId guid` (the tenant's webhook DEK id); `GenericConfigJson text?` **[VC:JSON]** (`GenericInboundConfig`: signature header name, signing-string template, or shared-secret-in-body field — only for `AdapterKind=generic`); `TargetPipelineId guid?` (FK→`Pipelines` H.1 — the pipeline to run on a verified hit; null = fan out via `IEventResponseService`); `TargetEventType string(100)?` (override the derived `webhook.<provider>.<kind>` event type); `IsEnabled bool`; `LastReceivedAt timestamp?`; `ReceiveCount bigint`. **Unique** `Token`; **Index (NOT unique)** `(BroadcasterId, Name)` (no service enforces name uniqueness). |

**Cross-subsystem references (owned elsewhere — referenced, not redefined):** `Channels` (A.2, tenant root), `Users` (A.1, `ApprovedByUserId`), `HttpEgressAllowlist` (H.7, the SSRF allowlist row each outbound endpoint pins to), `EventJournal` (O.1, inbound events appended with `Source="webhook"`), `IdempotencyKey` (O.4, inbound dedupe + outbound idempotency — **no new table**), `CryptoKey` (Q.1, the DEK behind every `*Cipher`), `Pipelines` (H.1, inbound target), `EventResponses` (I.2, inbound fan-out target).

> **Reuse, do not duplicate (binding).** Outbound SSRF safety is **entirely** H.7 + the sandbox `egress-allowlisted` client — H.8 stores the per-endpoint `whsec_`/template/subscription set and **points at** an H.7 row for the actual egress boundary. Inbound replay/dedupe introduces **no** dedupe column on H.10. *Design intent:* dedupe is O.4 `IdempotencyKey` via `IIdempotencyGuard`. *As built:* dedupe rides the journal's idempotent-on-`EventId` behaviour (§3.2 step 4b) and `IIdempotencyGuard` is **not** called by the webhook code. Per-tenant ordering on inbound journal events is `IEventJournal.AppendAsync` allocating `StreamPosition` (`event-store.md`).

---

## 2. Domain events

Namespace `NomNomzBot.Domain.Webhooks.Events` (`NomNomzBot.Domain/Webhooks/Events/WebhookEvents.cs`). As built, all five are `sealed class`es deriving `DomainEventBase` (`NomNomzBot.Domain.Platform`) with `required` / `init` properties — not the `sealed record` positional form shown below (`EventId`/`BroadcasterId : Guid`/`OccurredAt` come from the base; do not redeclare them). The signatures below give the field set; construct them with object initializers. These are bus events (`IEventBus.PublishAsync`), consumed by the dashboard activity feed, the outbound delivery worker, and the projection that maintains endpoint health counters.

```csharp
namespace NomNomzBot.Domain.Webhooks.Events;

using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Webhooks.Enums;

/// <summary>An inbound webhook was verified, deduped, and journaled (Source="webhook"). Fans out to pipelines/event-responses.</summary>
public sealed record InboundWebhookReceivedEvent(
    Guid InboundEndpointId,
    WebhookAdapterKind Adapter,
    string EventType,                 // "webhook.<provider>.<kind>", e.g. "webhook.kofi.tip"
    Guid JournalEventId,              // EventJournal.EventId of the appended event
    long StreamPosition,
    string ProviderEventId,           // the dedupe key (kofi_transaction_id / X-GitHub-Delivery / generic id)
    bool WasDuplicate                 // true = idempotency short-circuit, no fan-out happened
) : DomainEventBase;

/// <summary>An inbound webhook was rejected before any side effect, on a RESOLVED endpoint (bad signature / replay / disabled / over-limit / malformed).
/// NOT emitted for the UnknownEndpoint (404) path — see §5.2 step 8: an unauthenticated unknown-token flood must not amplify into the bus,
/// so InboundEndpointId is always non-null here and `unknown_endpoint` is never a published Reason (it is metrics-only on the pre-resolution limiter).</summary>
public sealed record InboundWebhookRejectedEvent(
    Guid InboundEndpointId,           // always resolved — unknown-token 404 does not emit this event
    WebhookAdapterKind Adapter,
    WebhookRejectReason Reason,       // invalid_signature | replay_window | disabled | payload_too_large | unsupported_media_type | rate_limited | malformed
    int HttpStatus                    // the status returned to the caller (4xx)
) : DomainEventBase;

/// <summary>An outbound delivery was enqueued (a pipeline send_webhook action or a matching event fired).</summary>
public sealed record OutboundWebhookEnqueuedEvent(
    Guid OutboundEndpointId,
    Guid WebhookMessageId,            // the webhook-id we will sign and send
    string EventType,
    Guid? JournalEventId
) : DomainEventBase;

/// <summary>An outbound delivery attempt finished (one row per attempt). Success or a retriable/terminal failure.</summary>
public sealed record OutboundWebhookAttemptedEvent(
    Guid OutboundEndpointId,
    Guid WebhookMessageId,
    int Attempt,
    WebhookDeliveryStatus Status,     // delivered | failed | dead_letter
    int? ResponseCode,
    DateTime? NextRetryAt
) : DomainEventBase;

/// <summary>An outbound endpoint was auto-disabled after N consecutive failures (default 20). Drives the "needs attention" UI.</summary>
public sealed record OutboundWebhookAutoDisabledEvent(
    Guid OutboundEndpointId,
    int ConsecutiveFailureCount,
    string Reason
) : DomainEventBase;
```

**New enums** (namespace `NomNomzBot.Domain.Webhooks.Enums`, `NomNomzBot.Domain/Webhooks/Enums/WebhookEnums.cs`; each stored as its string name):

```csharp
namespace NomNomzBot.Domain.Webhooks.Enums;

// One adapter kind per provider — each kind has its own IInboundWebhookAdapter class with its own verification scheme
// (there is NO umbrella `Supporter` adapter and NO `CustomData` kind — those were design placeholders):
//   Kofi         — no HMAC; the JSON `verification_token` field must equal the secret (FixedTimeEquals). Low-assurance.
//   Github       — X-Hub-Signature-256 = "sha256=" + HMAC-SHA256(secret, rawBody).
//   Generic      — configurable HMAC + required timestamp header, or shared-secret-in-body (GenericInboundConfig).
//   Fourthwall   — X-Fourthwall-Hmac-SHA256 = base64(HMAC-SHA256(secret, rawBody)).
//   Shopify      — X-Shopify-Hmac-SHA256 = base64(HMAC-SHA256(secret, rawBody)); kind = X-Shopify-Topic; dedupe id = X-Shopify-Webhook-Id.
//   Patreon      — X-Patreon-Signature = hex(HMAC-MD5(secret, rawBody)); kind = X-Patreon-Event.
//   Buymeacoffee — X-Signature-Sha256 = hex(HMAC-SHA256(secret, rawBody)), no prefix; kind = body `type`; dedupe id = body `event_id`.
// The five monetization providers (Kofi, Fourthwall, Shopify, Patreon, Buymeacoffee) are routed on into supporter ingest by
// SupporterWebhookBridge (§3.2 step 6); custom-data push sources reference an InboundWebhookEndpoint by id instead.
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WebhookAdapterKind { Kofi, Github, Generic, Fourthwall, Shopify, Patreon, Buymeacoffee }
public enum WebhookDeliveryStatus { Pending, Delivered, Failed, DeadLetter }
public enum WebhookRejectReason
{
    InvalidSignature, ReplayWindow, Disabled, PayloadTooLarge,
    UnsupportedMediaType, RateLimited, Malformed, UnknownEndpoint
}
```

---

## 3. Service interfaces

**As built, every interface below lives in `NomNomzBot.Application.Contracts.Webhooks`** (`NomNomzBot.Application/Contracts/Webhooks/`) — the two endpoint services included; `NomNomzBot.Application.Services.Webhooks` does not exist. Implementations are in `NomNomzBot.Infrastructure/Webhooks/`; the inbound adapters in `NomNomzBot.Infrastructure/Webhooks/Adapters/`. The DTOs are in one file, `NomNomzBot.Application/DTOs/Webhooks/WebhookDtos.cs` (§4). The listings below show the design contract; §3.x notes give the as-built deltas. Every fallible op returns `Result`/`Result<T>`; `CancellationToken ct = default` last; `Guid broadcasterId` first where tenant-scoped.

### 3.1 `IInboundWebhookEndpointService` — inbound endpoint CRUD (H.10)

Owns `InboundWebhookEndpoint` rows. Mints the opaque token (`RandomNumberGenerator`, 32 random bytes → 64 lowercase hex chars, OverlayToken model). **As built, the verification secret is sealed with `ITokenProtector.ProtectAsync(plaintext, context)`** (`NomNomzBot.Application.Common.Interfaces.Crypto`), not `ISubjectKeyService.ProtectAsync`. The mapping is frozen here:

- `context` = `new TokenProtectionContext(SubjectId: broadcasterId.ToString(), Provider: "webhook:in", Field: endpointId.ToString())` — **identical on seal and unseal** (`TryUnprotectAsync` returns `null` on any context mismatch). `ITokenProtector` derives the per-subject DEK itself (minted on first use).
- The returned sealed-envelope string is stored in `InboundWebhookEndpoint.VerificationSecretEnvelope`. The dispatcher **unseals** it per request with `TryUnprotectAsync(endpoint.VerificationSecretEnvelope, context)`; `null` → reject `InvalidSignature` (403).
- `EncryptionKeyId` is set from `ISubjectKeyService.GetOrCreateSubjectKeyAsync` over the same subject hash `ITokenProtector` uses (`SHA-256("webhook:in:{broadcasterId}")`); it is informational bookkeeping, not an input to decryption.
- **No `KeyUsageBinding` is written**, so `RotateKeyAsync` re-encryption does **not** cover webhook secret columns (design intent in the original spec; not built). Crypto-shred of the subject DEK still makes every sealed envelope unreadable.

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;   // as built (design text said Application.Services.Webhooks)

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Webhooks;

public interface IInboundWebhookEndpointService
{
    /// Lists inbound endpoints for a channel, paged. Read-only. NEVER returns the verification secret (only a set/unset flag).
    Task<Result<PagedList<InboundWebhookEndpointDto>>> ListAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    /// One endpoint by id, with its public ingest URL (computed from App:BaseUrl + token). Read-only. NOT_FOUND if absent/soft-deleted.
    Task<Result<InboundWebhookEndpointDto>> GetAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// Creates an InboundWebhookEndpoint (H.10): mints the opaque Token, AEAD-encrypts the verification secret under the tenant DEK,
    /// persists the row. Returns the dto incl. the ingest URL. Validates GenericConfigJson when AdapterKind=generic.
    Task<Result<InboundWebhookEndpointDto>> CreateAsync(Guid broadcasterId, Guid actorUserId, CreateInboundWebhookRequest request, CancellationToken ct = default);

    /// Patches an endpoint (name, target pipeline/event-type, enabled, generic config). If RotateSecret=true, re-encrypts a new secret. Returns updated dto.
    Task<Result<InboundWebhookEndpointDto>> UpdateAsync(Guid broadcasterId, Guid endpointId, UpdateInboundWebhookRequest request, CancellationToken ct = default);

    /// Rotates the opaque Token (the URL changes); the old URL stops resolving immediately. Returns the new ingest URL.
    Task<Result<InboundWebhookEndpointDto>> RotateTokenAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// Soft-deletes an endpoint. Idempotent-safe; NOT_FOUND if absent.
    Task<Result> DeleteAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// As built (S-CONSEQ): the real, counted blast radius of deleting this endpoint — an exhaustive FK count of the
    /// CustomDataSource and SupporterConnection rows that carry InboundWebhookEndpointId and would stop receiving.
    /// Failure when the endpoint does not exist in this tenant.
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);
}
```

### 3.2 `IInboundWebhookDispatcher` — verified ingest → journal → event (the core ingest path)

`NomNomzBot.Application.Contracts.Webhooks`; implementation `NomNomzBot.Infrastructure/Webhooks/InboundWebhookDispatcher.cs` (Scoped). The single place a raw inbound request becomes a verified, deduped, journaled event. Called by the `[AllowAnonymous]` ingest controller (§5.2). **The dispatcher stops at publishing `InboundWebhookReceivedEvent`** — routing to a pipeline / event-response / supporter ingest happens in event handlers (step 6), keeping execution out of the ingest hot path.

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;

public interface IInboundWebhookDispatcher
{
    Task<Result<InboundDispatchResult>> DispatchAsync(InboundWebhookRequest request, CancellationToken ct = default);
}
```

**As-built pipeline** (the dispatcher owns token resolution — the controller does not pre-resolve):

1. **Resolve** the `InboundWebhookEndpoint` by `Token` (`Token == request.Token && DeletedAt == null`). Unknown/soft-deleted → `Reject(UnknownEndpoint, 404)` with **no bus event**. Disabled → `InboundWebhookRejectedEvent` + `Reject(Disabled, 503)`. The lookup is a plain unique-index probe, not an explicit constant-time compare. On resolve, `ResolvedEndpointId` / `ResolvedBroadcasterId` / `ResolvedAdapter` are filled on the result.
2. **Select the adapter** whose `Kind == endpoint.AdapterKind`. None registered → `Malformed` (400). **Unseal the secret** with `ITokenProtector.TryUnprotectAsync` (context per §3.1); `null` → `InvalidSignature` (403).
3. **Verify** via `adapter.Verify(request, secretBytes, genericConfig)`. A failed verification is rejected with its reason (`ReplayWindow` → 403, `Malformed` → 400, anything else → 401), emits `InboundWebhookRejectedEvent`, and is never processed.
   - The **10-minute `ReplayTolerance`** lives in `GenericInboundWebhookAdapter` (a private `TimeSpan.FromMinutes(10)`), applied through `IInboundSignatureVerifier.VerifyWithTimestamp`. A stale timestamp is reported as **`InvalidSignature` (401)**, not `ReplayWindow`: the adapter is pure and cannot tell a stale-but-authentic message from a forged one. `ReplayWindow` therefore exists in the enum and status map but no adapter emits it today.
   - The generic-config invariant "HMAC mode requires `TimestampHeaderName`" is enforced **at verify time** (`Malformed`), not at endpoint save.
4. **Parse** via `adapter.Parse(request, genericConfig)`; failure → `Malformed` (400). `eventType = "webhook.<provider>.<kind>"` where `<provider>` is the lowercase adapter label (`kofi`, `github`, `fourthwall`, `shopify`, `patreon`, `buymeacoffee`, `generic`).
   - **4b. Dedup by journal, not `IIdempotencyGuard`.** The journal `EventId` is the endpoint-salted UUIDv5 of the as-built `dedupKey` (§3.2.1). If `IEventJournal.GetByEventIdAsync(eventId)` already succeeds, the request is a **duplicate**: return `200` with `WasDuplicate = true`, `StreamPosition = 0`, **no journal write, no bus event**. There is no `WebhookReplayRetention` and no `ExpiresAt`: the dedup memory is the journal row itself, so it lasts as long as the journal keeps that event.
5. **Journal**: `IEventJournal.AppendAsync(eventId, broadcasterId, eventType, schemaVersion 1, Source = "webhook", payload = JSON of the flattened variable bag, metadata "{}", now)` → `StreamPosition` allocated by the journal. Then bump `LastReceivedAt` / `ReceiveCount` and save.
6. **Emit `InboundWebhookReceivedEvent`** (`WasDuplicate = false`) on the bus. Two `IEventHandler<InboundWebhookReceivedEvent>` handlers consume it:
   - **`InboundWebhookAutomationBridge`** (`Infrastructure/Webhooks/EventHandlers/`) — skips duplicates and tenant-less events; loads the endpoint; if neither `TargetPipelineId` nor `TargetEventType` is set the endpoint is a pure journal sink and nothing runs. Otherwise it rebuilds the variable bag from the journaled payload — `payload.<field>` for every flattened field plus `webhook.event_type`, `webhook.provider`, `webhook.provider_event_id` — and runs **`IPipelineEngine.ExecuteAsync`** (when `TargetPipelineId` is set; `TriggeredByUserId = "webhook"`, `TriggeredByDisplayName = endpoint.Name`, `InitialVariables = bag`) **or** `IEventResponseExecutor.ExecuteAsync(broadcasterId, endpoint.TargetEventType, userId: null, endpoint.Name, bag)`. A pipeline fault is logged and never propagates back into the bus.
   - **`SupporterWebhookBridge`** (`Infrastructure/Supporters/EventHandlers/`) — for the five monetization adapters (`Kofi`, `Fourthwall`, `Shopify`, `Patreon`, `Buymeacoffee`, mapped by `SupporterWebhookAdapters`) it loads the journaled payload and calls `ISupporterIngestService.IngestAsync(broadcasterId, sourceKey, payloadJson)`. Other adapters (`Github`, `Generic`) are ignored by this bridge.
7. Return the verified+journaled `InboundDispatchResult` (`HttpStatus 200`).

**Not built (design intent kept for the owner):** the pre-resolution + post-resolution `IRateLimiterPartitionStore` tiers (the `RateLimited` reject reason and a dispatcher-issued `429` never occur — the controller's ASP.NET `Anonymous` rate-limit policy is the only throttle, §5.2); `IIdempotencyGuard` claims and their retention floors; the `WebhookSystemActor` `Guid.Empty` pipeline trigger (§3.2.2). Idempotency and rate limiting are open owner questions.

#### 3.2.1 Deterministic journal `EventId` — endpoint-salted (no cross-tenant collision)

The inbound journal `EventId` is **not** derived from `ProviderEventId` alone. Provider ids are small/guessable/attacker-shaped (Ko-fi sequential transaction ids, a generic `$.id` of `1`, a GitHub delivery id two channels can both receive), and `EventJournal.Unique(EventId)` is **global** (not per-tenant). A `ProviderEventId`-only derivation would let endpoint A's id collide with endpoint B's: `AppendAsync` is idempotent-on-`EventId` and would either return A's existing row to B (cross-tenant lineage read) or silently swallow B's distinct event (cross-tenant denial). The eventsub precedent is safe only because Twitch message-ids are globally-unique UUIDs — webhook provider ids are not.

**As built** (`InboundWebhookDispatcher`): the salted id is derived from a `dedupKey`, not from the bare `ProviderEventId`:

```csharp
// NomNomzBot.Infrastructure.Webhooks.InboundWebhookDispatcher — private static, pure.
static readonly Guid WebhookNamespace = new("d6b4f0a2-9c7e-5b1d-8e3a-2f6c4b9a7e10");   // fixed UUIDv5 namespace, RFC 9562 §5.5
static Guid WebhookEventId(Guid broadcasterId, Guid endpointId, string dedupKey)
    => Uuid5(WebhookNamespace, $"{broadcasterId:N}|{endpointId:N}|{dedupKey}");

static string DedupKey(WebhookAdapterKind kind, GenericInboundConfig? config, string providerEventId, ReadOnlySpan<byte> rawBody)
{
    bool hmacBound = kind == WebhookAdapterKind.Github
                  || (kind == WebhookAdapterKind.Generic && config?.SignatureHeaderName is not null);
    return hmacBound
        ? providerEventId                                                            // secret+signature bind the id
        : $"{Convert.ToHexStringLower(SHA256.HashData(rawBody))}:{providerEventId}"; // body hash folded in
}
```

- **`Github` and `Generic`-in-HMAC-mode** use the bare `ProviderEventId` (the body is HMAC-bound, so pre-claiming an id needs the secret).
- **Every other adapter** — `Kofi`, `Fourthwall`, `Shopify`, `Patreon`, `Buymeacoffee`, and `Generic` in shared-secret-in-body mode — folds `lowerhex(SHA-256(rawBody)) + ":"` in front. `Fourthwall`, `Shopify`, `Patreon` and `Buymeacoffee` do carry an HMAC, but the as-built `hmacBound` test does not list them, so they take the body-hash form. Consequence: a provider redelivery that changes any byte of the body (for example Buy Me a Coffee's `attempt` counter) is **not** treated as a duplicate for these adapters. This is stricter than intended for HMAC providers and is recorded here as a known deviation.
- The `Generic` adapter falls back to `ReceivedAtUtc.Ticks` as the provider id when the configured `ProviderEventIdJsonPath` yields nothing, so a body without an id is never deduped.

The id is per-endpoint unique by construction. `event-store.md` §4 `AppendEventRequest.Source="webhook"` carries the same derivation.

#### 3.2.2 Webhook-trigger `PipelineRequest` — the non-user actor contract (as built)

An inbound third-party webhook has **no Twitch user**. The `WebhookSystemActor` sentinel (`Guid.Empty`) this section originally specified was **not built**: `InboundWebhookAutomationBridge` builds the `PipelineRequest` with `TriggeredByUserId = "webhook"` (a string literal — the request carries a string user id) and `TriggeredByDisplayName = endpoint.Name`, and seeds `InitialVariables` with the bag from step 6. `TriggerKind`, `RawMessage`, `Args` and the message/reward ids keep their `PipelineRequest` defaults. The `IEventResponseExecutor` branch takes `userId: null` and `userDisplayName: endpoint.Name`.

### 3.3 `IInboundWebhookAdapter` — per-provider verify + parse (multi-impl)

`NomNomzBot.Application.Contracts.Webhooks`. **One adapter class per `WebhookAdapterKind` — seven classes** in `NomNomzBot.Infrastructure/Webhooks/Adapters/` (`KofiInboundWebhookAdapter`, `GithubInboundWebhookAdapter`, `GenericInboundWebhookAdapter`, `FourthwallInboundWebhookAdapter`, `ShopifyInboundWebhookAdapter`, `PatreonInboundWebhookAdapter`, `BuymeacoffeeInboundWebhookAdapter`) plus the shared `WebhookAdapterHelpers`; the dispatcher selects by `AdapterKind`. **Each provider dictates its own verification scheme** — this is the seam that keeps provider quirks out of the dispatcher. Pure (no DB/I-O); the secret is supplied decrypted by the dispatcher. The per-provider schemes are listed at the `WebhookAdapterKind` enum (§2); the `///` block below is the design text and its `supporter` bullet describes the pre-split umbrella adapter.

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;

public interface IInboundWebhookAdapter
{
    WebhookAdapterKind Kind { get; }

    /// Verify the request against the provider's own scheme using the decrypted secret. Pure, constant-time where it compares MACs.
    ///   - supporter: per SupporterConnection.SourceKey — Patreon = X-Patreon-Signature HMAC-MD5; Fourthwall = X-Fourthwall-Hmac-SHA256;
    ///              Shopify = X-Shopify-Hmac-SHA256 (dedup X-Shopify-Webhook-Id); Ko-fi = no HMAC, assert the JSON `verification_token`
    ///              field equals the secret (FixedTimeEquals on the bytes). Ko-fi has no timestamp -> replay resistance comes ONLY from the
    ///              body-hash dedup (§3.2 step 4, 30-day floor), low-assurance; the HMAC providers carry their own signature. See supporter-events.md §0 D3.
    ///   - github:  X-Hub-Signature-256 = "sha256=" + HMAC(secret, rawBody); FixedTimeEquals.
    ///              No timestamp -> replay resistance comes ONLY from the ProviderEventId dedup (§3.2 step 4, 30-day floor).
    ///   - generic: per GenericInboundConfig. HMAC mode REQUIRES TimestampHeaderName -> VerifyWithTimestamp (10-min tolerance)
    ///              so dedup is the BACKSTOP, not the sole guard (config-validate rejects HMAC mode without it). Shared-secret-
    ///              in-body mode (no HMAC) is low-assurance like Ko-fi: replay resistance is the body-hash dedup only.
    /// Returns Ok / InvalidSignature / ReplayWindow / Malformed.
    Result<WebhookVerification> Verify(InboundWebhookRequest request, ReadOnlySpan<byte> secret, GenericInboundConfig? genericConfig);

    /// Parse the raw body into a normalized event: the <kind> token + a flat string->string variable bag (seeded under webhook.*/payload.*)
    /// + the ProviderEventId used for dedupe (kofi_transaction_id / X-GitHub-Delivery id / configured generic id field).
    Result<ParsedInboundEvent> Parse(InboundWebhookRequest request, GenericInboundConfig? genericConfig);
}
```

### 3.4 `IInboundSignatureVerifier` — in-box HMAC primitive (shared by adapters)

`NomNomzBot.Application.Contracts.Webhooks`. The in-box `HMACSHA256` + `CryptographicOperations.FixedTimeEquals` primitive the GitHub and generic adapters call. **Mirrors** `twitch-eventsub.md` §3.6 `IWebhookSignatureVerifier` (in-box, no 3rd-party) but is a separate type — webhook signing strings differ per provider and the replay window is ours to set. Pure function; no I/O.

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;

public interface IInboundSignatureVerifier
{
    /// True iff expectedSignatureHeader == "<prefix>" + lowerhex(HMAC-SHA256(secret, signingString)), compared with FixedTimeEquals.
    /// `prefix` is the provider token (e.g. "sha256="); empty for raw-hex schemes. No timestamp logic here (provider-agnostic).
    bool Verify(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> signingString, string expectedSignatureHeader, string prefix);

    /// Same, but rejects when `timestampUnixSeconds` is older than `tolerance` (our-own / Standard-Webhooks-style inbound, default 10 min). Replay guard.
    bool VerifyWithTimestamp(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> signingString, string expectedSignatureHeader, string prefix, long timestampUnixSeconds, TimeSpan tolerance);
}
```

### 3.5 `IOutboundWebhookEndpointService` — outbound endpoint CRUD (H.8)

Owns `OutboundWebhookEndpoint` rows. Mints the `whsec_<base64>` signing secret (`"whsec_" + base64(24 random bytes)`) and seals it with `ITokenProtector.ProtectAsync` using the **same mapping** as §3.1 with `Provider = "webhook:out"`: `new TokenProtectionContext(broadcasterId.ToString(), "webhook:out", endpointId.ToString())`, identical on seal and unseal. The envelope goes to `SigningSecretEnvelope`; rotation moves the current envelope to `SecondarySigningSecretEnvelope` and seals a fresh primary. The dispatcher **unseals both** with `TryUnprotectAsync` on every attempt (§3.6) and signs with each secret that opens. As with inbound, **no `KeyUsageBinding` is written** (design intent, not built). **Requires** the target FQDN to already have an enabled `HttpEgressAllowlist` (H.7) row for the tenant — creation fails `EGRESS_NOT_ALLOWED` otherwise (broker pattern: the URL/secret live on the endpoint, the SSRF boundary lives on H.7). **Prerequisite gap: nothing creates `HttpEgressAllowlist` rows — S-EGRESS-ALLOWLIST-CRUD.** No service, controller or seeder inserts an H.7 row today, so this check can only pass against a row that already exists. `CreateAsync` also rejects a `Path` that could move the request off the allowlisted host (`INVALID_PATH`, `OutboundWebhookTargetUrl.TryBuild`), an unknown or lifecycle event type in `SubscribedEventTypes` (`VALIDATION_FAILED` — the lifecycle deny-list, §9), and a `BodyTemplate` that does not validate (unknown `{{helper}}` key, or invalid JSON while `BodyIsJson` is true).

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;   // as built (design text said Application.Services.Webhooks)

public interface IOutboundWebhookEndpointService
{
    /// Lists outbound endpoints for a channel, paged, with health (ConsecutiveFailureCount, DisabledAt, LastSuccessAt). Read-only. Never returns the secret.
    Task<Result<PagedList<OutboundWebhookEndpointDto>>> ListAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    Task<Result<OutboundWebhookEndpointDto>> GetAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// Creates an OutboundWebhookEndpoint (H.8): validates the Fqdn matches an enabled HttpEgressAllowlist (H.7) row (else EGRESS_NOT_ALLOWED),
    /// mints + AEAD-encrypts the whsec_ secret, persists. Returns the dto WITH the plaintext secret ONCE (create-time reveal, never re-readable).
    Task<Result<OutboundWebhookEndpointCreatedDto>> CreateAsync(Guid broadcasterId, Guid actorUserId, CreateOutboundWebhookRequest request, CancellationToken ct = default);

    /// Patches an endpoint (name, subscribed event types, body/header templates, enabled). Returns updated dto.
    Task<Result<OutboundWebhookEndpointDto>> UpdateAsync(Guid broadcasterId, Guid endpointId, UpdateOutboundWebhookRequest request, CancellationToken ct = default);

    /// Rotates the signing secret with OVERLAP: promotes the current secret to Secondary*, mints a new primary. Both sign outgoing requests
    /// (Standard Webhooks space-delimited multi-sig) until the secondary is cleared. Returns the new plaintext secret ONCE.
    Task<Result<OutboundWebhookEndpointCreatedDto>> RotateSecretAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// Re-enables an auto-disabled endpoint: clears DisabledAt/ConsecutiveFailureCount, sets IsEnabled=true. Manual operator action.
    Task<Result<OutboundWebhookEndpointDto>> ReenableAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// Soft-deletes an endpoint. Pending deliveries are abandoned (no further attempts). Idempotent. NOT_FOUND if absent.
    Task<Result> DeleteAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// Sends a synthetic "ping" event to the endpoint NOW (synchronous single attempt, no retry/dead-letter) so the author can verify wiring. Returns the attempt result.
    Task<Result<WebhookTestResultDto>> SendTestAsync(Guid broadcasterId, Guid endpointId, CancellationToken ct = default);

    /// As built: the closed catalogue of subscribable business event types (`OutboundWebhookEventCatalogue.Entries`, grouped by category)
    /// an endpoint's SubscribedEventTypes is validated against — the dashboard renders a checklist from it. Lifecycle events are absent. Never fails.
    Result<IReadOnlyList<OutboundWebhookEventCatalogueEntry>> GetEventCatalogue();

    /// As built: the endpoint's delivery log, newest attempt first, paged. NOT_FOUND when the endpoint is not in this tenant.
    Task<Result<PagedList<OutboundWebhookDeliveryDto>>> ListDeliveriesAsync(Guid broadcasterId, Guid endpointId, PaginationParams pagination, CancellationToken ct = default);

    /// As built: manually replays ONE stored delivery with its already-stored RenderedBody (never re-rendered from the current template).
    /// NOT_FOUND when the delivery is not under this endpoint/tenant; ENDPOINT_DISABLED when the endpoint is disabled (re-enabling is a separate action).
    /// Delegates to IOutboundWebhookDispatcher.ReplayDeliveryAsync, which creates a NEW delivery row (fresh WebhookMessageId, attempt 1).
    Task<Result<OutboundWebhookDeliveryDto>> RetryDeliveryAsync(Guid broadcasterId, Guid endpointId, long deliveryId, CancellationToken ct = default);
}
```

### 3.6 `IOutboundWebhookDispatcher` — enqueue + sign + deliver (the core egress path)

`NomNomzBot.Application.Contracts.Webhooks`; implementation `NomNomzBot.Infrastructure/Webhooks/OutboundWebhookDispatcher.cs` (Scoped). Enqueues a delivery, signs per Standard Webhooks, and performs one attempt through the SSRF-hardened `egress-allowlisted` client (`EgressHttpClient.Name`). **As built there is no idempotency claim on enqueue** — every `EnqueueFor*Async` call mints a fresh `webhook-id` (`Guid.CreateVersion7()`) and inserts a delivery row (idempotency is an open owner question). The retry loop is driven by `WebhookRetryProcessor` (§3.7), which calls `AttemptDeliveryAsync` again.

**As-built signatures** — these differ from the design listing below in two places: `AttemptDeliveryAsync` takes the loaded `OutboundWebhookDelivery` and returns `Result<WebhookDeliveryStatus>`; and `ReplayDeliveryAsync` is added.

```csharp
Task<Result<WebhookDeliveryStatus>> AttemptDeliveryAsync(OutboundWebhookDelivery delivery, CancellationToken ct = default);

// Creates and sends a genuinely NEW delivery row (fresh id, fresh WebhookMessageId, attempt 1) carrying the original's stored RenderedBody.
// The original is never mutated. NOT_FOUND if the endpoint is gone (looked up with IgnoreQueryFilters, so a soft-deleted endpoint is rejected
// for the right reason); ENDPOINT_DISABLED if it is disabled — a replay must never appear to succeed while sending nowhere.
Task<Result<OutboundWebhookDelivery>> ReplayDeliveryAsync(OutboundWebhookDelivery original, CancellationToken ct = default);
```

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;

public interface IOutboundWebhookDispatcher
{
    /// Fan-out entry point: for the given (broadcasterId, eventType, variableBag), finds every enabled OutboundWebhookEndpoint whose
    /// SubscribedEventTypes match, mints a webhook-id per endpoint, claims IIdempotencyGuard(IdempotencyClaimRequest(
    /// Scope="webhook:out", Key=webhook-id, BroadcasterId, ExpiresAt=now + WebhookOutboundIdempotencyRetention [§11 #2, 7 days])),
    /// renders BodyTemplate + each CustomHeaders value via ITemplateEngine.Render(template, variables) (commands-pipelines.md §6.3),
    /// inserts an OutboundWebhookDelivery(Attempt=1, Status=pending), emits
    /// OutboundWebhookEnqueuedEvent, then performs attempt #1 inline (fast path). Returns one result per endpoint matched.
    Task<Result<IReadOnlyList<OutboundEnqueueResult>>> EnqueueForEventAsync(Guid broadcasterId, string eventType, IReadOnlyDictionary<string, string> variables, Guid? journalEventId, CancellationToken ct = default);

    /// Enqueue + attempt a single explicit delivery to one endpoint (the send_webhook pipeline action path). Same idempotency/sign/attempt flow.
    Task<Result<OutboundEnqueueResult>> EnqueueForEndpointAsync(Guid broadcasterId, Guid endpointId, string eventType, IReadOnlyDictionary<string, string> variables, Guid? journalEventId, CancellationToken ct = default);

    /// Performs ONE delivery attempt for an existing pending/failed OutboundWebhookDelivery row: re-signs (current + secondary secret),
    /// POSTs via the egress-allowlisted client through its SHARED ConnectCallback SSRF core (FQDN-pinned, https-only, no redirects,
    /// response capped). DESIGN INTENT (not built, §8.1): a TRUSTED-WEBHOOK header/body policy distinct from the sandbox guest policy, with the
    /// endpoint's H.7 row carrying AllowRequestBody=true + MaxRequestBytes=256 KiB. AS BUILT the dispatcher attaches webhook-id/webhook-timestamp/
    /// webhook-signature, the author CustomHeaders and the stored RenderedBody directly on the HttpRequestMessage; no header allowlist or body
    /// clamp is applied on this path. 2xx -> Status=delivered, resets
    /// ConsecutiveFailureCount, sets LastSuccessAt. Non-2xx / conn / TLS / timeout -> Status=failed, schedules NextRetryAt (exp backoff+jitter;
    /// 30 s doubling to a 1 h ceiling, x0.5-1.0 jitter); AS BUILT there is NO per-delivery MaxAttempts dead-letter (the retry cap is an open owner
    /// question) — Status=dead_letter is set only when the endpoint is disabled (including the attempt that crosses the threshold); bumps
    /// ConsecutiveFailureCount and auto-disables at 20. Emits
    /// OutboundWebhookAttemptedEvent (+ OutboundWebhookAutoDisabledEvent when tripped). Returns the attempt outcome.
    Task<Result<OutboundAttemptResult>> AttemptDeliveryAsync(long deliveryId, CancellationToken ct = default);
}
```

### 3.7 `WebhookRetryProcessor` + `WebhookDeliveryWorker` — retry drain (background)

**As built there is no `IWebhookDeliveryWorker` interface.** The drain is two classes:

- **`WebhookRetryProcessor`** (`NomNomzBot.Infrastructure/Webhooks/WebhookRetryProcessor.cs`, Scoped) — `Task<int> ProcessDueAsync(int batchSize, CancellationToken ct = default)`. Selects `OutboundWebhookDelivery` rows with `Status == Failed && NextRetryAt != null && NextRetryAt <= now`, ordered by `NextRetryAt`, takes `batchSize`, and for each one increments `Attempt` and calls `IOutboundWebhookDispatcher.AttemptDeliveryAsync(delivery)`. Returns the count attempted. It is directly unit-testable without the host.
- **`WebhookDeliveryWorker`** (`NomNomzBot.Infrastructure/BackgroundServices/WebhookDeliveryWorker.cs`, a `BackgroundService`) — a `PeriodicTimer` every **30 s**; each tick opens a scope, takes the `IRunOnceGuard` lease `"webhook-delivery-drain"` (30 s TTL; no lease → another instance is draining, skip the tick), then runs `WebhookRetryProcessor.ProcessDueAsync(batchSize: 50)`. A failed iteration is logged and retried next tick.

Backoff is `OutboundWebhookBackoffPolicy.ComputeDelay(attempt)`: `30 s × 2^(attempt-1)`, capped at 1 h, then multiplied by a random factor in `[0.5, 1.0)`. **There is no per-delivery attempt cap** (the 5-attempt schedule in §11.2 was not built): a failing delivery keeps retrying until the endpoint's consecutive-failure counter reaches 20, which disables the endpoint and dead-letters the delivery in flight. The retry cap is an open owner question.

### 3.8 `IOutboundWebhookSigner` — Standard Webhooks signing (in-box HMAC)

`NomNomzBot.Application.Contracts.Webhooks`. Builds the Standard Webhooks headers. In-box `HMACSHA256`; **no 3rd-party**. Pure.

```csharp
namespace NomNomzBot.Application.Contracts.Webhooks;

public interface IOutboundWebhookSigner
{
    /// Produces the Standard Webhooks signature header value: for each active secret, "v1," + base64(HMAC-SHA256(secret, "<id>.<timestamp>.<payload>")),
    /// space-delimited across secrets (primary + secondary during rotation) so the receiver accepts either during overlap. Also returns the
    /// webhook-id / webhook-timestamp header values. Pure; secrets supplied decrypted by the caller.
    WebhookSignatureHeaders Sign(string webhookId, long timestampUnixSeconds, ReadOnlySpan<byte> payload, IReadOnlyList<byte[]> activeSecrets);
}
```

---

## 4. DTOs / contracts

**As built, every DTO and transport record below is in one file, `NomNomzBot.Application/DTOs/Webhooks/WebhookDtos.cs`, namespace `NomNomzBot.Application.DTOs.Webhooks`** — including the records this section files under `Contracts.Webhooks`. The listing shows the design shapes; **read `WebhookDtos.cs` for the truth** and apply these deltas:

- `InboundWebhookEndpointDto` gains a trailing `GenericInboundConfig? GenericConfig`.
- `OutboundWebhookEndpointDto` gains `string? BodyTemplate` and `bool BodyIsJson` (after `SubscribedEventTypes`). `CreateOutboundWebhookRequest` gains `bool BodyIsJson = true`; `UpdateOutboundWebhookRequest` gains `bool? BodyIsJson` (null = leave unchanged).
- `WebhookDeliveryDto` is built as **`OutboundWebhookDeliveryDto`**: `(long Id, Guid EndpointId, string EventType, int Attempt, string Status, int? ResponseCode, int? DurationMs, DateTime? NextRetryAt, string? Error, DateTime CreatedAt)` — `Status` is a `string`, and there is no `WebhookMessageId`. **`WebhookDeliveryQuery` is not built**: the delivery list takes `PaginationParams`.
- New: `OutboundWebhookEventCatalogueEntry(string EventType, string Label, string Category)`.
- `InboundWebhookRequest`, `WebhookVerification`, `ParsedInboundEvent`, `InboundDispatchResult` and `OutboundEnqueueResult` are in `DTOs.Webhooks` (not `Contracts.Webhooks`). `OutboundAttemptResult` and `InboundWebhookRequestContext` are **not built**. `WebhookSignatureHeaders` is declared in `IOutboundWebhookSigner.cs` with the members `(WebhookId, Timestamp, Signature)`.
- `BlastRadiusDto` (`NomNomzBot.Application.Common.Consequences`) is returned by the inbound blast-radius route.
- Enums come from `NomNomzBot.Domain.Webhooks.Enums` (`using NomNomzBot.Domain.Webhooks.Enums;`).

Secrets are **never** echoed back except the documented create-time/rotate-time reveal.

```csharp
namespace NomNomzBot.Application.DTOs.Webhooks;

using NomNomzBot.Domain.Webhooks.Enums;

// ── Inbound endpoints (H.10) ─────────────────────────────────────────────────
public sealed record InboundWebhookEndpointDto(
    Guid Id, string Name, WebhookAdapterKind Adapter, string IngestUrl,   // App:BaseUrl + /api/v1/webhooks/in/{token}
    bool VerificationSecretSet, Guid? TargetPipelineId, string? TargetEventType,
    bool IsEnabled, DateTime? LastReceivedAt, long ReceiveCount, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record CreateInboundWebhookRequest
{
    public required string Name { get; init; }
    public required WebhookAdapterKind Adapter { get; init; }
    public required string VerificationSecret { get; init; }     // provider token / shared secret; AEAD-encrypted, never stored plaintext
    public Guid? TargetPipelineId { get; init; }
    public string? TargetEventType { get; init; }
    public GenericInboundConfig? GenericConfig { get; init; }    // required when Adapter == Generic
    public bool IsEnabled { get; init; } = true;
}

public sealed record UpdateInboundWebhookRequest
{
    public string? Name { get; init; }
    public string? VerificationSecret { get; init; }            // rotate the secret when present
    public Guid? TargetPipelineId { get; init; }
    public string? TargetEventType { get; init; }
    public GenericInboundConfig? GenericConfig { get; init; }
    public bool? IsEnabled { get; init; }
}

// Generic / Standard-Webhooks adapter config (covers Zapier/IFTTT/Make/Stream Deck/custom).
public sealed record GenericInboundConfig(
    string? SignatureHeaderName,          // e.g. "webhook-signature" / "X-Signature-256" — null => shared-secret-in-body mode (low-assurance)
    string? SignaturePrefix,              // e.g. "v1," / "sha256=" — stripped before compare
    string? SigningStringTemplate,        // tokens {id}{timestamp}{body}; default "{id}.{timestamp}.{body}" (Standard-Webhooks) in HMAC mode
    string? TimestampHeaderName,          // REQUIRED in HMAC mode (SignatureHeaderName set) — drives the 10-min replay guard so dedup is the backstop, not the sole guard
    string? SharedSecretBodyField,        // shared-secret-in-body mode: JSON field that must equal the secret (Ko-fi-style)
    string EventKindJsonPath,             // JSONPath/field that yields <kind> for the event type, e.g. "$.type"
    string ProviderEventIdJsonPath);      // JSONPath/field that yields the dedupe id, e.g. "$.id"
// Validation (IInboundWebhookEndpointService.Create/Update, AdapterKind=generic): HMAC mode (SignatureHeaderName non-null)
// REQUIRES a non-null TimestampHeaderName -> else Result.Failure("generic_hmac_requires_timestamp"). Shared-secret-in-body
// mode (SignatureHeaderName null) requires SharedSecretBodyField; it is accepted but flagged low-assurance (no timestamp,
// replay rests on the body-hash dedup floor only — prefer HMAC+timestamp wherever the sender supports it).

// ── Outbound endpoints (H.8) ─────────────────────────────────────────────────
public sealed record OutboundWebhookEndpointDto(
    Guid Id, string Name, string Fqdn, string? Path, IReadOnlyList<string> SubscribedEventTypes,
    bool IsEnabled, int ConsecutiveFailureCount, DateTime? DisabledAt, string? DisabledReason,
    DateTime? LastDeliveryAt, DateTime? LastSuccessAt, DateTime CreatedAt, DateTime UpdatedAt);

// Returned ONLY at create / rotate — carries the one-time plaintext signing secret.
public sealed record OutboundWebhookEndpointCreatedDto(OutboundWebhookEndpointDto Endpoint, string SigningSecret);   // whsec_<base64>

public sealed record CreateOutboundWebhookRequest
{
    public required string Name { get; init; }
    public required string Fqdn { get; init; }                  // must match an enabled HttpEgressAllowlist (H.7) row
    public string? Path { get; init; }
    public required List<string> SubscribedEventTypes { get; init; }   // event types; "*" = all
    public string? BodyTemplate { get; init; }                 // ITemplateEngine template; default = canonical JSON envelope
    public Dictionary<string, string>? CustomHeaders { get; init; }    // templated; reserved webhook-* / signature headers rejected
    public bool IsEnabled { get; init; } = true;
}

public sealed record UpdateOutboundWebhookRequest
{
    public string? Name { get; init; }
    public List<string>? SubscribedEventTypes { get; init; }
    public string? BodyTemplate { get; init; }
    public Dictionary<string, string>? CustomHeaders { get; init; }
    public bool? IsEnabled { get; init; }
}

public sealed record WebhookDeliveryDto(
    long Id, Guid EndpointId, Guid WebhookMessageId, string EventType, int Attempt,
    WebhookDeliveryStatus Status, int? ResponseCode, int? DurationMs, DateTime? NextRetryAt,
    string? Error, DateTime CreatedAt);

public sealed record WebhookDeliveryQuery(int Page = 1, int PageSize = 25, WebhookDeliveryStatus? Status = null);

public sealed record WebhookTestResultDto(bool Delivered, int? ResponseCode, int DurationMs, string? Error);
```

```csharp
namespace NomNomzBot.Application.DTOs.Webhooks;   // as built: same file as the DTOs above (WebhookDtos.cs)

using NomNomzBot.Domain.Webhooks.Enums;

// Raw untrusted inbound request (controller -> dispatcher). RawBody is the buffered bytes used for signature verification.
// The DISPATCHER owns token resolution (§3.2 step 1): the controller never queries the endpoint row, so this record
// carries ONLY token-derived-by-the-caller transport facts. BroadcasterId/EndpointId/Adapter are NOT on it — the
// dispatcher resolves them from Token and returns them on InboundDispatchResult. (Single owner; no duplicate lookup.)
public sealed record InboundWebhookRequest
{
    public required string Token { get; init; }                              // URL path segment -> endpoint (dispatcher resolves)
    public required string Method { get; init; }                             // controller already enforced POST; carried for adapters that sign the method
    public required string ContentType { get; init; }
    public required IReadOnlyDictionary<string, string> Headers { get; init; }
    public required ReadOnlyMemory<byte> RawBody { get; init; }              // exact bytes (signature is over these)
    public required DateTime ReceivedAtUtc { get; init; }                    // server clock at ingest — seeds the no-HMAC dedup time-bucket (§3.2 step 4b)
    public required string RemoteIpHash { get; init; }                       // SHA-256 of client IP — pre-resolution rate-limit key only; never logged raw
}

public sealed record WebhookVerification(bool IsValid, WebhookRejectReason? Reason);

public sealed record ParsedInboundEvent(
    string Kind,                                                              // -> "webhook.<provider>.<kind>"
    string ProviderEventId,                                                   // dedupe key
    IReadOnlyDictionary<string, string> Variables);                          // flattened body, seeded under webhook.*/payload.*

public sealed record InboundWebhookRequestContext(InboundWebhookRequest Request, byte[] DecryptedSecret, GenericInboundConfig? GenericConfig);

public sealed record InboundDispatchResult(
    bool Verified, bool WasDuplicate, Guid? JournalEventId, long StreamPosition,
    string EventType, WebhookRejectReason? RejectReason, int HttpStatus,
    Guid? ResolvedEndpointId, Guid? ResolvedBroadcasterId, WebhookAdapterKind? ResolvedAdapter);  // dispatcher-resolved (null on UnknownEndpoint)

public sealed record OutboundEnqueueResult(Guid EndpointId, Guid WebhookMessageId, long DeliveryId, WebhookDeliveryStatus Status);
public sealed record OutboundAttemptResult(long DeliveryId, int Attempt, WebhookDeliveryStatus Status, int? ResponseCode, DateTime? NextRetryAt);
public sealed record WebhookSignatureHeaders(string WebhookId, string WebhookTimestamp, string WebhookSignature);
```

---

## 5. Controller endpoints

Two controllers in `NomNomzBot.Api/Controllers/V1/` (`WebhooksController.cs`, `InboundWebhookController.cs`). The management controller is JWT-gated and tenant-scoped; the ingest controller is `[AllowAnonymous]` (auth = token + per-adapter signature, **never** the user JWT — exactly the OverlayHub model). The management controller inherits `BaseController` (`ResultResponse` / `GetPaginatedResponse`); the ingest controller is a plain `ControllerBase` that answers with a bare status code. (Kick's `POST /api/v1/webhooks/kick` and Stripe's `POST /api/v1/billing/webhooks/stripe` are separate controllers, out of scope here.)

### 5.1 `WebhooksController` — management plane

`[Route("api/v{version:apiVersion}/channels/{channelId:guid}/webhooks")]`, `[ApiVersion("1.0")]`, `[Authorize]`.

**Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 is the **`[RequireAction("<actionKey>")]`** attribute on each action (it calls `IActionAuthorizationService.AuthorizeActionAsync` before the service call; 403 FORBIDDEN when below) — the controller does not call the authorization service inline. The keys are seeded global `ActionDefinition`s (schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. Webhook config is sensitive egress + secrets → the write floor is **Editor**; read is **Moderator** (Plane-B, channel management).

| Method | Route (suffix under `…/webhooks`) | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|--------|-----------------------------------|-------------|--------------|-----------------------------------|
| GET | `/inbound` | `PaginationParams` (query) | `PaginatedResponse<InboundWebhookEndpointDto>` | management / Moderator · `webhooks:inbound:read` |
| GET | `/inbound/{endpointId:guid}` | — | `StatusResponseDto<InboundWebhookEndpointDto>` | management / Moderator · `webhooks:inbound:read` |
| GET | `/inbound/{endpointId:guid}/blast-radius` *(added)* | — | `StatusResponseDto<BlastRadiusDto>` — the counted `CustomDataSource` + `SupporterConnection` rows that stop receiving if the endpoint is deleted (S-CONSEQ; `[DestructiveAction(HasCountedBlastRadius = true)]`; the dashboard **must** call it and render the result before the delete confirm) | management / Moderator · `webhooks:inbound:read` |
| POST | `/inbound` | `CreateInboundWebhookRequest` | `StatusResponseDto<InboundWebhookEndpointDto>` (201) | management / Editor · `webhooks:inbound:write` |
| PUT | `/inbound/{endpointId:guid}` | `UpdateInboundWebhookRequest` | `StatusResponseDto<InboundWebhookEndpointDto>` | management / Editor · `webhooks:inbound:write` |
| POST | `/inbound/{endpointId:guid}/rotate-token` | — | `StatusResponseDto<InboundWebhookEndpointDto>` | management / Editor · `webhooks:inbound:write` |
| DELETE | `/inbound/{endpointId:guid}` | — | 204 (`[DestructiveAction(HasCountedBlastRadius = true)]` — pairs with the blast-radius route above) | management / Editor · `webhooks:inbound:write` |
| GET | `/outbound/event-catalogue` *(added)* | — | `StatusResponseDto<IReadOnlyList<OutboundWebhookEventCatalogueEntry>>` — the closed, categorized set of subscribable business event types (§9); lifecycle events are absent | management / Moderator · `webhooks:outbound:read` |
| GET | `/outbound` | `PaginationParams` (query) | `PaginatedResponse<OutboundWebhookEndpointDto>` | management / Moderator · `webhooks:outbound:read` |
| GET | `/outbound/{endpointId:guid}` | — | `StatusResponseDto<OutboundWebhookEndpointDto>` | management / Moderator · `webhooks:outbound:read` |
| POST | `/outbound` | `CreateOutboundWebhookRequest` | `StatusResponseDto<OutboundWebhookEndpointCreatedDto>` (201, secret revealed once) | management / Editor · `webhooks:outbound:write` |
| PUT | `/outbound/{endpointId:guid}` | `UpdateOutboundWebhookRequest` | `StatusResponseDto<OutboundWebhookEndpointDto>` | management / Editor · `webhooks:outbound:write` |
| POST | `/outbound/{endpointId:guid}/rotate-secret` | — | `StatusResponseDto<OutboundWebhookEndpointCreatedDto>` (secret revealed once) | management / Editor · `webhooks:outbound:write` |
| POST | `/outbound/{endpointId:guid}/reenable` | — | `StatusResponseDto<OutboundWebhookEndpointDto>` | management / Editor · `webhooks:outbound:write` |
| POST | `/outbound/{endpointId:guid}/test` | — | `StatusResponseDto<WebhookTestResultDto>` | management / Editor · `webhooks:outbound:write` |
| DELETE | `/outbound/{endpointId:guid}` | — | 204 (`[NotDestructive]` — no entity carries an `OutboundWebhookEndpointId` FK, so there is no blast-radius route for outbound) | management / Editor · `webhooks:outbound:write` |
| GET | `/outbound/{endpointId:guid}/deliveries` | `PaginationParams` (query) — no `WebhookDeliveryQuery` | `PaginatedResponse<OutboundWebhookDeliveryDto>` (newest first) | management / Moderator · `webhooks:outbound:read` |
| POST | `/outbound/{endpointId:guid}/deliveries/{deliveryId:long}/retry` *(added)* | — | `StatusResponseDto<OutboundWebhookDeliveryDto>` — replays that delivery's stored `RenderedBody` as a NEW delivery row; `NOT_FOUND` if the delivery is not under this endpoint/tenant; `ENDPOINT_DISABLED` while the endpoint is disabled | management / Editor · `webhooks:outbound:write` |

### 5.2 `InboundWebhookController` — public, token + signature-gated ingest

`[Route("api/v{version:apiVersion}/webhooks/in")]`, `[AllowAnonymous]`, `[Tags("Webhooks")]`. Auth is the opaque token + the per-adapter signature, **not** JWT. Reads the **raw buffered body** before any deserialization (signature is over the exact bytes). The token is **scrubbed from request logs** (same log-scrub rule as OverlayToken / `access_token`). **As built the controller carries `[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]` (the host's ASP.NET anonymous rate-limit policy) and does not use `IRateLimiterPartitionStore`; the two-tier scheme below is design intent (an open owner question — rate limiting).** The controller checks content-type first (`415`), then the `256 KiB` cap (`413` on `Content-Length`, and again after buffering), reads the raw body, computes `RemoteIpHash` (carried on the request but not used to throttle), and dispatches. Design intent: rate-limited via `IRateLimiterPartitionStore` in **two tiers**: a **pre-resolution** tier keyed on data known *before* the DB token lookup (`wh:in:ip:{clientIpHash}` — and, optionally, `wh:in:rawtok:{sha256(token-segment)}`), and a **post-resolution** tier keyed on the resolved endpoint/tenant (`wh:in:{endpointId}` + `wh:in:tenant:{broadcasterId}`). The pre-resolution tier is what throttles unknown/garbage-token floods and token-guessing — neither post-resolution partition can fire on the 404 path because `endpointId`/`broadcasterId` don't exist yet.

| Verb | Route | Request | Response | Auth |
|------|-------|---------|----------|------|
| POST | `/webhooks/in/{token}` | raw body + provider headers | `200` (accepted / duplicate-idempotent) · `400` malformed · `401/403` bad signature · `404` unknown token · `405` non-POST · `413` body over cap · `415` bad content-type · `429` rate-limited · `503` disabled-target | `[AllowAnonymous]`, token + `IInboundWebhookAdapter.Verify` |

**Behavior (untrusted-input hardening — OWASP REST, deny-by-default). Steps are ordered: the cheapest unauthenticated-abuse guards run BEFORE the DB token lookup.**
0. **Pre-resolution rate limit (runs FIRST, before any DB I/O)** — partition on the client IP hash (`wh:in:ip:{clientIpHash}`, tight default **60/min/IP**) and optionally the raw token-segment hash (`wh:in:rawtok:{sha256(token)}`). Over cap → `429` (`Retry-After`). This is the ONLY throttle on the unknown-token / token-guessing path; it must precede the token lookup so a garbage-token flood can't force an unbounded stream of DB probes.
1. **Method allowlist** — only `POST`; anything else `405` (route constraint).
2. **Size cap** — body over the configured cap (default 256 KiB) `413` **before** buffering completes; never load an unbounded body.
3. **Content-type allowlist** — `application/json` / `application/x-www-form-urlencoded` (Ko-fi) only; else `415`.
4. Build `InboundWebhookRequest` (raw bytes + headers + `Method`/`ReceivedAtUtc`/`RemoteIpHash`), call `IInboundWebhookDispatcher.DispatchAsync` — **the dispatcher owns token→endpoint resolution** (§3.2 step 1); the controller does not query the endpoint row.
5. The dispatcher resolves the token → endpoint, then applies the **post-resolution** rate-limit tier (`wh:in:{endpointId}` + `wh:in:tenant:{broadcasterId}`) → `RateLimited` → `429`. Unknown/soft-deleted token → `UnknownEndpoint` → `404`. Disabled → `Disabled` → `503`.
6. Map the typed result (as built, the controller returns `dispatcher HttpStatus` as a bare status code, or `500` when the `Result` itself failed): verified+journaled or duplicate → **`200`** (a minimal `2xx` ack — never problem-details JSON, matching the EventSub-webhook ack convention so senders don't retry on a body they can't parse); `InvalidSignature` → `401`/`403`; `ReplayWindow` → `403`; `Malformed` → `400`. **The `200` means "verified and journaled", not "acted on":** the dispatcher has already published `InboundWebhookReceivedEvent`, and `InboundWebhookAutomationBridge` (target pipeline / event-response) and `SupporterWebhookBridge` (supporter ingest for the five monetization adapters) run as event handlers off the request path (§3.2 step 6).
7. **Generic errors only** — the public response never leaks internal detail (no stack, no entity ids, no SQL). Invalid HMAC is rejected `4xx` and **never processed**.
8. **No unthrottled bus emission on the unknown-token 404 path.** `InboundWebhookRejectedEvent` is emitted **only** for a *resolved* endpoint (bad signature / replay / disabled-target / over-limit on a known endpoint). The `UnknownEndpoint` (404) case **does not** emit a per-request bus event — that would hand an unauthenticated flooder a free amplification into the event bus; unknown-token volume is observed via the pre-resolution limiter's counter/metrics, coalesced, not as one bus event per probe.

> **Self-host reachability (`ExposureModel`).** SaaS = `managed_edge` → the ingest URL is publicly reachable out of the box. Self-host = `opt_in_tunnel` → the instance is behind NAT; the operator **opts in** by exposing this route via a reverse-proxy / Cloudflare tunnel (the same dev-tunnel story as EventSub OAuth). Inbound webhooks are therefore a self-host-with-public-exposure feature, parallel to EventSub being WebSocket-only (no inbound) on self-host. Default-deny: nothing is reachable until the operator exposes it.

---

## 6. Pipeline actions

One net-new `ICommandAction`. **The live contract** (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`): `string ActionType`; `LocalizedText Category` and `LocalizedText Description` (localization **keys**, e.g. `pipeline.category.webhooks`); `IReadOnlyList<PipelineActionFieldDescriptor> Fields` (the typed step form: `ResourceId`, `Text`, …, with a `Templated` flag); `bool ResolvesOwnTemplates`; and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`, reading params through `action.GetString("<key>")`. Located in `NomNomzBot.Infrastructure/Webhooks/PipelineActions/SendWebhookAction.cs`; registered by the `ICommandAction` assembly scan in `DependencyInjection.cs` (no manual registration line).

| Type string | Config DTO (`context.Parameters`) | Behavior |
|-------------|-----------------------------------|----------|
| `send_webhook` *(new)* | **As built, two config keys:** **`endpoint`** (`PipelineActionFieldKind.ResourceId`, required — the outbound endpoint's public owned id, decoded with `OwnedIdCodec.TryDecode`) and **`event_type`** (`Text`, **not** templated, optional; defaults to `"pipeline.send_webhook"`). No url/secret/headers in step config (broker pattern). | Decodes `endpoint`, then calls `IOutboundWebhookDispatcher.EnqueueForEndpointAsync(ctx.BroadcasterId, endpointId, eventType, ctx.Variables, journalEventId: null)` where **`eventType` = the `event_type` key when non-blank, else `"pipeline.send_webhook"`**. `journalEventId` is always `null` as built (the `ActionContext.EventType`/`JournalEventId` seeding this spec assumed does not exist), which is valid because `OutboundWebhookDelivery.JournalEventId` is nullable. `event_type` is deliberately **not** templated: an endpoint's subscription matches it verbatim, so a literal double-brace string must reach the dispatcher unchanged. The url, secret, body/header templates, and SSRF boundary all live on the H.8 endpoint + its H.7 row — the step only names the endpoint. A missing/undecodable `endpoint`, an unknown endpoint (`NOT_FOUND`), or an enqueue failure returns `ActionResult.Failure`; otherwise `ActionResult.Success("send_webhook:<endpointId>")` (enqueue is fast-ack; the first attempt runs inline, retries are async). |

> **Config-validator invariant (reused).** `ICommandConfigValidator` (`commands-pipelines.md` §3.11) already rejects any step config key naming a url/secret/credential/peer-channel id. `send_webhook`'s keys are an opaque endpoint id (`endpoint`, resolved tenant-side) and a plain `event_type` label — neither carries a url or secret, satisfying the invariant by construction.

**Inbound as a trigger.** An inbound verified webhook is **not** an `ICommandAction` — it is a pipeline/event-response *trigger*. `commands-pipelines.md` H.1 gains `TriggerKind=webhook`; **as built, the dispatcher (§3.2) does not route directly**: it publishes `InboundWebhookReceivedEvent`, and `InboundWebhookAutomationBridge` runs `IPipelineEngine.ExecuteAsync` (when `TargetPipelineId` is set) or `IEventResponseExecutor.ExecuteAsync(broadcasterId, endpoint.TargetEventType, …)` (when `TargetEventType` is set); an endpoint with neither is a pure journal sink. `SupporterWebhookBridge` handles the five monetization adapters in parallel. An `EventResponse` (I.2) may also set `ResponseType=pipeline`/`chat_message` keyed on the `webhook.*` event type. The parsed body is seeded by the dispatcher into the template bag under the `webhook.*` / `payload.*` namespace (see §7).

---

## 7. Template namespace (inbound body → `webhook.*` / `payload.*`)

**As built**, the seeding is done by `InboundWebhookAutomationBridge` (not the dispatcher): it reads the flattened payload back from the journal row and passes the bag as the pipeline's `InitialVariables` / the event-response variables. The dispatcher seeds the parsed body into the variables bag **before** any render, under a new namespace — the `VariableResolver` (`commands-pipelines.md` §6.3) stays **pure / I-O-free**; no engine change, only a new pre-seeded namespace (exactly the documented pattern for Helix/economy/music tokens).

| Token | Value | Seeded by | Trust |
|-------|-------|-----------|-------|
| `{{webhook.provider}}` | the adapter kind, lowercased (`kofi`\|`github`\|`generic`\|`fourthwall`\|`shopify`\|`patreon`\|`buymeacoffee`) | `InboundWebhookAutomationBridge` | trusted (server-derived) |
| `{{webhook.event_type}}` *(design name: `webhook.event`)* | the full journaled type, `webhook.<provider>.<kind>` | `InboundWebhookAutomationBridge` | trusted (server-derived) |
| `{{webhook.provider_event_id}}` *(design name: `webhook.id`)* | the provider event id | `InboundWebhookAutomationBridge` | trusted (server-derived) |
| `{{payload.<field>}}` | any flattened body field (e.g. `{{payload.from_name}}`, `{{payload.amount}}`, `{{payload.message}}`) | `InboundWebhookAutomationBridge` (rebuilds the bag from the journaled flattened payload; adapter `Parse` flattens nested JSON to dot-path keys, arrays as `.0`, `.1`, …) | **attacker-authored** (taint enforcement not built — §7.1) |

Unknown token ⇒ empty string (uniform §6.3 rule).

### 7.1 `payload.*` is untrusted — a taint boundary, not just a namespace (design intent — NOT BUILT)

> **As built: none of the three controls below exists.** `payload.*` is merged flat into the same variables bag as trusted tokens; there is no `TaintedVariables` sub-bag, no fail-closed check on sensitive parameters, no `tainted_payload_in_sensitive_param` validator rule and no author warning. The only flatten-time bound is a **recursion-depth cap of 32** (`WebhookAdapterHelpers.MaxFlattenDepth`; deeper containers are recorded as their serialized JSON) — there is no 2 KiB/field or 64 KiB/bag cap and no control-character stripping. Whether to build the taint boundary is an **open owner question**. The text below is the intended design, kept as the target.

`payload.*` is the **external caller's raw JSON body**. Seeding it flat into the *same* `Variables` dictionary that also holds platform-resolved trusted tokens (`user.*`, `channel.*`) would let one verified inbound POST steer a security-sensitive action — `{{payload.username}}` in a `ban`/`timeout` `UserRef`, `{{payload.target}}` in `shoutout`, `{{payload.url_path}}` in a path/URL parameter, or an endpoint selector — handing the external sender direct control of the action's *target*. (Verification proves the body came from someone who knows the secret; it proves **nothing** about the *values* in it. `ICommandConfigValidator` guards config **keys** at save time, never runtime **values**.) The single-pass `[GeneratedRegex]` resolver already blocks second-order injection — it does not re-scan substituted values — but value-as-target escalation is not closed by that. So:

1. **Quarantined sub-bag.** The dispatcher seeds `payload.*` into a **distinct tainted sub-bag** (`ActionContext.TaintedVariables`, see `commands-pipelines.md` §4.4) — *not* merged into `Variables`. The resolver renders `{{payload.<field>}}` from the tainted bag for **display-only** sinks (`send_message`/`send_reply`/`set_variable` output, outbound `BodyTemplate`) but the engine **fails-closed** if a tainted token resolves inside a **security-sensitive action parameter**: `ban`/`timeout` `UserRef`, `shoutout` `TargetChannel`, and `send_webhook` endpoint selection (the design also listed `http_request` `Fqdn`/`Path`/`Method`; **no `http_request` action exists**, so that item is void). A pipeline that pipes `payload.*` into any of those is rejected at **compile/validate** (`ICommandConfigValidator` flags a `webhook`-triggered pipeline whose sensitive param references a `payload.*` token → `Result.Failure("tainted_payload_in_sensitive_param")`); if it ever reaches runtime it is a `denied` execution, never executed.
2. **Hard caps + sanitization at flatten time.** Each flattened `payload.<field>` value is **length-capped** (default **2 KiB/field**, total **64 KiB/bag**, over → field dropped) and **control-char-stripped** (no CR/LF/NUL — blocks chat-command/log injection) by the adapter `Parse` before it ever enters the bag.
3. **Author warning.** The save-time validator surfaces a **warning** (not just the hard fail in #1) whenever a `webhook`-triggered pipeline references `payload.*` anywhere, so the author is told the namespace is attacker-authored.

**Outbound** body/header templates are the *author's* `BodyTemplate`/`CustomHeaders`, rendered over the standard seeded bag (the triggering event's variables) — no new outbound namespace. **As built, the body is rendered by `IWebhookBodyTemplateRenderer.Render(template, variables, bodyIsJson)`** (`WebhookBodyTemplateRenderer`; JSON templates use JSON-safe leaf substitution, non-JSON templates the plain-text path, and the rendered string is stored on the delivery as `RenderedBody`). Body templates are validated at save time against the `TemplateHelperContext.Webhook` key set (an unknown `{{key}}` is rejected) and, when `BodyIsJson`, must parse as JSON. **`CustomHeaders` values are stored and sent verbatim — they are not templated as built.** (When the triggering event is itself an inbound webhook, `payload.*` in an outbound body is rendered display-only from the tainted bag, after the §7.1 caps — egress of attacker text is acceptable; egress *targeting* is governed by the H.7 allowlist on the endpoint, never by `payload.*`.)

---

## 8. Security model

> **As built vs design.** Rows marked *(design intent)* below describe controls the code does not implement today: the `IRateLimiterPartitionStore` two-tier limiter, `IIdempotencyGuard` retention floors, `KeyUsageBinding` rotation, the header/body **two-policy split** and the `AllowRequestBody` / `MaxRequestBytes` byte clamps, and reserved-header rejection on `CustomHeaders` (as built, `CustomHeaders` are stored and sent verbatim, appended after the `webhook-*` headers). What is built: token + per-adapter signature verification, `FixedTimeEquals` comparisons, the 10-minute generic-adapter replay tolerance, the endpoint-salted journal dedup, the `256 KiB` inbound cap and content-type allowlist, `ITokenProtector` sealing of both secret kinds, Standard Webhooks outbound signing with rotation overlap, the shared `egress-allowlisted` client (resolve-then-pin, https-only, no redirects, blocked-range guard), the lifecycle deny-list, and endpoint auto-disable at 20 failures.

| Concern | Control (reused contract in **bold**) |
|---------|---------------------------------------|
| **Inbound auth** | Opaque per-endpoint `Token` (64 url-safe chars, `RandomNumberGenerator`, **OverlayToken model**), `[AllowAnonymous]`, validated at request, **scrubbed from logs**. Plus the per-adapter signature — token alone is never sufficient for HMAC adapters. |
| **Inbound verification** | Per-adapter (`IInboundWebhookAdapter.Verify`): the `supporter` adapter verifies per `SourceKey` (Patreon `X-Patreon-Signature` HMAC-MD5, Fourthwall/Shopify HMAC-SHA256, Ko-fi `verification_token` body compare via FixedTimeEquals), GitHub `X-Hub-Signature-256` HMAC, generic configurable. In-box **`HMACSHA256` + `CryptographicOperations.FixedTimeEquals`** (mirrors `twitch-eventsub.md` §3.6). Invalid → `4xx`, **never processed**. |
| **Inbound replay** | *(as built: the 10-minute tolerance is `GenericInboundWebhookAdapter.ReplayTolerance`, a stale timestamp surfaces as `InvalidSignature`; dedup is the journal row — no `ExpiresAt` and no `IIdempotencyGuard`, §3.2 step 4b. The floors below are design intent.)* **Per-adapter, with a dedup-retention SECURITY FLOOR (§3.2 step 4, §11 #1).** Generic adapter: required `webhook-timestamp` + **10-min tolerance** (matching in-house EventSub) is the primary guard; dedup is the backstop (24h `ExpiresAt`). Ko-fi / GitHub have **no timestamp** → the **dedup row is the SOLE replay barrier**, so its `ExpiresAt` is pinned to a **30-day fixed floor** (not a perf knob — the pruner must never shorten it). Dedup via **`IIdempotencyGuard`** O.4 (`Scope="webhook:in:{endpointId}"`, `ExpiresAt` per the floor above). No-HMAC adapters (kofi / generic-shared-secret-in-body) key the claim on `SHA-256(rawBody)+":"+ProviderEventId` (server-observed body hash) so a chosen-`ProviderEventId` pre-claim cannot shadow a distinct legit event. *(As built the same body-hash key shape folds into the journal `EventId`, and applies to every adapter except `Github` and HMAC-mode `Generic`, §3.2.1.)* |
| **Inbound DoS hardening** | *(as built: `[EnableRateLimiting(Anonymous)]` on the controller; the two-tier `IRateLimiterPartitionStore` below is design intent, §5.2)* Size cap → `413`; method allowlist → `405`; content-type → `415`; rate limit → `429` via **`IRateLimiterPartitionStore`** **two tiers** — **pre-resolution** (`wh:in:ip:{clientIpHash}`, default 60/min/IP, + optional `wh:in:rawtok:{sha256(token)}`) runs **before** the DB token lookup to throttle unknown-token floods/guessing, then **post-resolution** (`wh:in:{endpointId}` + `wh:in:tenant:{broadcasterId}`). The `UnknownEndpoint` 404 path emits **no** bus event (no unauthenticated amplification). Generic errors (no internal leak); deny-by-default. |
| **Outbound SSRF** | *(as built: the shared core in `Sandbox/EgressHttpClient.cs` + `EgressAddressGuard.cs` — https-only via `EgressSchemeHandler`, no redirects, resolve-then-pin over `resolved[0]`, blocked ranges `0/8`, `127/8`, `10/8`, `172.16/12`, `192.168/16`, `169.254/16`, `100.64/10`, broadcast, `::1`, `::`, `fc00::/7`, `fe80::/10`, IPv4-mapped IPv6 normalized first; **multicast is not blocked — S-EGRESS-GUARD-MULTICAST**. The FQDN allowlist match is done by `OutboundWebhookEndpointService.CreateAsync` and re-checked by `OutboundWebhookTargetUrl.TryBuild` at send time, not inside the client. The `MaxResponseBytes` response cap and the header/body policy split described below are design intent.)* **Same SSRF *core*, different (server-controlled) header+body policy — NOT a verbatim reuse.** The IP-pin/allowlist/redirect/metadata-block controls are reused **unchanged** from `code-execution-sandbox.md` §7 (the binding requirement): every outbound delivery goes through the **same `egress-allowlisted` `SocketsHttpHandler.ConnectCallback`** (resolve-then-pin to the validated IP, TLS `TargetHost`=FQDN), `https`-only, FQDN must match an enabled **`HttpEgressAllowlist`** (H.7) row, reject `127/8`,`10/8`,`172.16/12`,`192.168/16`,**full `169.254/16`** (+`169.254.169.254`),`100.64/10`,`0.0.0.0/8`,`::1`,`fc00::/7` (ULA),`fe80::/10` (link-local),`::ffff:0:0/96`,multicast; **redirects disabled**; response capped (`MaxResponseBytes`). **But the sandbox front-end's *guest* header/body clamp must NOT be reused as-is** — it strips down to `Accept`/`Content-Type` and gates bodies behind `AllowRequestBody` (default off), which would silently drop the Standard-Webhooks `webhook-id`/`webhook-timestamp`/`webhook-signature` headers (receiver rejects every delivery as unsigned → auto-disable) and the JSON body. Instead the **trusted webhook dispatcher injects** the signature/`webhook-*` headers, the author `CustomHeaders`, and the rendered body **server-side** (this is a first-party signed sender, not an untrusted guest), and the H.8 endpoint's H.7 row is created with **`AllowRequestBody=true`** and a webhook-sized **`MaxRequestBytes` = the 256 KiB inbound cap** (not the few-KiB sandbox default). See §3.6 + §8.1. H.8 still points at the H.7 row for the egress boundary; only the per-caller header/body **policy object** differs. |
| **Outbound signing** | Standard Webhooks: `webhook-id` / `webhook-timestamp` (unix s) / `webhook-signature` = `v1,<base64 HMAC-SHA256(secret, "<id>.<timestamp>.<payload>")>`, space-delimited multi-sig during rotation. In-box **`HMACSHA256`**; **no 3rd-party**. |
| **Secret storage** | *(as built: one sealed-envelope column per secret via `ITokenProtector`, context `(broadcasterId, "webhook:in"\|"webhook:out", endpointId)`, unsealed per request with `TryUnprotectAsync`; no `KeyUsageBinding`; §3.1/§3.5)* `whsec_` (outbound) + verification secret (inbound) stored as AEAD ciphertext via **`ISubjectKeyService.ProtectAsync`** / **`IFieldCipher`** (AES-256-GCM) — never plaintext. Design binding (§3.1/§3.5): `cryptoKeyId` from `GetOrCreateTenantKeyAsync(broadcasterId)`; **`CipherAad(TenantId=broadcasterId, Provider="webhook:in"|"webhook:out", TokenType=endpointId, KeyVersion)`** identical on encrypt/decrypt (4-field record, not a `‖` string); `resourceTable`/`resourceColumn` = the table + each cipher column (incl. `SecondarySigningSecretCipher`) so `RotateKeyAsync` re-encrypts every secret column via `KeyUsageBinding`. Rotation = new `whsec_`, overlap-valid (multi-sig). Crypto-shred via **`DestroyKeyAsync`** (mirrors `IntegrationTokens` envelope; `AppSetting.SecureValueCipher` for any global-secret case). |
| **Outbound delivery** | At-least-once (receivers dedupe; we send the `webhook-id`), retry exp backoff+jitter, **auto-disable after 20 consecutive failures** (dead-letters the in-flight delivery). Worker under **`IRunOnceGuard`** (`"webhook-delivery-drain"`, no double-deliver multi-instance). *(Design intent, not built: `IIdempotencyGuard` (`Scope="webhook:out"`) so the same event never double-enqueues, and dead-letter after max attempts — §3.6, §3.7, open owner questions.)* |
| **Tenant isolation** | Every row carries `BroadcasterId`; management endpoints gate per-action via `IActionAuthorizationService.AuthorizeActionAsync(userId, channelId, actionKey)` (Gate-2) after `[Authorize]` + tenant resolution (Gate-1). Ingest resolves tenant **from the endpoint row**, never from the request body. |
| **Exposure** | SaaS `managed_edge` (public). Self-host `opt_in_tunnel` (operator opts in via reverse-proxy/tunnel; default-deny). |

### 8.1 Outbound egress: shared SSRF core, per-caller header/body policy (no second client) — design intent for the policy split

> **As built:** the shared core exists (`EgressHttpClient`, one named client used by the sandbox, outbound webhooks, link previews and custom-data fetches). The **per-caller policy object does not**: the client has no header allowlist and no request-body clamp, `HttpEgressAllowlist.AllowRequestBody` / `MaxRequestBytes` are columns that nothing reads, and the trusted-webhook path simply builds its own `HttpRequestMessage`. The two-policy split and the byte clamps are **design intent**, not code; the architecture test the next bullet describes is not built either.

The fix for "the reused sandbox client strips exactly what webhooks must send" is to **factor the egress policy**, not to stand up a parallel client (a parallel un-validated client is precisely the SSRF regression the lens hunts for):

- **Shared, unchanged:** the `egress-allowlisted` `SocketsHttpHandler` + `ConnectCallback` IP-pin, FQDN allowlist match, resolved-IP re-validation (metadata/internal/link-local blocks), no-redirects, response cap. Owned by `code-execution-sandbox.md` §7; the webhook path goes through the **same handler instance** — SSRF cannot be re-opened. An **architecture test asserts the webhook dispatcher's `HttpClient` resolves the `egress-allowlisted` named client and that its outbound requests traverse that same `ConnectCallback`** (so no one can quietly add a second egress path).
- **Per-caller policy object (the only difference):** the header-allowlist + request-body clamp are a **policy parameter**, not hard-coded into the handler. Two policies exist: the **sandbox/guest** policy (header set = `Accept`/`Content-Type`, body gated by `AllowRequestBody`, default off — for the untrusted `http.fetch` guest — there is no `http_request` pipeline action) and the **trusted-webhook** policy (the dispatcher attaches the `webhook-id`/`webhook-timestamp`/`webhook-signature` + author `CustomHeaders` + rendered body server-side; the H.7 row is provisioned `AllowRequestBody=true`, `MaxRequestBytes=256 KiB`). The guest can still never reach this policy — it is selected by the **caller** (trusted dispatcher vs guest front-end), server-side, never by anything crossing the sandbox boundary.

This keeps one SSRF owner and one connect path while letting the trusted first-party sender transmit signed headers + a webhook-sized body.

---

## 9. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`). **As built, most registrations are by assembly scan or naming convention; only the items marked explicit are written out.** Lifetimes: row-touching use-case services **Scoped**; pure verifier/signer **Singleton**; adapters **Transient** (stateless, multi-registered); the drain worker **Hosted**.

```csharp
// Endpoint services — auto-registered by the "*Service" naming convention (Scoped):
//   IInboundWebhookEndpointService -> InboundWebhookEndpointService
//   IOutboundWebhookEndpointService -> OutboundWebhookEndpointService

// Pure crypto primitives (explicit, Singleton, in-box HMACSHA256)
services.AddSingleton<IInboundSignatureVerifier, InboundSignatureVerifier>();
services.AddSingleton<IOutboundWebhookSigner, OutboundWebhookSigner>();

// Per-provider inbound adapters — assembly scan, Transient, one class per WebhookAdapterKind (seven):
//   Kofi, Github, Generic, Fourthwall, Shopify, Patreon, Buymeacoffee
services.AddImplementationsOf<IInboundWebhookAdapter>(infrastructure, ServiceLifetime.Transient);

// Core ingest + egress paths (explicit, Scoped)
services.AddScoped<IInboundWebhookDispatcher, InboundWebhookDispatcher>();
services.AddScoped<IOutboundWebhookDispatcher, OutboundWebhookDispatcher>();

// Body renderer (explicit, Singleton)
services.AddSingleton<IWebhookBodyTemplateRenderer, WebhookBodyTemplateRenderer>();

// Pipeline action — picked up by the ICommandAction scan (no manual line for SendWebhookAction).
// Event handlers — picked up by the IEventHandler<> scan: InboundWebhookAutomationBridge, SupporterWebhookBridge.
// Fan-out — picked up by the IJournalPostCommitHook scan: OutboundWebhookFanoutHandler.

// Retry/dead-letter drain (explicit)
services.AddScoped<WebhookRetryProcessor>();
services.AddHostedService<WebhookDeliveryWorker>();          // PeriodicTimer 30 s; IRunOnceGuard lease "webhook-delivery-drain"

// egress-allowlisted named HttpClient — one registration shared with the sandbox (Sandbox/EgressHttpClient + EgressSchemeHandler).
```

The `egress-allowlisted` client, `IEventJournal`, `ITokenProtector`, `ISubjectKeyService`, `IRunOnceGuard`, `IPipelineEngine` and `IEventResponseExecutor` are owned by their own subsystems and reused, not re-registered here.

> **As built (`OutboundWebhookFanoutHandler`, `IJournalPostCommitHook`):** the hook fast-skips when the tenant has no enabled endpoint, then flattens the committed event's **top-level** payload properties into `event.<snake_case>` variables (plus `event.id`, `event.type`, `event.occurred_at`, `event.broadcaster_id`) — no depth/size bound — and runs `EnqueueForEventAsync` **detached** on a fresh DI scope (`Task.Run`, `CancellationToken.None`, fire-and-forget; the most recent task is kept on an internal `LastDispatch` test seam). Per-endpoint event-type filtering (`Subscribes`, with `*` = all catalogue events) happens in the dispatcher. **The self-amplification guard is the lifecycle deny-list only:** `OutboundWebhookEventCatalogue.LifecycleDenyList` (the five webhook lifecycle event class names) is excluded from the catalogue, `*` never matches it, and an explicit subscription to one is rejected at save with **`VALIDATION_FAILED`** (not `event_type_not_subscribable`); an unknown type outside the catalogue is rejected with the same code. **The `CausationId` cycle guard is NOT built** — nothing stamps `CausationId` on outbound-triggered emissions or refuses to fan out a chain already containing a send for the same endpoint; the deny-list is the only barrier (defense in depth is missing).
>
> **`OutboundWebhookFanoutHandler`.** Outbound is triggered two ways: (a) explicitly by the `send_webhook` pipeline action (§6), and (b) declaratively by subscribing an endpoint to event types. For (b), a thin observer is invoked **after** each event is journaled and calls `EnqueueForEventAsync` for every event whose `EventType` an enabled endpoint lists in `SubscribedEventTypes`. The hook signature is `OnCommittedAsync(EventRecord)`; `EventRecord` carries `EventType` + `BroadcasterId` + `PayloadJson` (the `[VC:JSON]`-serialized payload) but **not** a flattened bag — so the handler **deserializes `PayloadJson` with Newtonsoft (schema §1.4) and flattens it into the `IReadOnlyDictionary<string,string>` variable bag** for `EnqueueForEventAsync(broadcasterId, eventType, variables, journalEventId)`. This payload is a **trusted, server-generated** journaled domain event (not external input), so the §7.1 inbound `payload.*` taint caps do **not** apply to it; only a flatten depth/size bound (mirroring §7.1's 2 KiB/field · 64 KiB/bag) guards against a pathological event.
>
> **Wiring (resolves the "hook that doesn't exist" gap).** The previous "piggyback the `JournalingEventBusDecorator` post-journal hook keyed on `EventType`" route assumed a seam the decorator never exposed (it only does `capture → delegate`; and a generic `IEventHandler<IDomainEvent>` is impossible because handlers resolve per concrete `TEvent` — `event-store.md` §3.2). So this subsystem **requires `event-store.md` to expose a real post-commit observer seam, `IJournalPostCommitHook`** (added there in §3.2/§7): the decorator, after `CaptureAsync` commits the journal row, invokes every registered `IJournalPostCommitHook.OnCommittedAsync(EventRecord)` — one wiring point, EventType-agnostic at the seam, the handler filters by `SubscribedEventTypes`. `OutboundWebhookFanoutHandler` implements it. (No per-`TEvent` fallback — that route is also unimplementable as a single registration for the same per-concrete-handler reason; the seam is the binding answer.) Without this seam, declarative `SubscribedEventTypes` endpoints would never fire — only the `send_webhook` action would.
>
> **Self-amplification guard (binding — must not loop).** The fan-out match set is **business/domain events only**. The webhook subsystem's own lifecycle events (`OutboundWebhookEnqueuedEvent`, `OutboundWebhookAttemptedEvent`, `OutboundWebhookAutoDisabledEvent`, `InboundWebhookReceivedEvent`, `InboundWebhookRejectedEvent`) are on a **hard deny-list**: `'*'` means "all **subscribable business** events" and **never** matches a webhook-lifecycle type, and an explicit subscription to one of those types is rejected at endpoint save (`Result.Failure("event_type_not_subscribable")`). Reason: an endpoint subscribed to `'*'` (or to a lifecycle type) would have each delivery emit `OutboundWebhookEnqueuedEvent`/`OutboundWebhookAttemptedEvent`, which the post-commit hook would re-match and re-enqueue — an unbounded cascade the outbound idempotency guard cannot break (every hop mints a fresh `webhook-id`, so `TryClaimAsync` is always `IsFirst=true`). In addition the fan-out stamps **`CausationId`** on every outbound-triggered emission and **refuses to fan out** an event whose causation chain already contains an outbound-webhook send for the **same endpoint** (defense in depth against any other cycle). Test (§10): an endpoint subscribed to `'*'` that fires once produces **exactly one** delivery, not a growing cascade.

EF configurations (`NomNomzBot.Infrastructure/Platform/Persistence/Configurations/`, flat): `OutboundWebhookEndpointConfiguration`, `OutboundWebhookDeliveryConfiguration`, `InboundWebhookEndpointConfiguration`. As built, `SubscribedEventTypesJson`, `CustomHeadersJson` and `GenericConfigJson` are plain `text` columns whose (de)serialization the services own with Newtonsoft — there are no `ValueConverter`s. (`OutboundWebhookEndpoint.BodyIsJson` uses `HasDefaultValue(true)`.) New `IApplicationDbContext` `DbSet`s: `OutboundWebhookEndpoints`, `OutboundWebhookDeliveries`, `InboundWebhookEndpoints`.

**Deployment-profile adapter variants** (no second impl set — the core services call profile-agnostic abstractions):

| Capability | lite (self-host) | full / SaaS |
|-----------|------------------|-------------|
| Inbound reachability (`ExposureModel`) | `opt_in_tunnel` — route exists; operator exposes via reverse-proxy / Cloudflare tunnel (opt-in) | `managed_edge` — publicly reachable out of the box |
| Inbound rate limiter (`IRateLimiterPartitionStore`) | in-memory partitioned counter (single node) — both the pre-resolution IP/raw-token tier and the post-resolution endpoint/tenant tier | Redis `INCR`+`EXPIRE` (cluster-wide) — both tiers |
| Delivery-drain worker run-once (`IRunOnceGuard`) | no-op (single instance safe) | `pg_try_advisory_lock` (no double-deliver) |
| Outbound egress client | `egress-allowlisted` named client (in-box `SocketsHttpHandler`) — identical both profiles | identical |
| Secret KEK custody (`IKeyVault`) | `local_aes` file keystore | `kms_envelope` (Azure Key Vault) |

---

## 10. Dependencies (from the stack doc)

This subsystem uses **only second-party + already-present** packages — **zero new third-party deps**:

- **`System.Security.Cryptography`** (`HMACSHA256`, `CryptographicOperations.FixedTimeEquals`, `RandomNumberGenerator`) — in-box; all signing (Standard Webhooks outbound) + verification (GitHub/generic inbound) + opaque token/secret minting. **No 3rd-party webhook library.**
- **`System.Net.Http` / `IHttpClientFactory`** (in-box) — outbound delivery rides the **`egress-allowlisted` named client** owned by `code-execution-sandbox.md` §7 (single `SocketsHttpHandler` + `ConnectCallback` pinned-IP connect). Not re-registered here; reused.
- **`System.Text.Json`** (`.Strict`, in-box) — untrusted inbound body parse (hot path), exactly as EventSub wire frames.
- **Microsoft.EntityFrameworkCore 10.0.9** (+ provider via adapter: Npgsql 10.0.2 / `Microsoft.EntityFrameworkCore.Sqlite` 10.0.9) — H.8/H.9/H.10 persistence, soft-delete + tenant named query filters (EF10), `[VC:JSON]` converters via hand-rolled `ValueConverter<T,string>` (Newtonsoft.Json per schema §1.4).
- **Reused first-party contracts (no package):** `IEventJournal` + `ITenantSequenceAllocator` + `IIdempotencyGuard` (`event-store.md`), `IFieldCipher` + `ISubjectKeyService` + `IKeyVault` (`gdpr-crypto.md`), `IRateLimiterPartitionStore` + `IRunOnceGuard` (`platform-conventions.md`), `ITemplateEngine` + `IEventResponseService` + `IPipelineEngine` + `ICommandAction` (`commands-pipelines.md`), `HttpEgressAllowlist` repo + `egress-allowlisted` client (`code-execution-sandbox.md`).
- **Background processing** — in-box `BackgroundService` + `PeriodicTimer` for the retry-drain; `IRunOnceGuard` for multi-node.
- **Validation** — service-layer checks returning `Result<T>` (`VALIDATION_FAILED`, `EGRESS_NOT_ALLOWED`, `INVALID_PATH`, `NOT_FOUND`, `ENDPOINT_DISABLED`); the `AddValidation()` source-generator remark is design text.
- **Testing** — xunit.v3, NSubstitute, AwesomeAssertions; SQLite in-memory for service tests; Testcontainers Postgres for the RLS-isolation + retry-drain concurrency subset. Tests prove **behavior**:
  - signature verify accepts a known-good vector and rejects a one-byte-flipped body;
  - a duplicate `ProviderEventId` on **one** endpoint produces exactly one journal row + one fan-out;
  - **two tenants ingesting the identical `ProviderEventId` produce two distinct journal rows + two independent fan-outs** (the endpoint-salted `WebhookEventId` §3.2.1 — guards the cross-tenant collision);
  - a forged no-HMAC (Ko-fi) request that pre-claims a genuine future `ProviderEventId` does **not** suppress the later genuine event (different `rawBody` → different dedup key, §3.2 step 4);
  - an over-cap body returns `413` with no journal row;
  - **unknown-token flood is throttled by the pre-resolution IP limiter (`429`) and emits no `InboundWebhookRejectedEvent`** (§5.2 step 0/8);
  - **a `webhook`-triggered pipeline that references `{{payload.*}}` in a `ban`/`timeout`/`shoutout`/`send_webhook` sensitive param is rejected at validate (`tainted_payload_in_sensitive_param`)** and never executes (§7.1);
  - **an outbound endpoint subscribed to `'*'` that fires once produces exactly one delivery, not a cascade** (lifecycle deny-list + causation guard, §9);
  - **the webhook delivery path traverses the same `egress-allowlisted` `ConnectCallback`** (architecture test, §8.1) while carrying the signature headers + body (a delivery with stripped `webhook-signature` would be the regression);
  - an outbound delivery row records the triggering `EventType` + `JournalEventId` (from `ActionContext`, §6/§4.4);
  - an outbound non-2xx schedules a `NextRetryAt` and the 20th consecutive failure flips `DisabledAt` + emits `OutboundWebhookAutoDisabledEvent`;
  - a rotated secret signs with two `v1,` signatures during overlap.

---

## 11. Decisions (resolved)

The numeric/policy forks below were **decided at design time**. **Status against the code:** #1 (10-min generic tolerance) is built; the 30 d / 24 h dedup floors are not (dedup is the journal row, §3.2 step 4b); #2 (5 attempts / 7-day outbound idempotency) is **not built** — see §3.7 (retry cap: open owner question); #3 (auto-disable at 20) is built; #4 (256 KiB inbound) is built, the outbound `MaxRequestBytes` clamp is not (§8.1); #5's adapter set has grown to seven kinds and the Streamlabs adapter was **never built** (no Streamlabs adapter exists in the code; the "Streamlabs ships on this seam" claim is dropped).

1. **Inbound replay — 10-min timestamp tolerance + a dedup-retention SECURITY FLOOR.** Inbound replay is guarded two ways, and **both** numbers are fixed so the call site builds and the floor is not tuned away:
   - **Timestamp tolerance is 10 min** (generic adapter, which **requires** a `webhook-timestamp`), matching the in-house EventSub verifier (`twitch-eventsub.md` §3.6) — not Stripe's non-normative 5 min.
   - **Dedup retention `ExpiresAt` (`WebhookReplayRetention`) is the replay boundary — a security floor, not a perf knob:** **30 days** for **Ko-fi and GitHub** (no timestamp → the O.4 dedup row is the *sole* replay barrier, so a long fixed retention is what stops a captured still-valid request from re-firing after expiry; the pruner MUST NOT shorten it below this floor), and **24h** for the **generic** adapter (its required timestamp + 10-min tolerance is the primary guard, so the dedup row only needs to survive a provider redelivery storm). For no-HMAC adapters the claim key folds in `SHA-256(rawBody)` (§3.2 step 4) so a chosen-`ProviderEventId` pre-claim cannot shadow a distinct legit event. Every `IIdempotencyGuard.TryClaimAsync` call passes this as `IdempotencyClaimRequest.ExpiresAt` (the contract requires it).

2. **Outbound retry — 5 attempts over ~1 h; outbound idempotency `ExpiresAt` is 7 days.** The outbound retry schedule is **5 attempts** with exponential backoff + jitter over roughly one hour (~1 min, ~5 min, ~15 min, ~30 min, ~60 min, ± jitter), then **dead-letter**. Stripe's exact schedule/jitter is unpublished, so these are the project's numbers, fixed in config. The **`webhook:out` idempotency `ExpiresAt` (`WebhookOutboundIdempotencyRetention`) is 7 days** — comfortably longer than the full retry-to-dead-letter window so the same event never double-enqueues across the retry lifecycle, and bounded so O.4 does not grow unbounded. Passed as `IdempotencyClaimRequest.ExpiresAt` in every `EnqueueFor*Async` claim.

3. **Outbound auto-disable — 20 consecutive failures.** An outbound endpoint **auto-disables after 20 consecutive failures** (`ConsecutiveFailureCount`): set `DisabledAt`, emit `OutboundWebhookAutoDisabledEvent`; a successful delivery resets the counter. The operator re-enables via `ReenableAsync`.

4. **Body size caps — 256 KiB inbound; H.7 `MaxRequestBytes` outbound.** The inbound body size cap is **256 KiB** (`413` over cap, before full buffering). The outbound request-body cap is the per-row H.7 `MaxRequestBytes` (default 8192, **reject not truncate**); a streamer raises it per endpoint as needed.

5. **Inbound adapter set — seven kinds (was: Ko-fi, GitHub, Generic/Standard-Webhooks).** The original set was **Ko-fi, GitHub, and Generic/Standard-Webhooks** (Generic covers Zapier/IFTTT/Make/Stream Deck/custom). The adapter set has since grown to seven kinds (Ko-fi, GitHub, Generic, Fourthwall, Shopify, Patreon, Buy Me a Coffee) — each one class on the same `IInboundWebhookAdapter` seam. StreamElements is an **integration** (WebSocket + OAuth), **not** a webhook, and belongs to the integrations subsystem — a dependency boundary, not this subsystem's surface.

> Settled foundations (restated for clarity): inbound addressing is the per-channel opaque-token URL `/api/v1/webhooks/in/{token}` (OverlayToken model); outbound signing is Standard Webhooks (`whsec_`, `v1,`, multi-sig rotation); inbound becomes a `Source="webhook"` journal event with a deterministic `EventId` = **`WebhookEventId(broadcasterId, endpointId, ProviderEventId)`** (endpoint+tenant-salted UUIDv5, §3.2.1 — never the bare provider id); the dispatcher owns token resolution (controller does the pre-resolution limiter + size/method/content guards only); `payload.*` is a quarantined **tainted** namespace barred from security-sensitive action params (§7.1); webhook-lifecycle events are deny-listed from outbound fan-out (no self-amplification, §9); `TriggerKind=webhook` is added to `commands-pipelines.md` and runs under the `WebhookSystemActor` non-user contract; secrets are AEAD-enveloped with the explicit `CipherAad`/`KeyUsageBinding` mapping (§3.1/§3.5); SSRF is the reused H.7 + `egress-allowlisted` `ConnectCallback` core under a trusted-webhook header/body policy (§8.1).

---

<!-- merged-from: design/spec/automation-api.md | last change 2026-09-30 -->

# Interface Specification — External Automation API

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** the Streamer.bot WebSocket/HTTP API (`docs.streamer.bot/api/websocket` — the ecosystem reference whose `request`/`id`/`status` + `event` message shape third-party tools, Stream Deck plugins, Touch Portal and `@streamerbot/client`-style libraries already speak; modeled, not copied). Corpus: `commands-pipelines.md` (§3.3 `IPipelineEngine.ExecuteAsync(PipelineRequest)`, §3.4 `IPipelineService`/`ICommandService` list, `TriggerKind=manual`); `event-store.md` (§3.1 `IEventJournal`, event naming); `platform-conventions.md` (§2.0 `DomainEventBase`, §3.3 `IDeploymentProfileService.Current`, `IEventBus`, `ICacheService`); `scaling-qos.md` (§4.1 `IRateLimiter`, §6 `IChatProvider`); `identity-auth.md` (`RefreshToken.TokenHash` hashing + `Channels.OverlayToken` opaque-token patterns); `roles-permissions.md` (Gate-2, §5 cell format, `DangerTier`); locked schema `2026-06-16-database-schema.md` (Domain P — platform integrations).
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way (never `.Result`/`.Wait()`); `Result<T>` over exceptions/null; Repository + `IUnitOfWork` (no raw `DbContext` in controllers); typed-interface DI, no MediatR, no Roslyn; responses `StatusResponseDto<T>` / `PaginatedResponse<T>`; controllers `[ApiVersion("1.0")]`; UUIDv7 `Guid` PKs (`Guid.CreateVersion7()`); `BroadcasterId Guid` tenant scope; soft-delete filter; Newtonsoft.Json for app JSON; secrets via `IFieldCipher` / hashed-token pattern.

> **AS-BUILT vs TARGET.** The **descriptor-based registry ships**: `IAutomationEventRegistry` is fed by hand-written
> `IAutomationEventDescriptor` implementations (`PublicName`, `Description`, `DomainEventType`, `ProjectPayload`), discovered by
> assembly scan in `NomNomzBot.Infrastructure/AutomationApi/Events/` — exposing a new event today means adding one descriptor,
> and only events that have a descriptor are on the stream. The **expose-all event stream** that D6 and §3 (`IAutomationEventRegistry`,
> the `[Event]`/`[NotExposed]`/`[Pii]` attribute projection over the unified event catalog of `dev-platform.md` §1–§2) describe is the
> **target**, not yet built; it is the slice **S-AUTOMATION-EXPOSE-ALL**. Read D6, §2's `Visibility=Internal` audit events, §3's
> `IAutomationEventRegistry` block, §4.2's event rules and §6's "delivers **every** catalog event" test as the target contract.
> The data-plane REST surface in §4.1 is as built.

> **Why.** Streamer.bot's biggest extensibility win is its WebSocket/HTTP server: external surfaces — Stream Deck, Touch Portal, Bitfocus Companion, mobile remotes, custom scripts in any language — connect, **run any action**, **subscribe to the event stream**, read state, and send chat. Our SignalR hubs (`DashboardHub`/`OverlayHub`/`OBSRelayHub`/`AdminHub`) serve our own frontend/overlays over a Microsoft-client transport; they are **not** a language-agnostic third-party surface, and `webhooks.md` is a passive event-adapter layer, not a command/query/subscribe API. This subsystem adds the missing active control surface: a documented **plain WebSocket + REST** API, authed by per-channel scoped tokens, that drives pipelines and streams events to any tool. It is the foundation the first-party **Stream Deck** integration and any community control surface ride on.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Plain WebSocket + REST — deliberately NOT SignalR.** The whole point is language-agnostic third-party tooling; SignalR would lock integrators into the MS client. The existing hubs stay internal (frontend/overlay); this surface is independent. Message shape (`op`/`id` request → correlated `response`, plus pushed `event`) mirrors Streamer.bot's proven shape so existing tools/clients port with minimal effort. |
| D2 | **Per-channel scoped API tokens.** A token is a channel-owned credential (Plane-B / broadcaster automation — **not** a Plane-C IAM principal). High-entropy opaque secret, **stored hashed** (`TokenHash`, the `RefreshToken` pattern), shown **once** on creation; a non-secret `TokenPrefix` identifies it in the UI afterward. Default-deny **scopes** (`invoke` \| `read` \| `events` \| `chat`) + optional `AllowedPipelineIds` invoke-allowlist. **Auth is always required** — no auth-optional mode (default-deny), even on localhost self-host. |
| D3 | **Auth transport: header or first-message — never query-param.** Native tools send `Authorization: Bearer <token>` on the REST request / WS handshake. Browser clients (which cannot set WS handshake headers) send a first `{ "op":"authenticate", "token":"…" }` within a short auth-timeout, else the socket closes. Tokens never travel in a query string (contrast the SignalR `?access_token=` hubs — acceptable for those, not here). |
| D4 | **Two planes.** **Management plane** (token CRUD) lives under `/api/v1/automation/*`, JWT-authed, Gate-2 `automation:tokens:*` (Broadcaster / `Critical`). **Data plane** (the external API itself) lives under `/automation/v1/*` + WS `/automation/v1/stream`, authed by `IAutomationTokenAuthenticator` against the token + its scopes. |
| D5 | **Invocation = `TriggerKind=manual`.** `POST /automation/v1/invoke` resolves the pipeline (by id or name), enforces scope `invoke` + the token allowlist, and calls `IPipelineEngine.ExecuteAsync` with a synthetic **automation actor** (`TriggeredByDisplayName` = token name; `{{trigger.source}}` = `automation`). No new execution path. |
| D6 | **Event stream is expose-all with PII projection** (owner 2026-08-22; `dev-platform.md` §1–§2). **Every** domain event on `IEventBus` is exposed on the stream under its wire name from the **unified event catalog** (`dev-platform.md` §2 — `[Event(wireName, Visibility)]` class attribute, auto-reflected); the wire payload is the **attribute-generated projection** — `[NotExposed]` members never leave the server, `[Pii]` members are present for Broadcaster+ tiers and stripped from Public. Registration is **attribute-driven and descriptor-free**: exposing a new event = declare the event type, no descriptor, no engine edit; an unannotated event ships at the default visibility with all plain fields. The bridge consumes `IEventBus`, fans out to locally-connected sessions holding scope `events`; cluster-wide for free because the bus is cluster-wide (`RedisEventBus` on SaaS), so each node serves its own sessions with no cross-node session routing. |
| D7 | **Profile-agnostic surface; exposure differs, API identical.** Self-host binds the data plane on localhost + LAN (remote via the operator's existing opt-in tunnel — `ExposureModel.OptInTunnel`); SaaS exposes it at the managed edge per-tenant. Same routes, same protocol, same auth on both — only the bind/exposure (owned by the existing `ExposureModel`) changes. |
| D8 | **Rate-limited + audited.** Every data-plane call passes `IRateLimiter` on a per-token bucket (tier-scaled: safe baseline + headroom). Token lifecycle (`created`/`rotated`/`revoked`) is journaled (Critical-tier credential). |
| D9 | **Schema:** **P.17 `AutomationApiToken`** (tenant-scoped, soft-delete). WS sessions are ephemeral (in-memory, per node) — **no session table**. Boundary vs `webhooks.md`: webhooks = passive event adapters (in/out); this = active command/query/subscribe. No overlap. |

---

## 1. Entities

Domain P. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`AutomationApiToken`** | **P.17 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Name string(100)` (label); `TokenHash string(64)` **Unique** (SHA-256 of the secret — the secret is never stored); `TokenPrefix string(16)` (non-secret display id, e.g. `nnzb_ak_AB12`); `ScopesJson text` **[VC:JSON]** (`string[]` ⊆ `invoke`\|`read`\|`events`\|`chat`); `AllowedPipelineIdsJson text?` **[VC:JSON]** (`Guid[]`; null/empty ⇒ any pipeline when `invoke` granted); `LastUsedAt DateTime?`; `ExpiresAt DateTime?` (null ⇒ no expiry); `RevokedAt DateTime?`; `CreatedByUserId Guid` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Name)`. |

No table for WS sessions or subscriptions (D9) — they live in `IAutomationSessionRegistry` (in-memory, per node).

---

## 2. Domain events

Inherit `DomainEventBase` (platform-conventions §2.0: `Guid EventId`, `Guid BroadcasterId`, `DateTimeOffset OccurredAt`). Published via `IEventBus`; journaled for audit.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record AutomationTokenCreatedEvent : DomainEventBase
{
    public required Guid TokenId { get; init; }
    public required string TokenName { get; init; }
    public required IReadOnlyList<string> Scopes { get; init; }
    public required Guid CreatedByUserId { get; init; }
}

public sealed record AutomationTokenRevokedEvent : DomainEventBase
{
    public required Guid TokenId { get; init; }
    public required Guid RevokedByUserId { get; init; }
}
```

These are **internal audit** events (class-level `[Event(Visibility=Internal)]` — a token's own lifecycle is not streamed to automation clients, D6).

---

## 3. Service interfaces

Namespace `NomNomzBot.Application.AutomationApi`. `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/AutomationApi/`.

```csharp
// ── Management plane (JWT, Gate-2) ──────────────────────────────────────────
public interface IAutomationApiTokenService
{
    Task<Result<PagedList<AutomationTokenDto>>> ListAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    // Returns the one-time plaintext secret in IssuedAutomationTokenDto.Secret; never retrievable again.
    Task<Result<IssuedAutomationTokenDto>> CreateAsync(Guid broadcasterId, Guid actorUserId, CreateAutomationTokenRequest request, CancellationToken ct = default);
    Task<Result<IssuedAutomationTokenDto>> RotateAsync(Guid broadcasterId, Guid tokenId, Guid actorUserId, CancellationToken ct = default);
    Task<Result> RevokeAsync(Guid broadcasterId, Guid tokenId, Guid actorUserId, CancellationToken ct = default);

    // The subscribable public event types (for integrators building against the stream).
    Task<Result<IReadOnlyList<AutomationEventCatalogItem>>> GetEventCatalogAsync(CancellationToken ct = default);
}

// ── Data plane (API-token authed) ───────────────────────────────────────────
public interface IAutomationTokenAuthenticator
{
    // Resolves a presented secret → principal (validates hash, expiry, revocation, soft-delete); touches LastUsedAt.
    Task<Result<AutomationPrincipal>> AuthenticateAsync(string presentedSecret, CancellationToken ct = default);
}

public interface IAutomationCommandService
{
    // Each method enforces principal.Scopes (and the invoke allowlist) + IRateLimiter before acting.
    Task<Result<AutomationInvokeResult>> InvokePipelineAsync(AutomationPrincipal principal, AutomationInvokeRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<AutomationPipelineRef>>> ListPipelinesAsync(AutomationPrincipal principal, CancellationToken ct = default);
    Task<Result<IReadOnlyList<AutomationCommandRef>>> ListCommandsAsync(AutomationPrincipal principal, CancellationToken ct = default);
    Task<Result<AutomationInfo>> GetInfoAsync(AutomationPrincipal principal, CancellationToken ct = default);
    Task<Result> SendChatAsync(AutomationPrincipal principal, AutomationChatRequest request, CancellationToken ct = default);
}

// ── Event stream ────────────────────────────────────────────────────────────
// The unified event catalog (dev-platform.md §2) is the registry: every DomainEventBase subtype is reflected at
// startup; wire name + visibility come from the class-level [Event(wireName, Visibility)] attribute (default:
// "<Module>.<EventName>" / Public), the projection is generated from [NotExposed]/[Pii] — no per-event descriptor.
public interface IAutomationEventRegistry
{
    bool TryGet(Type domainEventType, out AutomationEventCatalogItem item);   // wire name + visibility + projector
    IReadOnlyList<AutomationEventCatalogItem> Catalog { get; }                 // the full reflected catalog (D6)
    object Project(DomainEventBase domainEvent, AutomationVisibility viewerTier); // attribute-generated projection
}

// Consumes IEventBus; pushes matching public events to locally-connected sessions with scope `events`.
public interface IAutomationEventBridge { /* hosted; no public methods */ }

// In-memory per-node session + subscription tracking (filters by event PublicName / wildcard, by token scope).
public interface IAutomationSessionRegistry
{
    void Register(AutomationSession session);
    void Unregister(string sessionId);
    IReadOnlyCollection<AutomationSession> SubscribersOf(string publicEventName);
}

public sealed record AutomationPrincipal(Guid BroadcasterId, Guid TokenId, string TokenName, IReadOnlyList<string> Scopes, IReadOnlyList<Guid>? AllowedPipelineIds);
public sealed record CreateAutomationTokenRequest(string Name, IReadOnlyList<string> Scopes, IReadOnlyList<Guid>? AllowedPipelineIds, DateTime? ExpiresAt);
public sealed record IssuedAutomationTokenDto(Guid Id, string Name, string TokenPrefix, string Secret, IReadOnlyList<string> Scopes, DateTime? ExpiresAt);
public sealed record AutomationTokenDto(Guid Id, string Name, string TokenPrefix, IReadOnlyList<string> Scopes, IReadOnlyList<Guid>? AllowedPipelineIds, DateTime? LastUsedAt, DateTime? ExpiresAt, DateTime CreatedAt);
public sealed record AutomationInvokeRequest(Guid? PipelineId, string? PipelineName, IReadOnlyList<string>? Args, IDictionary<string, string>? Variables);
public sealed record AutomationInvokeResult(Guid PipelineId, Guid ExecutionId, bool Accepted);
public sealed record AutomationChatRequest(string Text, string? ReplyToMessageId, string? WhisperToTwitchUserId);
public sealed record AutomationEventCatalogItem(string PublicName, string Description);
```

**Invocation (D5):** `InvokePipelineAsync` resolves the pipeline within `principal.BroadcasterId`, rejects (scope/allowlist) with a typed `Result` failure, then builds a `PipelineRequest { TriggerKind = "manual", BroadcasterId = principal.BroadcasterId, PipelineId, TriggeredByDisplayName = principal.TokenName, Args, InitialVariables }` and calls `IPipelineEngine.ExecuteAsync`. `Accepted=true` once enqueued (fire-and-forget execution; the API does not block on full pipeline completion).

---

## 4. The data-plane protocol

### 4.1 REST (`/automation/v1`, API-token authed)

JSON in/out, `StatusResponseDto<T>` envelope (it is still our API). Auth: `Authorization: Bearer <secret>`. `429` with `Retry-After` when `IRateLimiter` denies.

| Verb | Path | Scope | Purpose |
|---|---|---|---|
| GET | `/automation/v1/info` | `read` | broadcaster + instance summary (`AutomationInfo`) |
| GET | `/automation/v1/pipelines` | `read` | invocable pipelines (id, name) |
| GET | `/automation/v1/commands` | `read` | commands (name, aliases) |
| POST | `/automation/v1/invoke` | `invoke` | run a pipeline (`AutomationInvokeRequest` → `AutomationInvokeResult`) |
| POST | `/automation/v1/chat` | `chat` | send message / reply / whisper (`AutomationChatRequest`) |
| GET | `/automation/v1/music/now-playing` | `read` | current playback state (`AutomationNowPlayingDto`) |
| GET | `/automation/v1/music/devices` | `read` | the broadcaster's playback devices on the active music provider (`AutomationDeviceDto` list) |
| GET | `/automation/v1/music/playlists` | `read` | the broadcaster's playlists on the active music provider, paged (`?limit` 1-50, default 20; `?offset`) |
| GET | `/automation/v1/obs/scenes` | `read` | the channel's OBS scenes (`AutomationObsSceneDto` list) |
| GET | `/automation/v1/obs/inputs` | `read` | the channel's OBS inputs |
| GET | `/automation/v1/obs/scene-items` | `read` | scene items of an OBS scene (`?sceneName`) |
| GET | `/automation/v1/obs/scene-transitions` | `read` | the channel's OBS scene transitions |
| GET | `/automation/v1/obs/source-filters` | `read` | filters on an OBS source (`?sourceName`) |
| GET | `/automation/v1/obs/state` | `read` | live streaming/recording state (`AutomationObsStateDto`) — the seed read a tile makes before the first push event |
| POST | `/automation/v1/pair` | anonymous | redeem a dashboard-issued pairing code for a one-time token secret (single-use, brute-force guarded) |
| POST | `/automation/v1/pair/device/init` | anonymous | device-initiated pairing, step 1 — returns an opaque device code to poll plus a short user code + verification URL |
| POST | `/automation/v1/pair/device/poll` | anonymous | device-initiated pairing, step 3 — poll by device code until an operator approves (step 2 is the JWT-authed `GET`/`POST api/v1/automation/pair/device/approve`) |
| POST | `/automation/v1/refresh` | any token | self-refresh the presented token's secret before it expires |
| GET | `/automation/v1/stream` | `events` | **WebSocket upgrade** (see §4.2) |

### 4.2 WebSocket (`/automation/v1/stream`)

Text frames, one JSON object per frame. Client requests carry `op` + `id` (correlation) + payload; server replies with a `response` carrying the same `id` + `status`; subscribed events arrive as unsolicited `event` frames.

```jsonc
// server → client, on connect
{ "op": "hello", "data": { "instanceId": "…", "apiVersion": "1.0", "authRequired": true, "authTimeoutSeconds": 10 } }

// client → server (browser clients only; native clients authed via handshake header)
{ "op": "authenticate", "id": "1", "token": "nnzb_ak_…" }

// client → server: subscribe to event names or "*"; run a pipeline; send chat
{ "op": "subscribe",   "id": "2", "events": ["Twitch.ChatMessage", "Supporter.Received", "Custom.*"] }
{ "op": "invoke",      "id": "3", "pipelineName": "shoutout", "args": ["@someone"] }
{ "op": "sendChat",    "id": "4", "text": "hello chat" }

// server → client: correlated reply
{ "op": "response", "id": "3", "status": "ok", "data": { "executionId": "…", "accepted": true } }
{ "op": "response", "id": "3", "status": "error", "error": { "code": "scope_denied", "message": "token lacks scope 'invoke'" } }

// server → client: a subscribed public event
{ "op": "event", "type": "Supporter.Received", "broadcasterId": "…", "occurredAt": "…", "data": { "kind": "tip", "from": "…", "amount": 5.00, "currency": "USD", "message": "…" } }
```

**Rules:** unauthenticated sockets accept only `authenticate` and are closed after `authTimeoutSeconds`; each op enforces the token's scope (`subscribe`→`events`, `invoke`→`invoke` + allowlist, `sendChat`→`chat`); subscriptions are filtered server-side against the **unified event catalog** (D6) and the token scope — an event marked `Visibility=Internal` is never sent; every other event is sent with its tier projection. Wildcards (`Custom.*`, `*`) match catalog wire names. The server pushes only events for the token's `BroadcasterId`.

### 4.3 Exposure (D7)

The routes/protocol are identical on every profile. Binding is owned by the existing `ExposureModel` (`platform-conventions`): self-host binds localhost + LAN (the operator's own tunnel for remote); SaaS serves it at the managed per-tenant edge. No profile-specific surface.

---

## 5. REST surface (management plane)

Controller `AutomationTokensController`, `[Route("api/v{version:apiVersion}/channels/{channelId:guid}/automation")]` (as built 2026-07-17 — channel-routed like every other management controller, so the tenant rides the route as the middleware's primary resolution path; the original header-resolved `api/v1/automation` form was revised). `[Authorize]` (JWT). Gate-1 management entry + Gate-2 per-action via `IActionAuthorizationService`; middleware in the pipeline, not the cells.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/tokens` | — | `PaginatedResponse<AutomationTokenDto>` | management / Editor · `automation:tokens:read` |
| POST | `/tokens` | `CreateAutomationTokenRequest` | `StatusResponseDto<IssuedAutomationTokenDto>` | management / Broadcaster · `automation:tokens:write` |
| POST | `/tokens/{id}/rotate` | — | `StatusResponseDto<IssuedAutomationTokenDto>` | management / Broadcaster · `automation:tokens:write` |
| DELETE | `/tokens/{id}` | — | `StatusResponseDto<bool>` | management / Broadcaster · `automation:tokens:write` |
| GET | `/events/catalog` | — | `StatusResponseDto<IReadOnlyList<AutomationEventCatalogItem>>` | management / Editor · `automation:tokens:read` |

Seed in `roles-permissions.md`: **`automation:tokens:read`** (`management`, Editor 30, `Low`) and **`automation:tokens:write`** (`management`, Broadcaster 40, **`Critical`** — a token grants programmatic pipeline-invoke + chat-send + the event firehose, so issuing/rotating/revoking is a channel-control action).

The **data plane** (§4) is **not** in this Gate-2 table: it is authed by `IAutomationTokenAuthenticator` (the API token + its scopes), via a dedicated `ApiTokenAuthenticationHandler` on the `/automation/v1` route group — documented as token-scope-gated, not JWT/Gate-2.

---

## 6. DI & testing

`NomNomzBot.Infrastructure/AutomationApi/DependencyInjection.cs` (`AddAutomationApi()`): `IAutomationApiTokenService`→`AutomationApiTokenService` (Scoped); `IAutomationTokenAuthenticator`→`AutomationTokenAuthenticator` (Scoped); `IAutomationCommandService`→`AutomationCommandService` (Scoped); `AutomationApiTokenRepository` (Scoped); `IAutomationSessionRegistry`→`AutomationSessionRegistry` (Singleton, in-memory); `IAutomationEventRegistry`→`AutomationEventRegistry` (Singleton, **reflects** every `DomainEventBase` subtype into the unified event catalog — attribute-driven, descriptor-free, `dev-platform.md` §2); `IAutomationEventBridge`→`AutomationEventBridge` (Singleton `IHostedService`, subscribes `IEventBus`). The `/automation/v1` route group uses `ApiTokenAuthenticationHandler`; rate-limit buckets resolve through `IRateLimiter` per token.

**Tests (prove behavior):** creating a token returns the plaintext **once** and persists only the hash, with the requested scopes (a second read never exposes the secret); `AuthenticateAsync` accepts a valid secret and rejects an expired/revoked/soft-deleted one and stamps `LastUsedAt`; `InvokePipelineAsync` with scope `invoke` enqueues a `manual`-trigger execution attributed to the token name, while a token lacking `invoke` (or invoking a pipeline outside its `AllowedPipelineIds`) is rejected and **no execution is enqueued**; a `chat`-scoped call reaches `IChatProvider.SendMessageAsync`, a token without `chat` does not; the event bridge delivers a `Supporter.Received` public event **only** to sessions that subscribed to it **and** hold scope `events`, with the **attribute-generated projection** (`[NotExposed]` members absent, `[Pii]` members absent for a Public-tier session), and delivers **every** catalog event (expose-all — an event with no attributes still arrives under its default wire name); rate-limit denial returns `Retry-After` and performs no side effect; rotating/revoking emits the audit events and invalidates the old secret.

---

## 7. Decisions (resolved)

Plain WebSocket + REST, not SignalR (D1); per-channel scoped hashed API tokens, default-deny scopes + invoke-allowlist, always required (D2); header/first-message auth, never query-param (D3); two planes — JWT management vs token-scoped data (D4); invocation via `TriggerKind=manual` with a synthetic automation actor (D5); curated auto-discovered public event catalog, PII-safe, default-deny, cluster-wide via the shared bus (D6); profile-agnostic surface with exposure owned by `ExposureModel` (D7); rate-limited + audited (D8); schema delta **P.17 `AutomationApiToken`**, no session table, no overlap with `webhooks.md` (D9).

---

<!-- merged-from: design/spec/marketplace.md | last change 2026-09-30 -->

# Interface Specification — Import/Export & Marketplace

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** Streamer.bot's import/export ecosystem (portable shareable bundles — the ecosystem reference; we use **ZIP files with a standard per-type schema**, not opaque strings). Corpus: `commands-pipelines.md` (`Pipeline`/`Command` definitions — the primary shareable; `ICommandAction` types incl. `run_code`); `code-execution-sandbox.md` / `custom-code.md` (imported `run_code` scripts stay sandboxed + disabled-until-enabled); `widgets-overlays.md` (`WidgetConfig` + widget assets); `sound-system.md` (`SoundClip`); `custom-events.md` (`CustomDataSource`, minus secrets); `gdpr-crypto.md` (strip secrets/PII on export); `platform-conventions.md` (`IDeploymentProfileService` for the marketplace URL, `IFieldCipher`); `scaling-qos.md` (`IRateLimiter`); locked schema `2026-06-16-database-schema.md` (Domain H — automation-content management). The **marketplace service** (hosted catalog + vetting + storage) is a separate NoMercy-hosted component; this spec defines the **bot's** local import/export + its marketplace **client**, and the marketplace **API contract** the client depends on.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>` / `PaginatedResponse<T>`; `[ApiVersion("1.0")]`; UUIDv7 `Guid` PKs; `BroadcasterId Guid` tenant scope; soft-delete filter; Newtonsoft.Json; ZIP via `System.IO.Compression` (no new dep).

> **Why.** Sharing setups is Streamer.bot's biggest network effect. The owner's decision: a **NoMercy-hosted marketplace** where creators publish features the community installs, **security-vetted** before listing — and the portable artifact is a **ZIP file following a standard schema per export type**. Crucially, ZIP import/export works **standalone** (paste/share a ZIP anywhere; self-host installs it with **zero NoMercy infra**), so the hosted marketplace is the curated, vetted discovery layer on top — consistent with the "direct-connect, no central broker" principle. The bot is always a *client* of the marketplace (browse/install/publish); the marketplace service runs separately on NoMercy infra.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Portable artifact = a ZIP with a standard schema per type.** A bundle ZIP = `/manifest.json` (`BundleManifest`: schemaVersion, metadata, author, license, `items[]`, `dependencies[]`) + per-type entries (`/pipelines/*.json`, `/commands/*.json`, `/widgets/<key>/*`, `/sounds/*` + meta, `/assets/*` (media asset metadata + payload), `/custom-data-sources/*.json`). Each exportable type has a **versioned export contract** (`PipelineExport`, `CommandExport`, `WidgetExport`, `SoundExport`, `AssetExport`, `CustomDataSourceExport`, plus the parity types in §8); validation = deserialize into the typed contract + validate (no JSON-Schema engine dep). A bundle may hold **many** items + their dependency graph (a "pack"). |
| D2 | **Secrets/PII stripped on export.** Exports carry **definitions/config + assets only** — never tokens, AEAD secrets, API keys, per-viewer data, or overlay/automation tokens. Secret-requiring fields (e.g. a `CustomDataSource` auth) export **empty**; the importer fills them. Enforced in the export mappers (allowlist of exportable fields), not by scrubbing afterward. |
| D3 | **Local import/export needs zero infra.** `Export` produces a ZIP download; `Import` validates + installs a ZIP upload. Both work fully offline (share ZIPs over Discord/gist/anywhere). The marketplace is **optional** on top. |
| D4 | **Imported code is sandboxed + disabled-until-enabled.** Any `run_code` action in an imported pipeline lands in the `code-execution-sandbox.md` runtime AND **disabled**, requiring an explicit owner enable before it can run. Imported pipelines with destructive actions (ban/timeout/etc.) are bound by the **importer's own runtime roles** (no privilege is imported). Import surfaces a **capability summary** (what the bundle's pipelines can do) before install. |
| D5 | **Hosted marketplace, security-vetted.** Publishing pushes a bundle to the marketplace service, which enters a **security-review queue** (automated scan — flags `run_code`, `http_request`/`send_webhook` egress, destructive actions, widget code, and verifies no secrets — plus human approval for risky content); only **approved** bundles are listed. The bot client sees submission status (`pending`/`approved`/`rejected` + reason). Vetting + catalog + storage run on NoMercy infra (separate service); the bot only calls its API. |
| D6 | **Installs are tracked for update/uninstall.** `InstalledBundle` (H.11) records what was installed (source, version, the created entity ids), so a bundle can be **updated** (re-import a newer version) or **uninstalled** (remove its entities). Conflict policy on import: `rename` (default) \| `overwrite` \| `skip`. |
| D7 | **Marketplace URL is configurable, default = the NoMercy public marketplace.** Self-host points at it opt-in (direct-connect, like any backend URL); browse/install is free, publishing requires a signed-in account on the marketplace. Schema delta **H.11 `InstalledBundle`** only (the catalog lives in the separate marketplace service). |

---

## 1. Entities

Domain H. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`InstalledBundle`** | **H.11 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Name string(150)`; `Source string(20)` **[VC:enum]** (`local`\|`marketplace`); `MarketplaceItemId string(64)?` (null for local ZIPs); `Version string(40)`; `Author string(100)?`; `License string(40)?`; `ManifestJson text` **[VC:JSON]** (the `BundleManifest`); `InstalledEntityIdsJson text` **[VC:JSON]** (`{ type → Guid[] }` — for update/uninstall); `InstalledByUserId Guid` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Source, MarketplaceItemId)` (one install per marketplace item; local installs use `Id`). |

The marketplace **catalog/listings/reviews** are **not** in the bot schema — they live in the separate marketplace service.

---

## 2. Domain events

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record BundleInstalledEvent : DomainEventBase
{
    public required Guid InstalledBundleId { get; init; }
    public required string Name { get; init; }
    public required string Source { get; init; }   // local | marketplace
    public required IReadOnlyList<string> Capabilities { get; init; } // capability summary (D4)
}
```

(Uninstall is ordinary CRUD; publish status is polled from the marketplace, not journaled here.)

---

## 3. Service interfaces

Namespace `NomNomzBot.Application.Marketplace`. `Task<Result<T>>`. Impl in `NomNomzBot.Infrastructure/Marketplace/`.

```csharp
public interface IBundleExportService
{
    // Export the requested entities → a ZIP (manifest + per-type entries + assets), secrets stripped (D2).
    Task<Result<Stream>> ExportAsync(Guid broadcasterId, ExportRequest request, CancellationToken ct = default);
}

public interface IBundleImportService
{
    // Parse + validate a ZIP without installing: returns the manifest, the capability summary, and any issues.
    Task<Result<BundleInspection>> InspectAsync(Guid broadcasterId, Stream zip, CancellationToken ct = default);
    // Install: creates the entities (run_code disabled per D4), records an InstalledBundle, emits BundleInstalledEvent.
    Task<Result<InstalledBundleDto>> ImportAsync(Guid broadcasterId, Guid actorUserId, Stream zip, ImportConflictPolicy policy, CancellationToken ct = default);

    Task<Result<IReadOnlyList<InstalledBundleDto>>> ListInstalledAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> UninstallAsync(Guid broadcasterId, Guid installedBundleId, Guid actorUserId, CancellationToken ct = default);
    // Real, counted uninstall preview (S-CONSEQ): what the uninstall removes, per kind, by name (see §8 addendum).
    Task<Result<BlastRadiusDto>> GetUninstallBlastRadiusAsync(Guid broadcasterId, Guid installedBundleId, CancellationToken ct = default);
}

// Client of the separate, NoMercy-hosted marketplace service (browse/install/publish).
public interface IMarketplaceClient
{
    Task<Result<PagedList<MarketplaceItemDto>>> SearchAsync(MarketplaceQuery query, CancellationToken ct = default);
    Task<Result<MarketplaceItemDto>> GetItemAsync(string itemId, CancellationToken ct = default);
    Task<Result<Stream>> DownloadAsync(string itemId, CancellationToken ct = default);          // → the bundle ZIP (then ImportAsync)
    Task<Result<PublishSubmissionDto>> PublishAsync(Guid broadcasterId, Stream zip, PublishMetadata metadata, CancellationToken ct = default); // enters vetting
    Task<Result<PublishSubmissionDto>> GetSubmissionAsync(string submissionId, CancellationToken ct = default); // pending|approved|rejected
}

public sealed record ExportRequest(IReadOnlyList<ExportItemRef> Items, BundleMetadata Metadata);
public sealed record ExportItemRef(string Type, Guid Id);   // Type: pipeline|command|widget|sound|asset|custom_data_source (+ the §8 parity types)
public sealed record BundleInspection(BundleManifest Manifest, IReadOnlyList<string> Capabilities, IReadOnlyList<string> Issues);
public enum ImportConflictPolicy { Rename, Overwrite, Skip }
public sealed record InstalledBundleDto(Guid Id, string Name, string Source, string? MarketplaceItemId, string Version, DateTime InstalledAt);
public sealed record MarketplaceItemDto(string ItemId, string Name, string Author, string Version, string Summary, IReadOnlyList<string> Capabilities, double Rating, long Installs);
public sealed record PublishSubmissionDto(string SubmissionId, string Status, string? ReviewNote);
```

The **standard export contracts** (`PipelineExport`, `CommandExport`, `WidgetExport`, `SoundExport`, `CustomDataSourceExport`, `BundleManifest`) live in `NomNomzBot.Application/Contracts/Marketplace/`, each `SchemaVersion`-stamped; export maps entity→contract through an allowlist (D2), import maps contract→entity, resolving `dependencies[]` topologically.

---

## 4. The marketplace API contract (what `IMarketplaceClient` depends on)

The NoMercy-hosted marketplace service exposes (the bot is a client; full service build is separate scope): `GET /v1/items?q&type&page` (search approved listings) · `GET /v1/items/{id}` (detail) · `GET /v1/items/{id}/download` (the ZIP) · `POST /v1/publish` (multipart ZIP + metadata → a submission entering **vetting**) · `GET /v1/submissions/{id}` (status). Auth: the publisher's marketplace account token (the bot stores it vaulted per `gdpr-crypto.md`); browse/download are public. Vetting (automated scan + human approval, D5) is internal to the service.

---

## 5. REST surface

Controller `BundlesController`, `[Route("api/v{version:apiVersion}/channels/{channelId}/bundles")]`, and `MarketplaceController`, `[Route("api/v{version:apiVersion}/channels/{channelId}/marketplace")]` (AS-BUILT: channel-routed like every management controller — the explicit-target tenant convention). `[Authorize]`; Gate-2 keys. Paths below are relative to `/api/v1/channels/{channelId}`.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| POST | `/bundles/export` | `ExportRequest` | ZIP (`application/zip`) | management / Editor · `bundles:export` |
| POST | `/bundles/inspect` | multipart ZIP (`file`) | `StatusResponseDto<BundleInspection>` | management / Editor · `bundles:import` |
| POST | `/bundles/import` | multipart ZIP (`file`) + `?policy=` (default `Rename`) | `StatusResponseDto<InstalledBundleDto>` | management / Editor · `bundles:import` |
| GET | `/bundles/installed` | — | `StatusResponseDto<IReadOnlyList<InstalledBundleDto>>` | management / Moderator · `bundles:read` |
| GET | `/bundles/installed/{id}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Moderator · `bundles:read` |
| DELETE | `/bundles/installed/{id}` | — | `StatusResponseDto<bool>` | management / Editor · `bundles:import` |
| GET | `/marketplace/items` | `PageRequestDto` + `type`, `tags` | `PaginatedResponse<MarketplaceItemDto>` | management / Moderator · `bundles:read` |
| GET | `/marketplace/items/{itemId}` | — | `StatusResponseDto<MarketplaceItemDto>` | management / Moderator · `bundles:read` |
| POST | `/marketplace/items/{itemId}/install` | `{ policy }` | `StatusResponseDto<InstalledBundleDto>` | management / Editor · `bundles:import` |
| POST | `/marketplace/publish` | multipart ZIP + `MarketplacePublishForm` | `StatusResponseDto<PublishSubmissionDto>` | management / Broadcaster · `bundles:publish` |
| GET | `/marketplace/submissions/{submissionId}` | — | `StatusResponseDto<PublishSubmissionDto>` | management / Broadcaster · `bundles:publish` |
| GET | `/marketplace/publisher-token` | — | `StatusResponseDto<MarketplacePublisherStatusDto>` (`HasToken`; the token is never readable) | management / Broadcaster · `bundles:publish` |
| PUT | `/marketplace/publisher-token` | `{ token }` | `StatusResponse` (no payload) | management / Broadcaster · `bundles:publish` |
| DELETE | `/marketplace/publisher-token` | — | `StatusResponse` (no payload; idempotent) | management / Broadcaster · `bundles:publish` |

Seed in `roles-permissions.md`: **`bundles:read`** (Moderator 10, `Low`), **`bundles:export`** + **`bundles:import`** (Editor 30, `Low` — imported code is sandboxed+disabled, destructive actions bound by the importer's runtime roles, D4), **`bundles:publish`** (Broadcaster 40, `Low`).

---

## 6. DI & testing

`NomNomzBot.Infrastructure/Marketplace/DependencyInjection.cs` (`AddMarketplace()`): `IBundleExportService`→`BundleExportService` (Scoped); `IBundleImportService`→`BundleImportService` (Scoped); `IMarketplaceClient`→`HttpMarketplaceClient` (Scoped, base URL from `IDeploymentProfileService.Current`/config, default = the NoMercy public marketplace); `InstalledBundleRepository` (Scoped). Import resolves dependencies topologically, creates entities via the owning services (so each entity's own validation runs), and registers `run_code` scripts disabled (D4). Rate-limited via `IRateLimiter` (import/publish buckets).

**Tests (prove behavior):** export of a pipeline that references a sub-pipeline + a widget produces a ZIP whose `manifest.json` lists all three with the dependency edges, and the exported JSON contains **no** secret/token field (a connection's auth exports empty); round-trip (export→import into a clean channel) recreates the entities with equivalent config and a fresh id set; importing a bundle whose pipeline has a `run_code` action installs it **disabled** and the `BundleInspection.Capabilities` lists "executes custom code"; conflict policy `skip` leaves an existing same-named command untouched while `overwrite` replaces it; uninstall removes exactly the `InstalledEntityIds` and the `InstalledBundle` row; a malformed/oversized ZIP or an unknown `schemaVersion` is rejected by `InspectAsync` with issues and **nothing is created**; `IMarketplaceClient.PublishAsync` returns a `pending` submission and `GetSubmissionAsync` reflects approval/rejection; install-from-marketplace downloads the ZIP and runs the same import path (dedup via the `(BroadcasterId, Source, MarketplaceItemId)` unique key on re-install → update, not duplicate).

---

## 7. Decisions (resolved)

ZIP bundles with a versioned per-type export contract (D1); secrets/PII stripped on export via field allowlist (D2); local import/export works zero-infra (D3); imported code sandboxed + disabled-until-enabled, no privilege imported, capability summary shown (D4); hosted marketplace with security vetting, bot is a client (D5); installs tracked for update/uninstall + conflict policy (D6); configurable marketplace URL defaulting to the NoMercy public marketplace, schema delta **H.11 `InstalledBundle`** only — catalog lives in the separate marketplace service (D7).

---

## 8. As-built notes (2026-07-17 — local bundle half shipped)

- **Routes are channel-routed:** `api/v1/channels/{channelId}/bundles/...` (the explicit-target tenant
  convention every management controller follows), not the bare `/bundles` shown in §5.
- **Command export allowlist = the `CreateCommandDto` surface** (name/tier/minPermissionLevel/
  templateResponse(s)/cooldowns/description/aliases + isEnabled + the `PipelineName` link).
  PrefixMode/MatchMode/CustomPrefix/UserCooldownSeconds are not portable yet — the module create API
  does not accept them.
- **Pipelines export the builder `GraphJsonCache` document** (the persisted authoring truth); the
  normalized `PipelineStep` rows are not separately exported.
- **A command's pipeline is auto-pulled into the bundle** with a `pipeline:<name>` dependency edge in
  the manifest.
- **Sound clips export their audio bytes** (sibling ZIP entry) and re-upload through
  `ISoundClipService.UploadAsync` on import so probing/validation re-run; bounded by the 20 MB
  bundle cap enforced at inspect AND import.
- **Rename policy semantics:** slug-typed names (command/sound/custom-data-source) suffix
  `-bundle`/`-bundle-N`; free-text names (pipeline/widget) suffix ` (bundle)`/` (bundle N)`; the base
  is trimmed to fit the column. Import is all-or-nothing — a mid-import failure rolls back everything
  created.
- **Capability summary** = a quoted-token scan of the graph JSON against a fixed action→capability
  catalog (`BundleConventions.ActionCapabilities`) + per-type flags (widgets, sounds, data sources).
- **DI is convention-bound** (`I<X>Service` scan); the spec's `AddMarketplace()` module,
  `InstalledBundleRepository`, and the import/publish rate-limit buckets are deferred to the
  marketplace-client slice. `bundles:publish` is already seeded (Broadcaster); its route ships with
  that slice.
- **`BundleInstalledEvent` is a sealed class** (the house domain-event style), not a record.

### §8 addendum — hosted-client slice (2026-07-17)

- `MarketplaceController` is channel-routed (`channels/{channelId}/marketplace/...`) like Bundles;
  routes: GET `items`, GET `items/{itemId}`, POST `items/{itemId}/install`, POST `publish`,
  GET `submissions/{submissionId}`, PUT/DELETE `publisher-token`.
- `GetSubmissionAsync` takes `broadcasterId` too (the status read needs the channel's publisher
  token); `MarketplaceItemDto` adds `Type` + `Tags` (the browse filters need them).
- **Publisher token custody = `IIntegrationTokenVault`** (provider `marketplace`, account sentinel
  `publisher`) — the designated provider-token seam over `ITokenProtector`; NO new table. Write-only
  PUT/DELETE + `hasToken` status; plaintext opens only for the outbound bearer.
- **Marketplace-install identity:** `IBundleImportService.ImportAsync` gained optional
  `marketplaceItemId`; non-null re-install deletes the previous version's entities through the shared
  uninstall path and REWRITES the same `InstalledBundle` row — the partial unique index never sees a
  duplicate (update, not pile-up).
- **Base URL** = the `Marketplace:Url` option (default `https://marketplace.nomnomz.bot`);
  `IDeploymentProfileService` exposes no marketplace field (spec §6 revised). Empty URL →
  `MARKETPLACE_UNAVAILABLE`, zero requests. Named clients: 10 s browse/status, 60 s
  download/publish; download/publish capped 20 MB; publish inspects the ZIP locally and refuses
  `BUNDLE_INVALID` before any byte leaves the box.
- **Wire API (defined here, versioned):** GET `/v1/items?q&type&tags&page&pageSize`,
  GET `/v1/items/{id}`, GET `/v1/items/{id}/download`, POST `/v1/publish` (multipart metadata+bundle,
  Bearer), GET `/v1/submissions/{id}` → `{submissionId, status pending|approved|rejected, reviewNote}`.
- **Rate buckets:** install 10/hour, publish 5/hour per channel via `IRateLimiterPartitionStore`;
  denial `RATE_LIMITED` + Retry-After.

### §8 addendum — parity item types (2026-07-19)

The bundle format grew six item types so a complete channel setup travels through the ONE generic
import surface: `event_response`, `reward`, `timer`, `chat_trigger`, `pick_list`, `code_script`
(constants on `BundleFormat`; export contracts `EventResponseExport` / `RewardExport` / `TimerExport`
/ `ChatTriggerExport` / `PickListExport` / `CodeScriptExport` (+ `CodeScriptManifestExport`) beside
the original five). Per-type folders: `event-responses/`, `rewards/`, `timers/`, `chat-triggers/`,
`pick-lists/`, `code-scripts/` (one JSON doc each; a code script's multi-file project rides INSIDE
its JSON as `files` + `manifest`). Mechanics:

- **Pipeline edges generalized.** `event_response`/`reward`/`timer`/`chat_trigger` (like `command`)
  carry `PipelineName` + a `pipeline:<name>` dependency edge; export auto-pulls the bound pipeline;
  inspect fails the bundle (`BUNDLE_INVALID`, before any write) when any edge doesn't resolve
  inside the bundle; import re-links BY NAME to the bundle's imported pipeline (fresh id).
- **`event_response` is keyed per EventType, not named** — import UPSERTS by event type through
  `IEventResponseService.UpsertAsync` regardless of conflict policy (a channel has at most one row
  per event; the lazy catalog seed restores the disabled default after uninstall/rollback).
- **`reward` never exports `TwitchRewardId`/`IsManageable`/`IsPlatform`** — import creates a LOCAL,
  bot-manageable definition via `IRewardService.CreateAsync` (which now persists the full request
  shape — Cost/Prompt/`Response` (new field)/`IsManageable=true`); Helix is never called, so a
  target with no Twitch connection imports fine and sync/recreate pushes later. Rename-on-collision
  keys on Title (free-text ` (bundle N)`).
- **Rename conventions:** free-text ` (bundle N)` for reward Title, timer Name, chat-trigger
  Pattern, code-script Name; slug `-bundle-N` for pick-list Name (a `{list.pick.<name>}` key).
- **`code_script` import** = `ICodeScriptService.CreateAsync` (entry file; validate-on-save
  recompiles on the importing instance) + `SaveProjectAsync` for multi-file projects, then ALWAYS
  `SetEnabledAsync(false)` (D4, the `run_code` convention). A rejected compile deletes the
  audit remnant and rolls the bundle back. Code scripts ride the tenant-ambient module — import
  refuses `TENANT_MISMATCH` before any write if the resolved tenant isn't the import target.
- **Capability summary extended:** per-type flags for the new types, `executes custom code` for any
  bundled script, and the script's `DeclaredCapabilities` keys mapped to plain language
  (`BundleConventions.ScriptCapability`, generic fallback for unknown keys) listed next to the
  pipeline-action entries.
- **Uninstall/rollback cover all six** through the owning module services; pipeline-bound types
  delete before pipelines. Runtime counters (`Timer.LastFiredAt`/`NextMessageIndex`) and per-viewer
  data never export (D2).

### §8 addendum — asset type, first-party bundles, uninstall blast radius (2026-09-30)

- **`asset` bundle item type** (`BundleFormat.AssetType`, `AssetExport`). A channel media asset
  (image/audio the overlays use) travels as `assets/<slug>.json` (metadata: `Name`, `DisplayName`,
  `MimeType`, `PayloadPath`) plus the binary payload as a sibling entry `assets/<slug><ext>`
  (`BundleConventions.AssetPayloadPath`). Export reads the bytes through `IChannelAssetStore`; import
  re-uploads through `IChannelAssetService.UploadAsync`, so content sniffing and both size caps run
  again on the importing instance (same rule as sounds). Conflict policy on the asset `Name`:
  `Skip` leaves the existing asset, `Overwrite` replaces it in place (the asset module's upload
  replaces by name), `Rename` takes a free slug (`-bundle-N`). The capability summary adds "adds media
  assets (images/audio for overlays)". Uninstall and rollback cover assets like every other type.
- **First-party bundles.** A first-party bundle is a portable bundle ZIP that ships in code
  (`Infrastructure/Marketplace/FirstPartyBundles/`) instead of being exported from a channel. It
  assembles the same ZIP shape by hand (manifest + per-type JSON entries) through `BundleConventions`,
  so `IBundleImportService.InspectAsync`/`ImportAsync` accept it with zero special casing. The first
  one is **`LuckyFeatherBundle`** (a channel-points chest-steal game built from `run_code` scripts,
  two pipelines and a Vue widget; scripts land disabled per D4); `BuildZipAsync()` returns the ZIP
  stream. Today it has no route or catalogue entry — it is built and installed through the import path
  in its tests; surfacing first-party bundles in the browse UI is not built.
- **`GET /bundles/installed/{id}/blast-radius`** — `IBundleImportService.GetUninstallBlastRadiusAsync`.
  The install ledger (`InstalledBundle.InstalledEntityIdsJson`) records every entity id the import
  created, and uninstall deletes exactly those, so the preview is an exhaustive per-kind count with
  the names of what goes (`BlastRadiusDto`). Gate `bundles:read`; fails when the installed bundle is
  not in this tenant. The uninstall route (`DELETE /bundles/installed/{id}`) is
  `[DestructiveAction(HasCountedBlastRadius = true)]`: the dashboard MUST call the blast-radius route
  and render it before the confirm can proceed (S-CONSEQ).

---

<!-- merged-from: design/2026-06-16-discord-notifications.md | last change 2026-09-30 -->

# Discord Notifications — Design (built except !pingdiscord (S-PINGDISCORD) and the go_offline/hype_train producers (S056))

Source: design dialogue 2026-06-16 (decisions via Q&A). Multi-tenant Discord go-live + event notifications.

## Triggers (all opt-in)
- **Go-live** (stream online) — the core. Plus **new clip / highlight**, **schedule / upcoming** reminders, **milestones** (follower/sub goals). Each opt-in per the fundamental.

## Multi-tenant, both-opt-in control
- Many streamers per Discord server (community/team servers). Each streamer = own notification config + role.
- **Both sides consent:** the **server admin** allows the streamer + configures (target Discord channel, ping role, message template); the **streamer** enables their channel for that server. Nothing fires unless both opted in — kills spam + abuse.

## Member opt-in (who gets pinged)
Members self-assign the per-streamer notify role, three ways:
1. **Manual Discord role** — grab it themselves.
2. **Command** — `!pingdiscord` (or similar) toggles the role.
3. **Bot button messages** — our Discord bot posts an interaction message with buttons; clicking toggles the role (cleanest UX).

Role-per-streamer so members pick exactly which streamers they want pings for.

## Mechanics
- Our Discord bot (per server) manages roles + posts notifications. Go-live is driven by the Twitch EventSub `stream.online` event → bot posts to the configured channel, pinging the role.
- **Dedupe:** one notification per go-live (no double-posting on stream flaps).

## Personal live-notification DMs (decided 2026-07-17)
- **A notify role can additionally deliver by direct message** — `DiscordNotificationRole.DmEnabled` (bool, default false, operator-controlled per role). Channel announce and DMs are independent outputs of the same dispatch: a config whose `PingRoleId` role has `DmEnabled` fans out DMs to that role's opted-in members after the channel post.
- **Recipients** = the role's `DiscordMemberOptIn` rows with `OptedOutAt == null`. Opt-in stays exactly the existing three-way design (manual role / button / API); opting out stops DMs immediately.
- **Delivery:** the dispatcher opens (or reuses) the member's DM channel — `POST /users/@me/channels` with `recipient_id` — caching the returned channel id on `DiscordMemberOptIn.DmChannelId` (string, null until first DM) so repeat go-lives skip the open call. The DM body is the same rendered template + embed as the channel post.
- **Idempotence + audit:** each DM is its own append-only `DiscordNotificationDispatch` row with `DedupeKey = "{baseDedupeKey}:dm:{discordMemberId}"` — the existing unique `(NotificationConfigId, DedupeKey)` index makes re-dispatch a no-op per member, and the dispatch log shows every DM.
- **Failure posture:** per-member best-effort, sequential fan-out — a member with DMs closed (Discord 50007) is logged and skipped, never fails the dispatch or the other members.
- **Chat-command opt-in (`!pingdiscord`) — decided: identity-link-gated.** It resolves the chatter's linked Discord identity (`UserIdentity`, provider=`discord`) and calls the existing opt-in; a viewer without a linked Discord identity gets a reply pointing at the link flow. It is tracked as S-PINGDISCORD in SHORTCOMINGS-EXECUTION-PLAN.md — this section records the decision so the fork is closed.

---
