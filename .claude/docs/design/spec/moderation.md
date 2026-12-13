# Moderation — Interface Specification (implementable)

**Subsystem area:** bans, timeouts, automod settings, moderation action log, network-nuke batch + reversal, shared bans, viewer reports.

**Status:** the locked-schema **target** spec; the subsystem is **partly built** and the code departs from it in several places (below). Namespace is `NomNomzBot.*` in every `.cs` file; folders/products are `NomNomzBot.*`.

> **Implementation status (2026-09-30).** The moderation module is live in `server/src/NomNomzBot.{Domain,Application,Infrastructure}/Moderation/` (module-first — every path in this spec is under those folders, not the layer-first `Entities/Moderation`, `Services/Moderation`, `DTOs/Moderation` folders the original text used). Built and serving: ban/timeout/unban/warn/clear-chat, moderator roster, Twitch-relayed shield mode / blocked terms / unban requests / suspicious users, the automod queue, chat filters, the escalation ladder, viewer reports, user notes and history, network nuke, shared bans (both legs), the J.4/J.5 projections, spam defence and trust-and-safety review. Differences that matter are called out in place with **Built today** / **As built** notes. Sections for what is not yet built stay the target; the **Built today** / **As built** notes record the truth. Tracker ids used below: **S-VIEWER-RESTRICTION-D1**, **S-CHATFILTER-HOLD**, **S-MOD-PIPELINE-ACTIONS**.

**Grounding:**
- Locked schema — Domain J (Moderation), tables J.1–J.11; cross-cut O.8 `ModerationAuditLog`. `.claude/docs/design/2026-06-16-database-schema.md`.
- Stack — `.claude/docs/design/2026-06-16-stack-and-dependencies.md` (EF Core 10, hand-rolled Helix, `Microsoft.Extensions.Http.Resilience`, profile adapters).
- Decisions — `.claude/docs/design/2026-06-16-decisions-resolved.md` (binding here: federation is feature-gated; the profile-adapter posture is the design).

### Binding conventions applied here
- .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable` enabled; async all the way (no `.Result`/`.Wait`).
- `Result<T>` (`NomNomzBot.Application.Common.Models`) over exceptions/null. `Result` for void-success.
- Repository + `IUnitOfWork` (`NomNomzBot.Application.Contracts.Persistence`) — no raw `DbContext` in services/controllers.
- DI via typed interfaces; **no MediatR, no Roslyn**.
- Responses: `StatusResponseDto<T>` / `PaginatedResponse<T>`. Controllers `[ApiVersion("1.0")] [Route("api/v{version:apiVersion}/...")]`.
- App JSON: Newtonsoft.Json for `[VC:JSON]` EF converters (per schema §1.4). Inbound request DTOs ride the host's System.Text.Json (existing controller convention) — converters are an EF persistence concern only.
- Surrogate PKs = `Guid` via `Guid.CreateVersion7()`; append-only journals use `bigint` identity (J.1, J.2, J.3, J.4, J.5, J.8, O.8 are `bigint PK`; J.2a, J.7, J.8a, J.9, J.9a, J.10, J.11, J.12 are `guid PK`).
- Twitch ids are indexed attribute columns, never keys. Tenant key `BroadcasterId` is `Guid` (FK→`Channels.Id`).
- Soft-delete (`IsDeleted`/`DeletedAt`) global filter on `[soft-delete]` tables; append-only tables carry `CreatedAt` only.

> **Pre-existing-code reconciliation (binding for the owner).** The live `IModerationService`, `ModerationDtos`, `ModerationController` use `string broadcasterId`/`string channelId`, `int ruleId`, and a free-form `Configuration` key/value bag (`shield.mode`, `blocked-terms`). This spec is the **locked-schema rebuild target**: `BroadcasterId` widens `string`→`Guid` (schema §1.1, owner decision #1), rule ids become the first-class `ChatFilters.Id (bigint)` / `AutoModConfigs.Id (guid)`, and the `Configuration`-bag automod/shield/blocked-terms storage is replaced by `AutoModConfigs` (J.7) + `ChatFilters` (J.6). **Extend the existing `IModerationService`** (same file, same name) to the surface below — do not create a parallel `IModerationServiceV2`. New capabilities (queue, nuke, shared-bans, reports, notes, filters, trust) land as **sibling interfaces** in the same `NomNomzBot.Application.Services.Moderation` namespace, each one responsibility.

---

## 1. Entities (locked-schema, this subsystem owns)

All defined in `.claude/docs/design/2026-06-16-database-schema.md` Domain J (+ O.8). Listed here by name + the key fields a coder needs; **do not redefine columns** — the schema is authoritative. EF entity classes live in `NomNomzBot.Domain/Moderation/Entities/` (namespace `NomNomzBot.Domain.Moderation.Entities`); configs in `NomNomzBot.Infrastructure/Moderation/Persistence/`.

| # | Entity | PK | Kind | Key fields (from schema) |
|---|--------|----|------|--------------------------|
| J.1 | `ModerationQueueItem` | `Id bigint` | `[soft-delete]` | `BroadcasterId guid`; `Source {automod\|viewer_report\|bot_flag}`; `Status {pending\|approved\|denied\|actioned\|expired}`; `TargetUserId guid`; `TargetTwitchUserId string(50)` **[PII-hash]**; `TargetUsernameSnapshot` **[PII-scrub]**; `ChatMessageId bigint?`; `MessageContentSnapshot text?` **[PII-scrub]**; `ReportedByUserId guid?`; `Reason string(500)?`; `AutoModCategory string(50)?`; `ResolvedByUserId guid?`; `ResolvedAt?`; `ResolutionAction string(20)?`; `ExpiresAt?`. |
| J.2 | `ModerationAction` | `Id bigint` | `[APPEND-ONLY]` | `BroadcasterId guid`; `ActionType {ban\|unban\|timeout\|untimeout\|delete_message\|warn\|nuke}`; `TargetUserId guid` (the one human, `Users.Id`); `TargetProvider string(20)` [VC:enum `Platform`] + `TargetProviderUserId string(100)` **[PII-hash]** (the platform identity this leg executed against — one row per platform leg of a fan-out; replaces `TargetTwitchUserId`); `TargetUsernameSnapshot` **[PII-scrub]**; `ActorUserId guid`; `ActorKind {human\|bot\|automod}`; `Reason string(500)?` **[PII-scrub]**; `DurationSeconds int?`; `ChatMessageId bigint?`; `QueueItemId bigint?`; `IsReverted bool`; `RevertedByActionId bigint?`; `Origin {local\|shared_chat\|network_nuke\|federation}`; `OriginChannelId guid?`; `NetworkNukeBatchId guid?`; `TwitchActionId string(100)?`. |

> **Origin provenance:** inbound federated shared bans from another NomNomzBot instance persist `Origin=federation`; Twitch native shared-chat bans persist `Origin=shared_chat`.
| J.2a | `NetworkNukeBatch` | `Id guid` | `[soft-delete]` | `OriginBroadcasterId guid`; `InitiatedByUserId guid?`; `MatchTerm string(500)?` **[PII-scrub]**; `TargetUserId guid?`; `TargetTwitchUserId string(50)?` **[PII-hash]**; `ChannelCount int`; `Status {active\|reverted\|partial}`; `RevertedByUserId guid?`; `RevertedAt?`. |
| J.3 | `UserNote` | `Id bigint` | `[soft-delete]` | `BroadcasterId guid`; `SubjectUserId guid`; `SubjectTwitchUserId` **[PII-hash]**; `AuthorUserId guid?`; `Content string(2000)` **[PII-scrub]**; `Pinned bool`. |
| J.4 | `UserModerationHistory` | `Id bigint` | projection (rebuildable) | `BroadcasterId guid`; `SubjectUserId guid`; `SubjectTwitchUserId` **[PII-hash]**; `TimeoutCount int`; `BanCount int`; `WarningCount int`; `MessagesDeletedCount int`; `LastActionAt?`; `LastActionType string(20)?`; `FirstSeenAt?`. |
| J.5 | `UserTrustScore` | `Id bigint` | projection (rebuildable) | `BroadcasterId guid`; `SubjectUserId guid`; `SubjectTwitchUserId` **[PII-hash]**; `TrustScore decimal(8,4)`; `HeatScore decimal(8,4)`; `LastHeatEventAt?`; `ComputedAt`. **Unique** `(BroadcasterId, SubjectUserId)`. |
| J.6 | `ChatFilter` | `Id bigint` | `[soft-delete]` | `BroadcasterId guid`; `FilterType {regex\|blocklist\|link_policy}`; `Name string(100)`; `Pattern string(2000)?`; `Terms text?` **[VC:JSON]** `List<string>`; `LinkPolicyJson text?` **[VC:JSON]**; `Action {delete\|timeout\|hold\|flag}`; `TimeoutSeconds int?`; `ExemptMinRoleLevel int`; `IsEnabled bool`; `IsCaseSensitive bool`; `MatchCount bigint`. |
| J.7 | `AutoModConfig` | `Id guid` | mutable | `BroadcasterId guid` **Unique**; `IsEnabled bool`; `OverallLevel int`; `CategoryLevelsJson text` **[VC:JSON]** `Dictionary<string,int>`; `HeldMessageTimeoutSeconds int`; `BlockHyperlinks bool`; `RequireVerifiedAccount bool`; `RequireVerifiedEmail bool`; `AutoTimeoutOnHeat bool`; `HeatTimeoutThreshold decimal(8,4)?`; `BlockedTermsSyncedAt?`. |
| J.8 | `ViewerReport` | `Id bigint` | `[soft-delete]` | `BroadcasterId guid`; `QueueItemId bigint?`; `ReportedUserId guid`; `ReportedTwitchUserId` **[PII-hash]**; `ReporterUserId guid?`; `Reason string(500)` **[PII-scrub]**; `Status {open\|triaged\|dismissed\|escalated}`. |
| J.8a | `ViewerReportEvidence` | `Id guid` | join | `BroadcasterId guid`; `ViewerReportId bigint`; `ChatMessageId bigint`. **Unique** `(ViewerReportId, ChatMessageId)`. |
| J.9 | `SharedBanSettings` | `Id guid` | mutable | `BroadcasterId guid` **Unique**; `AcceptSharedChatBans bool`; `ShareOutgoingBans bool`. |
| J.9a | `SharedBanTrustedChannel` | `Id guid` | join | `BroadcasterId guid` (trusting); `TrustedChannelId guid`; `AddedByUserId guid?`. **Unique** `(BroadcasterId, TrustedChannelId)`. |
| J.10 | `ModerationEscalationPolicy` | `Id guid` | `[soft-delete]` | `BroadcasterId guid` **Unique**; `IsEnabled bool`; `LadderJson text` **[VC:JSON]** `List<EscalationLadderStep>`; `OffenseWindowHours int` (default 168); `CountAutoModViolations bool` (default false); `ConfigSchemaVersion int`. |
| J.11 | `ModerationEscalationState` | `Id guid` | mutable | `BroadcasterId guid`; `SubjectUserId guid`; `SubjectTwitchUserId` **[PII-hash]**; `OffenseCount int`; `WindowStartedAt`; `LastOffenseAt`. **Unique** `(BroadcasterId, SubjectUserId)`. |
| J.12 | `ChannelViewerRestriction` (renamed from `ChannelModerationStanding`) | `Id guid` | mutable | `BroadcasterId guid`; `UserId guid` FK→`Users.Id` (the one human — every linked `UserIdentity` on every platform connection of the channel inherits it); `Restriction {muted\|shadowbanned\|blacklisted}` — an **absent row means normal** (there is no stored "none"); `Reason string(500)?`; `CreatedByUserId guid?` (acting operator). **Unique** `(BroadcasterId, UserId)`; **Index** `(BroadcasterId, Restriction)`. |
| O.8 | `ModerationAuditLog` | `Id bigint` | `[APPEND-ONLY]` | `BroadcasterId guid?`; `ModerationActionId bigint?`; `ActorUserId guid?`; `ActorIamPrincipalId guid?` (staff cross-tenant); `EventType {action_taken\|action_reverted\|queue_resolved\|cross_tenant_access}`; `Justification string(500)?`; `MetadataJson text?` **[VC:JSON]**. |

> **Built today:** `ChannelModerationStanding` (`NomNomzBot.Domain/Moderation/Entities/ChannelModerationStanding.cs`) — one row per **platform identity**, unique on `(BroadcasterId, Provider, UserId)` where `UserId` is that platform's **raw user-id string** (max 64), with `Standing` (`muted`|`shadowbanned`|`blacklisted`), `Reason`, `CreatedByUserId`, `CreatedAt`/`UpdatedAt`; written by `IModerationService.SetModerationStandingAsync` / `ClearModerationStandingAsync` (string channel id, `operatorUserId`, `targetUserId`, `provider`), surfaced as `ModerationStandingDto` / `SetModerationStandingRequest`, routes `POST|DELETE /channels/{channelId}/moderation/users/{userId}/standing`, action key `moderation:suspicioususer:write` (LeadModerator). The one-row-per-human `ChannelViewerRestriction` keyed on `Users.Id` described in this spec (the **D1 target**) is **not built**; migrating the code to it is tracked as **S-VIEWER-RESTRICTION-D1**.

> **J.12 axis note.** `ChannelViewerRestriction` (renamed from `ChannelModerationStanding` — "standing" is reserved for the positive `CommunityStanding` ladder; this is the **negative, bot-side restriction** axis) is deliberately distinct from `ChannelCommunityStanding` (positive, badge-sourced, overwritten by chat tags) and from platform-native ban/timeout (which stay API-enforced and are **not** mirrored here). It keys on **`Users.Id`** — one human (`PRODUCT-ALIGNMENT.md` D1): the restriction applies to every `UserIdentity` the human has linked, on every platform connection of the channel; the enforcement seams (§9.3) resolve the inbound platform identity to `Users.Id` via `IUserIdentityService.ResolveUserAsync` and look the restriction up by that key. Rows carry `CreatedAt`/`UpdatedAt`; clearing a restriction **deletes the row** (no soft-delete — absence is the "normal" state). In the schema doc it sits beside its per-user Domain-J siblings (J.3–J.5). Platform-native moderation (`IModerationService` ban/timeout/unban/delete/warn) is likewise keyed on `Users.Id` and **fans out to every linked identity on every platform connection of the channel** — one ban = banned everywhere on that channel, one `ModerationAction` row per platform leg (`TargetProvider`, `TargetProviderUserId`).

**Cross-subsystem references (owned elsewhere — referenced, not redefined):** `Channels` (A.2, tenant root), `Users` (A.1), `ChatMessages` (Content domain), `ChannelMemberships` (B.1, management ladder — gate source), `ActionDefinitions` (B.3, floor/permit catalog), `ChannelFederationOptIns` (D.3, cross-instance shared-ban leg), `FederationPeers` (D.1).

---

## 2. Domain events

Namespace `NomNomzBot.Domain.Moderation.Events`. **Events are `sealed class`es deriving the canonical `DomainEventBase`** (as built: `required … { get; init; }` properties constructed with object initializers — the positional-`record` listing below is a compact way to state each event's fields, not the source shape) (`platform-conventions.md` §2.0 — provides `Guid EventId` (UUIDv7), `Guid BroadcasterId`, `DateTimeOffset OccurredAt`, and implements `IDomainEvent`). Events **inherit** `EventId` / `BroadcasterId` / `OccurredAt` from the base and **must NOT redeclare them** — they add only their own payload fields, and the publishing service sets the inherited `BroadcasterId` to the owning channel (never `Guid.Empty` — every moderation event is tenant-scoped). The base is required because both `IEventHandler<in TEvent>` and `IEventBus.PublishAsync<TEvent>`/`PublishFireAndForget<TEvent>` are constrained `where TEvent : class, IDomainEvent`, so the §3 services and §7 handlers can only carry events that implement it. (The record `DomainEvent` — used by `IHasDomainEvents` aggregate collections — does **not** implement `IDomainEvent` and is a different type; do not derive it here.) The records below are the canonical surrogate-`Guid` persistence/audit events; the SignalR dashboard fan-out subscribes to these same records (no legacy `UserBannedEvent`/`UserTimedOutEvent`/`UserUnbannedEvent` parallel set).

> Tenant key on every new event is the **inherited** `Guid BroadcasterId` (matches widened `ITenantScoped`) — set by the publisher, never redeclared in the record header. An event that references a *different* channel (shared-ban / network-nuke origin) carries that explicitly as `OriginBroadcasterId`, distinct from the inherited tenant key. Twitch ids ride alongside as `string` where a handler needs them for Helix.

**As built — the real event set** (`NomNomzBot.Domain/Moderation/Events/*.cs` plus `Chat/Events/ChatModerationEvents.cs`). Every one is a `sealed class` deriving `DomainEventBase` (`UserBannedEvent` / `UserTimedOutEvent` also implement `IProviderScopedEvent`); the moderator/target ids on the Twitch-relayed events are **strings** (platform ids), not `Guid`s.

| Event | Fields (beyond the inherited `EventId` / `BroadcasterId` / `OccurredAt`) |
|---|---|
| `ModerationActionTakenEvent` | `string ChannelId`, `string ModeratorId`, `string TargetUserId`, `string ActionType`, `string? Reason` |
| `UserBannedEvent` | `string Provider`, `TargetUserId`, `TargetDisplayName`, `ModeratorUserId`, `ModeratorDisplayName?`, `Reason?` |
| `UserTimedOutEvent` | as `UserBannedEvent` plus `int DurationSeconds` |
| `UserUnbannedEvent` | `TargetUserId`, `TargetDisplayName?`, `ModeratorUserId`, `ModeratorDisplayName?` |
| `ChatUserMessagesClearedEvent` | `TargetUserId`, `TargetUserDisplayName`, `TargetUserLogin` |
| `NetworkNukeExecutedEvent` | `Guid BatchId`, `Guid OriginBroadcasterId`, `Guid InitiatedByUserId`, `string TargetTwitchUserId`, `int ChannelCount` |
| `SharedChatBanIssuedEvent` | `string SharedChatSessionId`, `Guid OriginChannelId`, `string TargetTwitchUserId`, `string? TargetDisplayName`, `string? Reason` |
| `UserHeatThresholdCrossedEvent` | `Guid SubjectUserId`, `string SubjectTwitchUserId`, `decimal HeatScore`, `int Threshold` |
| `AutoModMessageHeldEvent` / `AutoModMessageUpdatedEvent` | EventSub-relayed held-message facts (message, user, category/level, or moderator + status) |
| `AutoModSettingsUpdatedEvent` / `AutoModTermsUpdatedEvent` | EventSub-relayed automod level / blocked-term changes |
| `ShieldModeBeganEvent` / `ShieldModeEndedEvent` | moderator id + name, `StartedAt` / `EndedAt` |
| `WarningSentEvent` / `WarningAcknowledgedEvent` | user, moderator, `Reason?`, `ChatRulesCited` |
| `UnbanRequestCreatedEvent` / `UnbanRequestResolvedEvent` | request id, user, text; resolved adds moderator + `Status` + `ResolutionText` |
| `SuspiciousUserMessageEvent` / `SuspiciousUserUpdatedEvent` | user, `LowTrustStatus`, message or moderator |
| `ModeratorAddedEvent` / `ModeratorRemovedEvent` / `VipAddedEvent` / `VipRemovedEvent` | `UserId`, `UserDisplayName`, `UserLogin` |
| `ChatSettingsUpdatedEvent` (in `Chat/Events/`, built; the design record below is superseded) | slow, follower, subscriber, emote, unique-chat and non-moderator delay settings |

**Not built** from the catalogue below: `ModerationActionAppliedEvent`, `ModerationActionRevertedEvent`, `ModerationQueueItemEnqueuedEvent`, `ModerationQueueItemResolvedEvent`, `NetworkNukeRevertedEvent`, `ViewerReportFiledEvent`, `ShieldModeUpdatedEvent` (built as the Began/Ended pair), `ChatAnnouncementSentEvent`, `ChannelVipChangedEvent` (built as Added/Removed), `ChannelModeratorRemovedEvent` (built as `ModeratorRemovedEvent`), `UserBlockListChangedEvent`, `SuspiciousUserTreatmentUpdatedEvent` (built as `SuspiciousUserUpdatedEvent`). The action facts the projection and dashboard consume are the Twitch-relayed events above; the `moderation_action` provenance is a `Record` row, not a J.2 table.

The record shapes of the unbuilt events were dropped from this spec: nothing implements them (no hit in `server/src`), and the built events above carry the facts.

**New enums** (namespace `NomNomzBot.Domain.Moderation.Enums`, each `[VC:enum]` ↔ schema text). **As built** only five enums exist there — `ModerationActionType { Timeout, Ban, Delete, Warn }` (**not yet extended** to the full set below), `ModerationQueueSource`, `ModerationQueueStatus`, `ChatFilterType`, and `ChatFilterAction { Delete, Timeout, Hold, Flag, Escalate }` — and the rest are plain string columns on their entities (report status, nuke status, unban-request status, suspicious-user treatment). The `ModerationActionType` extension (do not create a second enum) to the full schema set is the target:

```csharp
namespace NomNomzBot.Domain.Moderation.Enums;

public enum ModerationActionType { Ban, Unban, Timeout, Untimeout, DeleteMessage, Warn, Nuke }
public enum ModerationActorKind { Human, Bot, AutoMod }
public enum ModerationActionOrigin { Local, SharedChat, NetworkNuke, Federation }
public enum ModerationQueueSource { AutoMod, ViewerReport, BotFlag }
public enum ModerationQueueStatus { Pending, Approved, Denied, Actioned, Expired }
public enum ChatFilterType { Regex, Blocklist, LinkPolicy }
public enum ChatFilterAction { Delete, Timeout, Hold, Flag, Escalate }
public enum ViewerReportStatus { Open, Triaged, Dismissed, Escalated }
public enum NetworkNukeStatus { Active, Reverted, Partial }
public enum UnbanRequestStatus { Pending, Approved, Denied, Acknowledged, Canceled }
public enum SuspiciousUserTreatment { NoTreatment, ActiveMonitoring, Restricted }
```

> **Helix token mapping.** `UnbanRequestStatus` maps to Twitch's `pending|approved|denied|acknowledged|canceled` and `SuspiciousUserTreatment` to `none|active_monitoring|restricted`; the `[VC:enum]` converters carry the explicit name maps (same pattern as `ModerationActionType`). These two enums back **Helix-relayed** state — moderation persists no row for them (Twitch is the system of record; see §3.9/§3.10).

> **Migration note for `ModerationActionType`:** the old members `{Timeout, Ban, Delete, Warn}` map to `{Timeout, Ban, DeleteMessage, Warn}`. The `[VC:enum]` converter serializes to the schema's snake/text tokens (`delete_message`, etc.), not the C# member name — supply an explicit name map in the converter.

> **Enforced.** `ChatFilterExecutionHandler.EnforceAsync` runs `Hold` (deletes, then queues for review) and `Flag` (queues only; Twitch-keyed). Everything below is the behaviour.
>
> **`ChatFilterAction.Hold` — reachable only where a hold actually exists.** We are not the chat
> host: Twitch, YouTube, Kick and X publish a message the instant it is sent, so a filter we
> evaluate cannot stop one appearing (`spam-defense.md` SD12). `Hold` is therefore valid only for
> (a) Twitch's **own** AutoMod queue, where Twitch held the message and we approve/deny it via
> `ManageHeldAutoModMessageAsync`, and (b) surfaces **we** publish — overlays, TTS, song requests,
> bot output. A channel-authored filter on platform chat that sets `Action=Hold` **degrades to
> `Delete` plus a review-queue entry**, and the editor says so rather than implying interception
> we do not have.

> **`ChatFilterAction.Escalate`:** a `ChatFilter` (J.6) with `Action=Escalate` does **not** apply a fixed action — it defers to the per-channel escalation ladder, which decides warn/timeout/ban by the subject's running offense count (`IModerationEscalationService`, §3.11 below).

---

## 3. Service interfaces

**As built, every moderation service interface lives in `NomNomzBot.Application/Moderation/Services/`** (namespace `NomNomzBot.Application.Moderation.Services`) — including `IModerationService` — with implementations in `NomNomzBot.Infrastructure/Moderation/`. (The design text put the new interfaces in `NomNomzBot.Application.Services.Moderation` and left `IModerationService` at `NomNomzBot.Application.Services`.) Sibling interfaces that exist beyond the ones specified below: `IChatFilterService`, `IModerationHistoryService`, `INetworkBlockService`, `IOperatorNetworkBanService`, `IOperatorMessageDeleter`, `ISpamDefenseService`, `ITrustSafetyReviewService`. `IAutoModConfigService`, `IUserContextService`, `IChatControlService` and `IModerationDirectoryService` do **not** exist: their duties are folded into `IModerationService` (still `string`-keyed, see the reconciliation note above) and the controllers. Each interface = one responsibility. All take `Guid broadcasterId` (widened) and `CancellationToken` last.

### 3.1 `IModerationService` — direct mod actions (EXTEND existing)

Replaces the `string`-keyed signatures with `Guid`; keeps method names. Each writes a `ModerationAction` (J.2) row, calls Helix via `ITwitchModerationApi`, fires `ModerationActionAppliedEvent`/`ModerationActionRevertedEvent`, and appends `ModerationAuditLog` (O.8). `actorUserId` is the authenticated principal (no longer implicit). The two bot-side standing methods are the deliberate exception: they never call Helix and write no `ModerationAction` row — their audit is a SYSTEM `UserNote` (J.3), and each write is one `IUnitOfWork` op (standing row + note, all-or-nothing).

```csharp
namespace NomNomzBot.Application.Moderation.Services;

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;

public interface IModerationService
{
    /// Times out target via Helix; inserts a ModerationAction(timeout); fires ModerationActionAppliedEvent + audit. Returns the persisted action id + snapshot.
    Task<Result<ModerationActionResult>> TimeoutAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, int durationSeconds, string? reason, CancellationToken ct = default);

    /// Bans target via Helix; inserts ModerationAction(ban, origin=local); fires event + audit; bumps UserModerationHistory.BanCount. If ShareOutgoingBans + active shared chat, also fires SharedChatBanIssuedEvent.
    Task<Result<ModerationActionResult>> BanAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, string? reason, CancellationToken ct = default);

    /// Unbans target via Helix; inserts ModerationAction(unban) linking RevertedByActionId on the original ban; sets original IsReverted; fires ModerationActionRevertedEvent + audit.
    Task<Result<ModerationActionResult>> UnbanAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, CancellationToken ct = default);

    /// Deletes one chat message via Helix; inserts ModerationAction(delete_message, ChatMessageId set); fires event + audit; bumps MessagesDeletedCount.
    Task<Result<ModerationActionResult>> DeleteMessageAsync(Guid broadcasterId, Guid actorUserId, string messageId, Guid targetUserId, CancellationToken ct = default);

    /// Issues a Twitch-native warning via Helix (POST /moderation/warnings, scope moderator:manage:warnings) — the warned user must acknowledge before chatting again; inserts ModerationAction(warn); fires event + audit; bumps WarningCount.
    Task<Result<ModerationActionResult>> WarnAsync(Guid broadcasterId, Guid actorUserId, Guid targetUserId, string reason, CancellationToken ct = default);

    /// Upserts the bot-side ChannelViewerRestriction (J.12) for one human (restriction = muted|shadowbanned|blacklisted; userId = Users.Id — applies to every linked identity on every platform connection of the channel). Rejects the broadcaster themselves (CONFLICT — mirror of the "broadcaster can't be banned" guard). Appends a SYSTEM UserNote (J.3, "restriction set to muted — <reason>") so the audit rides the existing notes surface (no new domain event); refreshes the per-channel in-process restriction map (ChannelContext, via IChannelRegistry invalidation). Never calls a platform API.
    Task<Result<ViewerRestrictionDto>> SetViewerRestrictionAsync(Guid broadcasterId, Guid actorUserId, Guid userId, string restriction, string? reason, CancellationToken ct = default);

    /// Deletes the ChannelViewerRestriction row (J.12) — back to normal (an absent row means normal). Same SYSTEM-UserNote + restriction-map-refresh side effects as the setter. NOT_FOUND if absent.
    Task<Result> ClearViewerRestrictionAsync(Guid broadcasterId, Guid actorUserId, Guid userId, CancellationToken ct = default);

    /// Append-only action history for a channel (J.2), newest first, filtered/paged. Read-only; no side effects.
    Task<Result<PagedList<ModerationActionLog>>> GetActionsAsync(Guid broadcasterId, ModerationActionQuery query, CancellationToken ct = default);

    /// Live banned-user list for a channel from Helix (real data, no seed). Read-only.
    Task<Result<IReadOnlyList<BannedUserDto>>> GetBannedUsersAsync(Guid broadcasterId, CancellationToken ct = default);
}
```

The built standing methods are described under J.12 above (same note, not repeated).

### 3.2 Automod settings and chat filters — as built

There is no `IAutoModConfigService` and no `AutoModConfig` (J.7) table. Chat filters (J.6) are served by `IChatFilterService` (`ChatFiltersController`). The Twitch-native automod level, blocked terms and Shield Mode are relayed by `ModerationController` (`/automod/twitch`, `/blocked-terms`, `/shield`; §5). Blocked terms push through Helix `POST/DELETE /moderation/blocked_terms` (scope `moderator:manage:blocked_terms`).

### 3.3 `IModerationQueueService` — unified action queue (J.1)

```csharp
namespace NomNomzBot.Application.Moderation.Services;

public interface IModerationQueueService
{
    /// Inserts a ModerationQueueItem (J.1, status=pending) from automod hold / report / bot flag; fires ModerationQueueItemEnqueuedEvent. Returns item id.
    Task<Result<long>> EnqueueAsync(Guid broadcasterId, EnqueueModerationItemRequest request, CancellationToken ct = default);

    /// Pending/filtered queue, paged, newest first. Read-only.
    Task<Result<PagedList<ModerationQueueItemDto>>> ListAsync(Guid broadcasterId, ModerationQueueQuery query, CancellationToken ct = default);

    /// Resolves one item: approve (release held msg) / deny (drop) / timeout / ban inline. For automod-source items, approve/deny relays through Helix POST /moderation/automod/message (ALLOW/DENY, scope moderator:manage:automod) to release/drop the held Twitch message. Sets Status+ResolvedBy/At+ResolutionAction; on timeout/ban delegates to IModerationService (writes a linked ModerationAction); fires ModerationQueueItemResolvedEvent + audit(queue_resolved).
    Task<Result<ModerationQueueItemDto>> ResolveAsync(Guid broadcasterId, Guid actorUserId, long queueItemId, ResolveQueueItemRequest request, CancellationToken ct = default);

    /// Marks expired pending items past ExpiresAt as status=expired (called by the held-message TTL sweep). Returns count expired. Idempotent.
    Task<Result<int>> ExpireStaleAsync(Guid broadcasterId, DateTime asOfUtc, CancellationToken ct = default);
}
```

### 3.4 `INetworkNukeService` — cross-channel mass ban + reversal (J.2a)

LeadModerator+ only — Gate-2 `moderation:nuke` / `moderation:sharedban:write` at the controller, AND re-checked in-service via `IRoleResolver.ResolveEffectiveLevelAsync ≥ LeadModerator(20)`. Legit ban API only — **no mass-reporting** (design §"Network nuke").

```csharp
namespace NomNomzBot.Application.Moderation.Services;

public interface INetworkNukeService
{
    /// Bans target across every channel the actor holds ban rights on (LeadModerator+). Creates ONE NetworkNukeBatch (J.2a), fans out one ModerationAction(nuke, origin=network_nuke, NetworkNukeBatchId set) per channel, sets ChannelCount, fires NetworkNukeExecutedEvent + audit per leg. Partial leg failures → batch Status=partial. Single-confirmation enforced by RequireConfirmation flag in request.
    Task<Result<NetworkNukeBatchDto>> NukeAsync(Guid originBroadcasterId, Guid actorUserId, NetworkNukeRequest request, CancellationToken ct = default);

    /// Reverses an entire batch as one unit: unbans on every actioned channel, inserts ModerationAction(unban) per leg linking RevertedByActionId, sets each nuke action IsReverted, sets batch Status=reverted/partial + RevertedBy/At; fires NetworkNukeRevertedEvent + audit. Fails NOT_FOUND/FORBIDDEN if actor lacks rights on the origin.
    Task<Result<NetworkNukeBatchDto>> RevertAsync(Guid actorUserId, Guid batchId, CancellationToken ct = default);

    /// Lists nuke batches initiated from a channel, paged. Read-only.
    Task<Result<PagedList<NetworkNukeBatchDto>>> ListBatchesAsync(Guid originBroadcasterId, PaginationParams pagination, CancellationToken ct = default);

    /// Builds a legitimate-individual evidence packet (offending messages, timestamps, context) for one-click filing through Twitch's own flow. NEVER files reports programmatically. Read-only aggregation.
    Task<Result<EvidencePacketDto>> BuildEvidencePacketAsync(Guid broadcasterId, Guid targetUserId, EvidencePacketRequest request, CancellationToken ct = default);
}
```

### 3.5 `ISharedBanService` — shared-chat ban propagation + trust list (J.9/J.9a)

```csharp
namespace NomNomzBot.Application.Moderation.Services;

public interface ISharedBanService
{
    /// Reads SharedBanSettings (J.9) + trusted-channel list (J.9a) for the channel; returns defaults (accept=false, share=false) if none. Read-only.
    Task<Result<SharedBanSettingsDto>> GetSettingsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// Upserts SharedBanSettings (J.9). Default-deny; LeadModerator/Broadcaster gated. Returns persisted settings.
    Task<Result<SharedBanSettingsDto>> SaveSettingsAsync(Guid broadcasterId, Guid actorUserId, SaveSharedBanSettingsRequest request, CancellationToken ct = default);

    /// Adds a SharedBanTrustedChannel (J.9a). Unique (BroadcasterId, TrustedChannelId); idempotent on conflict. Returns the row dto.
    Task<Result<SharedBanTrustedChannelDto>> AddTrustedChannelAsync(Guid broadcasterId, Guid actorUserId, Guid trustedChannelId, CancellationToken ct = default);

    /// Removes a SharedBanTrustedChannel (J.9a). Returns NOT_FOUND if absent. (As built it also takes the acting user: RemoveTrustedChannelAsync(Guid broadcasterId, Guid actorUserId, Guid trustedChannelId, ct).)
    Task<Result> RemoveTrustedChannelAsync(Guid broadcasterId, Guid trustedChannelId, CancellationToken ct = default);

    /// LOCAL shared-chat leg — Origin = shared_chat. Applies an inbound SharedChatBanIssuedEvent to THIS partner channel iff AcceptSharedChatBans + origin is trusted (J.9a) AND the partner is verified to be in the SAME active shared-chat session (SharedChatSessionId on the inbound event). Bans via the partner's own tenant token and writes the provenance record with origin=shared_chat + OriginChannelId. Returns Applied/Skipped(reason) — a failed predicate is a truthful Skipped, never an error. The predicate is enforced here, not by the caller.
    Task<Result<SharedBanApplicationResult>> ApplyInboundSharedBanAsync(Guid partnerBroadcasterId, SharedChatBanIssuedEvent inbound, CancellationToken ct = default);

    /// CROSS-INSTANCE federation leg — Origin = federation (a different trust plane, federation-oidc.md §6). Applies an inbound federated ban to targetBroadcasterId. The precondition — a trusted FederationPeers entry, a valid signed envelope, and the channel's ChannelFederationOptIns opt-in — is already enforced upstream by the federation inbound gateway, so this path requires NO active shared-chat session and consults NO local trust list. Bans on the channel's OWN tenant token and records provenance with origin=federation (explicitly distinct from shared_chat). A Twitch ban failure is a truthful Skipped(reason). Idempotency per (EventId, target) is the federation handler's responsibility.
    Task<Result<SharedBanApplicationResult>> ApplyInboundFederatedBanAsync(Guid targetBroadcasterId, SharedChatBanIssuedEvent inbound, CancellationToken ct = default);
}
```

> **One origin per method.** `ApplyInboundSharedBanAsync` records `Origin=shared_chat`; `ApplyInboundFederatedBanAsync` records `Origin=federation`. Neither method writes the other's origin. As built the event is the `sealed class` in §2's real-event table (session id, `OriginChannelId`, target Twitch id, optional display name and reason).

> **Inbound model (decided 2026-07-17):** two legs. (a) **Same-channel cross-platform fan-out is always on
> and in-process** — a ban/timeout on the one channel executes on every platform connection of that channel
> (D1; no opt-in, no federation). (b) The **local shared-ban chain** across channels on this instance; the J.9a
> trust list is keyed by local `Channels` Guids. The chain: the `channel.shared_chat.begin/update/end` EventSub events
> feed a singleton `ISharedChatSessionTracker` (in-memory active-session state per channel, keyed by tenant
> Guid, carrying `SessionId` + participants); a subscriber on `UserBannedEvent` publishes
> `SharedChatBanIssuedEvent { SharedChatSessionId, OriginChannelId, TargetTwitchUserId, TargetDisplayName?,
> Reason? }` IFF the origin channel is tracked in a session AND opted in via `ShareOutgoingBans`; a consumer
> fans it out to every OTHER local channel tracked in the same session, each applying through
> `ApplyInboundSharedBanAsync` (accept + trust + same-session predicate enforced in-service). The ban
> executes on the partner's OWN tenant token (`ITwitchModerationApi.BanUserAsync` — broadcaster =
> moderator = the channel, system-initiated, no operator), and provenance is recorded as a
> `moderation_action` Record whose JSON carries `Origin="shared_chat"` + `OriginChannelId` (additive to the
> existing `ModerationActionData` shape; the record's `UserId` = the origin channel id). (c) The
> **cross-instance leg** uses the `federation` origin and rides `federation-oidc.md`'s transport: a signed
> `SharedChatBanIssuedEvent` envelope (`rsa-sha256` per-message signature) delivered peer-to-peer over mTLS to
> `/federation/inbound` (peer resolved from the client-cert thumbprint, `TrustState=trusted`,
> `ChannelFederationOptIns` D.3 opt-in per channel); the inbound dispatcher publishes the same
> `SharedChatBanIssuedEvent` onto the local bus, so the consumer chain above is transport-agnostic and
> persists `Origin=federation` + `OriginChannelId`. Federation is peer-gated (no trusted peer = no outbound)
> and is only for cross-instance delivery — never for same-channel platform fan-out.

### 3.6 `IViewerReportService` — viewer reports + evidence (J.8/J.8a)

```csharp
namespace NomNomzBot.Application.Moderation.Services;

public interface IViewerReportService
{
    /// Inserts a ViewerReport (J.8, status=open) plus ViewerReportEvidence (J.8a) rows for each cited message id; enqueues a linked ModerationQueueItem(source=viewer_report); fires ViewerReportFiledEvent. Returns report id.
    Task<Result<long>> FileReportAsync(Guid broadcasterId, FileViewerReportRequest request, CancellationToken ct = default);

    /// Reports for a channel, filtered/paged, with evidence counts. Read-only.
    Task<Result<PagedList<ViewerReportDto>>> ListAsync(Guid broadcasterId, ViewerReportQuery query, CancellationToken ct = default);

    /// One report with its full evidence message list (J.8a join). Read-only. NOT_FOUND if absent.
    Task<Result<ViewerReportDetailDto>> GetAsync(Guid broadcasterId, long reportId, CancellationToken ct = default);

    /// Transitions report Status (triaged/dismissed/escalated); on escalated may enqueue/raise the linked queue item priority. Returns updated dto + audit.
    Task<Result<ViewerReportDto>> SetStatusAsync(Guid broadcasterId, Guid actorUserId, long reportId, ViewerReportStatus status, CancellationToken ct = default);
}
```

### 3.7 User context — as built

There is no `IUserContextService`. Notes (J.3), history (J.4) and trust (J.5) are served by `IModerationService`, `IModerationHistoryService` and `ModerationController` (`/users/{userId}/context`, `/users/{userId}/notes`, `/notes/{noteId}`; §5). The context read aggregates pinned and recent notes, the J.4 counts, J.5 trust and heat, recent actions and the bot-side standings (J.12). Note content is `[PII-scrub]`.

### 3.8 `IModerationProjectionService` — rebuildable projections (J.4, J.5)

Maintains the two append-only-derived projections. Called by event handlers (`ModerationActionAppliedEvent` etc.), not controllers.

```csharp
namespace NomNomzBot.Application.Moderation.Services;

public interface IModerationProjectionService
{
    /// Incrementally updates UserModerationHistory (J.4) counts/last-action from one applied/reverted action. Idempotent per ModerationAction id.
    Task<Result> ApplyActionToHistoryAsync(Guid broadcasterId, Guid subjectUserId, ModerationActionType actionType, bool reverted, DateTime occurredAtUtc, CancellationToken ct = default);

    /// Recomputes UserTrustScore (J.5) for a user using TrustScoreCalculator (reused). Upserts (BroadcasterId, SubjectUserId); fires UserHeatThresholdCrossedEvent when HeatScore crosses AutoModConfig.HeatTimeoutThreshold.
    Task<Result<UserTrustScoreDto>> RecomputeTrustAsync(Guid broadcasterId, Guid subjectUserId, CancellationToken ct = default);

    /// Full rebuild of both projections for a channel from ModerationActions (J.2). Admin/maintenance. Returns rows rebuilt.
    Task<Result<int>> RebuildAsync(Guid broadcasterId, CancellationToken ct = default);
}
```

> **Trust reuse (design "reuse TrustScoreCalculator").** `RecomputeTrustAsync` builds a `NomNomzBot.Domain.Trust.TrustContext` (existing) from `UserModerationHistory` (TimeoutCount/BanCount) + Helix/community data and calls the existing static `TrustScoreCalculator.Calculate`. **Do not fork** the algorithm. `HeatScore` is the inverse/complementary signal (recent-violation pressure); store both `decimal(8,4)` per J.5.
>
> **HeatScore accrual (decided; the numbers are `TrustPolicy` defaults).** Heat is a 0–100 signal with exponential decay. The half-life and every per-violation delta below are the **shipped defaults of the per-channel `TrustPolicy` row** (`NomNomzBot.Domain/Trust/Entities/TrustPolicy.cs`: `HeatHalfLifeHours = 24`, `HeatDeltaBan = 40`, `HeatDeltaTimeout = 15`, `HeatDeltaReportValidated = 10`, `HeatDeltaAutoModDenied = 5`, `HeatDeltaFilterHit = 5`), tunable per channel through `GET|PUT /channels/{channelId}/trust/policy` (`trust:policy:read|manage`); a channel that never edits the policy gets these values. As built `IModerationProjectionService.ApplyActionAsync` (below) applies them. On every recompute: `HeatScore = clamp(HeatScore × 0.5^(Δt / 24h) + delta, 0, 100)` with `Δt` = time since `LastHeatEventAt`. Per-violation deltas: filter/blocked-term hit **+5**; AutoMod-held message denied (confirmed violation; `AutoModMessageUpdatedEvent` with status `denied`) **+5**; validated viewer report **+10**; timeout **+15**; ban **+40**; the `apply_heat` pipeline action supplies its explicit `delta`. There is no negative accrual (unban/report-dismissed add nothing) — decay is the only cool-down. `UserHeatThresholdCrossedEvent` fires only on an **upward** crossing of `AutoModConfig.HeatTimeoutThreshold`.

### 3.9 Chat and channel controls — as built

There is no `IChatControlService`. Chat settings, announcements and Shield Mode are Helix-relayed (Twitch is the system of record) on the controllers listed at the top of §5. Scopes, all progressive (`TwitchScopeRequirements`, `twitch-helix.md` §9): chat settings `moderator:manage:chat_settings`, announcements `moderator:manage:announcements`, Shield Mode `moderator:manage:shield_mode`, the bot's own chat color `user:manage:chat_color` (bot identity). The built events are `ShieldModeBeganEvent` / `ShieldModeEndedEvent` and `ChatSettingsUpdatedEvent`. The `AutoModConfigs.ShieldModeActive` cache column is not built.

### 3.10 Directory writes — as built

There is no `IModerationDirectoryService`; its one open method, `DiscoverModeratedChannelsAsync`, is planned in §10. As built, VIP add/remove is `/community/{userId}/vip`, moderator add/remove is `/moderators`, unban requests are `/unban-requests` and suspicious users are `/suspicious` (§5). Unban requests, blocks and suspicious-user treatment are **Twitch-owned state**: moderation relays the Helix call and persists no Domain-J table for them. Approving an unban request lifts the ban through the J.2 reversal path. Suspicious-user detection arrives through EventSub `channel.suspicious_user.*` (owned by the EventSub subsystem).

### 3.11 `IModerationEscalationService` — auto-mod escalation ladder (J.10/J.11)

The **explicit discrete** escalation path: a per-channel ladder maps a subject's running offense count to a `warn`/`timeout`/`ban` action over a decaying window (J.10 `ModerationEscalationPolicy` config, J.11 `ModerationEscalationState` per-subject tally). Invoked from the chat-filter path when a `ChatFilter` fires with `Action=Escalate` (§3.2 enforcement / the automod engine): the service resolves+records the offense and returns the action, which the caller applies via §3.1 `IModerationService` — the resulting `ModerationActionAppliedEvent` carries `OffenseCount` in its metadata.

```csharp
namespace NomNomzBot.Application.Moderation.Services;

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.Enums;

public interface IModerationEscalationService
{
    // Records one offense for the subject (resets the decaying window if OffenseWindowHours elapsed, else increments
    // OffenseCount), looks up the ladder step for the new count (clamped to the highest step), and returns the action
    // to apply. The caller — the chat-filter path when a filter's Action=Escalate — applies it via IModerationService;
    // the resulting ModerationActionAppliedEvent carries OffenseCount in its metadata.
    Task<Result<EscalationDecision>> ResolveAndRecordAsync(Guid broadcasterId, Guid subjectUserId, string subjectTwitchUserId, CancellationToken ct = default);
    Task<Result<ModerationEscalationPolicyDto>> GetPolicyAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<ModerationEscalationPolicyDto>> UpsertPolicyAsync(Guid broadcasterId, UpsertEscalationPolicyRequest request, CancellationToken ct = default);
    Task<Result> ResetUserAsync(Guid broadcasterId, Guid subjectUserId, CancellationToken ct = default);   // forgiveness — clears the tally
}

public sealed record EscalationLadderStep(int AtOffense, string Action, int? TimeoutSeconds);   // Action ∈ warn|timeout|ban
public sealed record EscalationDecision(ModerationActionType Action, int? TimeoutSeconds, int OffenseCount);
public sealed record ModerationEscalationPolicyDto(bool IsEnabled, IReadOnlyList<EscalationLadderStep> Ladder, int OffenseWindowHours, bool CountAutoModViolations);
public sealed record UpsertEscalationPolicyRequest(bool IsEnabled, IReadOnlyList<EscalationLadderStep> Ladder, int OffenseWindowHours, bool CountAutoModViolations);
```

> **Default ladder (safety baseline).** Seeded when a channel enables the ladder without supplying one: offense 1 → `warn`, 2 → `timeout 60s`, 3 → `600s`, 4 → `3600s`, 5 → `86400s`, 6+ → `ban` (the highest step clamps — every offense at or past the top rung applies `ban`).

> **Two complementary paths — discrete vs continuous.** The ladder is the **explicit discrete** escalation path. The existing `UserTrustScore.HeatScore` (J.5) + `AutoModConfig.AutoTimeoutOnHeat`/`HeatTimeoutThreshold` (J.7) is the **continuous** AutoMod-driven path (heat accrues per violation; an auto-timeout fires when it crosses the threshold). They are **complementary** — a channel may run either or both. When a filter fires with `Action=Escalate`, the **ladder** decides the action (not the heat threshold); `CountAutoModViolations` (J.10, default false) governs whether native Twitch AutoMod violations also tick the ladder's offense counter, keeping the two paths independent by default.

---

## 4. DTOs / contracts

Namespace `NomNomzBot.Application.Moderation.Dtos` (`NomNomzBot.Application/Moderation/Dtos/`; as built the files are `ModerationDtos.cs`, `ChatFilterDtos.cs`, `EscalationDtos.cs`, `ModerationHistoryDtos.cs`, `ModerationQueueDtos.cs`, `NetworkBanDtos.cs`, `NetworkBlockDtos.cs`, `NetworkNukeDtos.cs`, `SharedBanDtos.cs`, `SpamDefenseDtos.cs`, `TrustSafetyReviewDtos.cs`, `ViewerReportDtos.cs` — one concern per file; there is no `UserContextDtos.cs`, the user-context records sit in `ModerationDtos.cs`). All `sealed record`. Inbound request records validated by the in-box `.NET 10 AddValidation()` source generator.

**Kept from existing `ModerationDtos.cs`:** `ModerationActionResult(bool Success, string? Message)` and `BannedUserDto`; `ModerationActionLog` is retyped (`ModeratorId`/`TargetUserId` become `Guid`, adds `Origin`, `IsReverted`). The as-built automod config stays the four-rule `AutomodConfigDto` family, served by the §5 routes; the J.7-shaped `AutoModConfigDto` is not built.

```csharp
namespace NomNomzBot.Application.Moderation.Dtos;

using NomNomzBot.Domain.Moderation.Enums;

// ── Direct actions ─────────────────────────────────────────────────────────
public sealed record ModerationActionResult(bool Success, string? Message, long? ActionId = null);

public sealed record ModerationActionLog(
    long Id, ModerationActionType ActionType, Guid ActorUserId, string ActorUsername,
    Guid TargetUserId, string? TargetUsername, string? Reason, int? DurationSeconds,
    ModerationActionOrigin Origin, bool IsReverted, DateTime CreatedAt);

public sealed record ModerationActionQuery(
    int Page = 1, int PageSize = 25, ModerationActionType? ActionType = null,
    Guid? TargetUserId = null, DateTime? Since = null, DateTime? Until = null);

public sealed record BannedUserDto(string TwitchUserId, string Username, string? Reason, string BannedBy, DateTime BannedAt);

// Bot-side moderation standing (J.12) — BUILT TODAY: one per platform identity. UserId is the platform user id, Standing ∈ muted|shadowbanned|blacklisted.
public sealed record ModerationStandingDto(string UserId, string Provider, string Standing, string? Reason, DateTime UpdatedAt);

// Bot-side viewer restriction (J.12, D1 TARGET — NOT BUILT, tracked S-VIEWER-RESTRICTION-D1): one per HUMAN. UserId is Users.Id and the
// restriction applies to every UserIdentity the human has linked, on every platform connection of the channel. Restriction ∈
// muted|shadowbanned|blacklisted; an absent row means normal (there is no stored "none"). Returned by SetViewerRestrictionAsync (§3.1).
public sealed record ViewerRestrictionDto(Guid UserId, string Restriction, string? Reason, Guid? CreatedByUserId, DateTime UpdatedAt);

// Body of POST /users/{userId}/restriction (§5) — the D1 target of SetModerationStandingRequest below. userId comes from the route.
public sealed record SetViewerRestrictionRequest(string Restriction, string? Reason);   // Restriction ∈ muted|shadowbanned|blacklisted

// ── Chat filters (J.6) ─────────────────────────────────────────────────────
public sealed record ChatFilterDto(
    long Id, ChatFilterType FilterType, string Name, string? Pattern, IReadOnlyList<string> Terms,
    ChatFilterAction Action, int? TimeoutSeconds, int ExemptMinRoleLevel, bool IsEnabled,
    bool IsCaseSensitive, long MatchCount, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record CreateChatFilterRequest
{
    public required ChatFilterType FilterType { get; init; }
    public required string Name { get; init; }
    public required ChatFilterAction Action { get; init; }
    public string? Pattern { get; init; }
    public List<string>? Terms { get; init; }
    public string? LinkPolicyJson { get; init; }
    public int? TimeoutSeconds { get; init; }
    public int ExemptMinRoleLevel { get; init; } = 10;       // moderator floor
    public bool IsEnabled { get; init; } = true;
    public bool IsCaseSensitive { get; init; }
}

public sealed record UpdateChatFilterRequest
{
    public string? Name { get; init; }
    public ChatFilterAction? Action { get; init; }
    public string? Pattern { get; init; }
    public List<string>? Terms { get; init; }
    public string? LinkPolicyJson { get; init; }
    public int? TimeoutSeconds { get; init; }
    public int? ExemptMinRoleLevel { get; init; }
    public bool? IsEnabled { get; init; }
    public bool? IsCaseSensitive { get; init; }
}

// ── Unified queue (J.1) ────────────────────────────────────────────────────
public sealed record ModerationQueueItemDto(
    long Id, ModerationQueueSource Source, ModerationQueueStatus Status, Guid TargetUserId,
    string? TargetUsername, long? ChatMessageId, string? MessageContent, string? Reason,
    string? AutoModCategory, Guid? ResolvedByUserId, string? ResolutionAction,
    DateTime? ExpiresAt, DateTime CreatedAt);

public sealed record ModerationQueueQuery(
    int Page = 1, int PageSize = 25, ModerationQueueSource? Source = null, ModerationQueueStatus? Status = null);

public sealed record EnqueueModerationItemRequest
{
    public required ModerationQueueSource Source { get; init; }
    public required string TargetTwitchUserId { get; init; }
    public string? TargetUsername { get; init; }
    public long? ChatMessageId { get; init; }
    public string? MessageContent { get; init; }
    public string? Reason { get; init; }
    public string? AutoModCategory { get; init; }
    public Guid? ReportedByUserId { get; init; }
    public DateTime? ExpiresAt { get; init; }
}

public sealed record ResolveQueueItemRequest
{
    public required string Resolution { get; init; }         // approve | deny | timeout | ban
    public int? DurationSeconds { get; init; }               // required when Resolution == timeout
    public string? Reason { get; init; }
}

// ── Network nuke (J.2a) ────────────────────────────────────────────────────
public sealed record NetworkNukeBatchDto(
    Guid Id, Guid OriginBroadcasterId, Guid? InitiatedByUserId, string? MatchTerm,
    Guid? TargetUserId, string? TargetTwitchUserId, int ChannelCount, NetworkNukeStatus Status,
    Guid? RevertedByUserId, DateTime? RevertedAt, DateTime CreatedAt);

public sealed record NetworkNukeRequest
{
    public required string TargetTwitchUserId { get; init; }
    public string? Reason { get; init; }
    public string? MatchTerm { get; init; }
    public required bool RequireConfirmation { get; init; }  // must be true; single-confirmation guardrail
}

public sealed record EvidencePacketRequest
{
    public int MaxMessages { get; init; } = 50;
    public DateTime? Since { get; init; }
}

public sealed record EvidencePacketDto(
    Guid TargetUserId, string TargetTwitchUserId, string TargetUsername,
    IReadOnlyList<EvidenceMessageDto> Messages, IReadOnlyList<string> ClipUrls,
    DateTime GeneratedAt, string TwitchReportFlowUrl);

public sealed record EvidenceMessageDto(long ChatMessageId, string Content, DateTime SentAt);

// ── Shared bans (J.9/J.9a) ─────────────────────────────────────────────────
public sealed record SharedBanSettingsDto(
    bool AcceptSharedChatBans, bool ShareOutgoingBans, IReadOnlyList<SharedBanTrustedChannelDto> TrustedChannels);

public sealed record SaveSharedBanSettingsRequest
{
    public required bool AcceptSharedChatBans { get; init; }
    public required bool ShareOutgoingBans { get; init; }
}

public sealed record SharedBanTrustedChannelDto(Guid TrustedChannelId, string TrustedChannelName, Guid? AddedByUserId, DateTime CreatedAt);

public sealed record SharedBanApplicationResult(bool Applied, string? SkippedReason, long? ActionId);

// ── Viewer reports (J.8/J.8a) ──────────────────────────────────────────────
public sealed record ViewerReportDto(
    long Id, Guid ReportedUserId, string? ReportedUsername, Guid? ReporterUserId,
    string Reason, ViewerReportStatus Status, int EvidenceCount, long? QueueItemId, DateTime CreatedAt);

public sealed record ViewerReportDetailDto(ViewerReportDto Report, IReadOnlyList<EvidenceMessageDto> Evidence);

public sealed record ViewerReportQuery(int Page = 1, int PageSize = 25, ViewerReportStatus? Status = null);

public sealed record FileViewerReportRequest
{
    public required string ReportedTwitchUserId { get; init; }
    public required string Reason { get; init; }
    public Guid? ReporterUserId { get; init; }
    public List<long>? EvidenceMessageIds { get; init; }
}

// ── User context (J.3/J.4/J.5) ─────────────────────────────────────────────
public sealed record UserContextDto(
    Guid SubjectUserId, string? Username, UserModerationHistoryDto History,
    UserTrustScoreDto? Trust, IReadOnlyList<UserNoteDto> Notes, IReadOnlyList<ModerationActionLog> RecentActions,
    IReadOnlyList<ModerationStandingDto> Standings);   // bot-side standings (J.12), one per platform identity; empty = normal — D1 target: `ViewerRestrictionDto? Restriction` (S-VIEWER-RESTRICTION-D1)

public sealed record UserModerationHistoryDto(
    int TimeoutCount, int BanCount, int WarningCount, int MessagesDeletedCount,
    DateTime? LastActionAt, ModerationActionType? LastActionType, DateTime? FirstSeenAt);

public sealed record UserTrustScoreDto(decimal TrustScore, decimal HeatScore, DateTime? LastHeatEventAt, DateTime ComputedAt);

public sealed record UserNoteDto(long Id, Guid? AuthorUserId, string? AuthorUsername, string Content, bool Pinned, DateTime CreatedAt);

public sealed record AddUserNoteRequest
{
    public required string Content { get; init; }
    public bool Pinned { get; init; }
}
```

---

## 5. Controller endpoints

**As built (regenerated 2026-09-30 from the controllers and `server/openapi/v1.json`).** The routes live on two controllers under the prefix `api/v{version}/channels/{channelId}/moderation`: `ModerationController` (`[Route("api/v{version:apiVersion}/channels/{channelId}/moderation")]`, `channelId` bound as a `string` and parsed, not a `:guid` constraint) and `ChatFiltersController` (`…/moderation/chat-filters`). Both are `[Authorize]`-gated with a per-action `[RequireAction("…")]`. Responses are wrapped in `StatusResponseDto<T>` / `PaginatedResponse<T>`. Related routes that live on **other** controllers: `GET|PUT|PATCH /channels/{channelId}/chat/settings`, `POST /channels/{channelId}/chat/announce`, `POST|DELETE /channels/{channelId}/community/{userId}/vip`, `GET /channels/moderated`, `POST /channels/moderated/{twitchBroadcasterId}/enter`, `GET|PUT /channels/{channelId}/trust/policy`.

**Role gate (`roles-permissions.md` §0 + §3.3).** Two gates guard every row:

- **Gate-1** = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's).
- **Gate-2** = `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor named in the action-key column before the service call (403 FORBIDDEN when below). It resolves the caller's effective level via `IRoleResolver` (the MAX of community standing, `ManagementRole` membership, and active `!permit` grants) and compares it to the action's effective required level (`ActionDefinitions.DefaultLevel`, clamped to `FloorLevel`, channel-overridable via `ChannelActionOverrides`).

The keys are seeded global `ActionDefinitions` (schema B.3) with `Plane=Management`; a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded `FloorLevel`. The management ladder is the canonical `ManagementRole` enum — **`Moderator(10) < LeadModerator(20) < Editor(30) < Broadcaster(40)`** — always PascalCase, never `super_mod`/`moderator` snake-case; `FloorLevel` is held at the seeded level for the Critical-tier actions (nuke / shared-ban). Dangerous capabilities (nuke, shared-ban, moderator removal) have a second dimension beside the ladder: the broadcaster grants them to a **named user** via `!permit`/`ChannelActionOverride` per-user grant, never by raising a whole role tier. There is **no** bespoke `[RequireManagementRole]` attribute and **no** `[Authorize(Roles="admin")]` target — moderation consumes the roles/permissions subsystem's gate, it does not reimplement one. Staff cross-tenant access (Plane C) is carried separately on `ModerationAuditLog.ActorIamPrincipalId` and authorized via `IPlatformIamService.AuthorizePlatformAsync` (`tenant:access`), never via the management ladder.

| Method | Route (suffix under `…/moderation`) | Request DTO | Response DTO | Plane / floor · Gate-2 action key |
|--------|-------------------------------------|-------------|--------------|-----------------------------------|
| GET | `/actions` | `PaginationParams` (query) | `PaginatedResponse<ModerationActionResult>` | management / Moderator · `moderation:action:read` |
| POST | `/actions` | `PerformModerationActionRequest` | `StatusResponseDto<ModerationActionResult>` | management / Moderator · `moderation:ban` |
| POST | `/actions/ban` | `BanUserRequest` | `StatusResponseDto<NetworkBanResultDto>` | management / Moderator · `moderation:ban` |
| POST | `/actions/unban` | `UnbanUserRequest` | `StatusResponseDto<NetworkBanResultDto>` | management / Moderator · `moderation:unban` |
| GET | `/automod` | — | `StatusResponseDto<AutomodConfigDto>` | management / Moderator · `moderation:automod:read` |
| POST | `/automod` | `AutomodConfigDto` | `StatusResponseDto<AutomodConfigDto>` | management / LeadModerator · `moderation:automod:write` |
| GET | `/automod/queue` | `status` (query) | `StatusResponseDto<List<ModerationQueueItemDto>>` | management / Moderator · `moderation:queue:read` |
| POST | `/automod/queue/{queueItemId}/resolve` | `ResolveModerationQueueItemRequest` | `StatusResponseDto<ModerationQueueItemDto>` | management / Moderator · `moderation:queue:resolve` |
| GET | `/automod/twitch` | — | `StatusResponseDto<TwitchAutoModSettingsDto>` | management / Moderator · `moderation:automod:twitch:read` |
| PUT | `/automod/twitch` | `UpdateTwitchAutoModSettingsRequest` | `StatusResponseDto<TwitchAutoModSettingsDto>` | management / Broadcaster · `moderation:automod:twitch:manage` |
| GET | `/bans` | — | `StatusResponseDto<List<BannedUserDto>>` | management / Moderator · `moderation:read` |
| DELETE | `/bans/{userId}` | — | `StatusResponseDto<ModerationActionResult>` | management / Moderator · `moderation:unban` |
| GET | `/blocked-terms` | — | `StatusResponseDto<List<string>>` | management / Moderator · `moderation:filter:read` |
| POST | `/blocked-terms` | `AddTermRequest` | `StatusResponseDto<List<string>>` | management / LeadModerator · `moderation:blocklist:write` |
| DELETE | `/blocked-terms/{term}` | — | `StatusResponseDto<List<string>>` | management / LeadModerator · `moderation:blocklist:write` |
| POST | `/blocked-terms/all-moderated` | `AddTermRequest` | `StatusResponseDto<NetworkBanResultDto>` | management / LeadModerator · `moderation:blocklist:write` |
| DELETE | `/blocked-terms/all-moderated/{term}` | — | `StatusResponseDto<NetworkBanResultDto>` | management / LeadModerator · `moderation:blocklist:write` |
| GET | `/chat-filters` | `PaginationParams` (query) | `PaginatedResponse<ChatFilterDto>` | management / Moderator · `moderation:filter:read` |
| POST | `/chat-filters` | `CreateChatFilterRequest` | `StatusResponseDto<ChatFilterDto>` (201) | management / LeadModerator · `moderation:filter:write` |
| POST | `/chat-filters/test` | `TestChatFilterRequest` | `StatusResponseDto<ChatFilterTestResult>` | management / Moderator · `moderation:filter:read` |
| DELETE | `/chat-filters/{filterId}` | — | 204 | management / LeadModerator · `moderation:filter:write` |
| GET | `/chat-filters/{filterId}` | — | `StatusResponseDto<ChatFilterDto>` | management / Moderator · `moderation:filter:read` |
| PUT | `/chat-filters/{filterId}` | `UpdateChatFilterRequest` | `StatusResponseDto<ChatFilterDto>` | management / LeadModerator · `moderation:filter:write` |
| POST | `/chat/clear` | — | 204 | management / Moderator · `moderation:delete_message` |
| GET | `/escalation` | — | `StatusResponseDto<ModerationEscalationPolicyDto>` | management / Moderator · `moderation:escalation:read` |
| PUT | `/escalation` | `UpsertEscalationPolicyRequest` | `StatusResponseDto<ModerationEscalationPolicyDto>` | management / LeadModerator · `moderation:escalation:write` |
| POST | `/escalation/users/{userId}/reset` | — | 204 | management / LeadModerator · `moderation:escalation:write` |
| GET | `/history` | `PaginationParams` (query) | `PaginatedResponse<ModerationHistoryEntryDto>` | management / Moderator · `moderation:history:read` |
| GET | `/history/{userId}` | `PaginationParams` (query) | `PaginatedResponse<ModerationHistoryEntryDto>` | management / Moderator · `moderation:history:read` |
| POST | `/history/{userId}/notes` | `AddModerationNoteRequest` | `StatusResponseDto<UserNoteDto>` | management / Moderator · `moderation:history:write` |
| GET | `/log` | `PaginationParams` (query) | `PaginatedResponse<ModLogEntryDto>` | management / Moderator · `moderation:action:read` |
| GET | `/moderators` | — | `StatusResponseDto<List<ModeratorDto>>` | management / Moderator · `moderation:read` |
| POST | `/moderators` | `ModeratorRequest` | 204 | management / Broadcaster · `moderation:moderator:write` |
| DELETE | `/moderators/{userId}` | — | 204 | management / Broadcaster · `moderation:moderator:write` |
| DELETE | `/notes/{noteId}` | — | 204 | management / Moderator · `moderation:note:write` |
| PUT | `/notes/{noteId}` | `UpdateUserNoteRequest` | `StatusResponseDto<UserNoteDto>` | management / Moderator · `moderation:note:write` |
| GET | `/nuke` | `PaginationParams` (query) | `PaginatedResponse<NetworkNukeBatchDto>` | management / LeadModerator · `moderation:nuke:read` |
| POST | `/nuke` | `NetworkNukeRequest` | `StatusResponseDto<NetworkNukeBatchDto>` | management / LeadModerator · `moderation:nuke` |
| POST | `/nuke/{batchId}/revert` | — | `StatusResponseDto<NetworkNukeBatchDto>` | management / LeadModerator · `moderation:nuke` |
| GET | `/reports` | `status` (query) | `StatusResponseDto<List<ViewerReportDto>>` | management / Moderator · `moderation:report:read` |
| POST | `/reports` | `FileViewerReportRequest` | `StatusResponseDto<ViewerReportDto>` | community / Everyone · `moderation:report:file` |
| PATCH | `/reports/{reportId}` | `ResolveViewerReportRequest` | `StatusResponseDto<ViewerReportDto>` | management / LeadModerator · `moderation:report:triage` |
| GET | `/rules` | `PaginationParams` (query) | `PaginatedResponse<ModerationRuleDetail>` | management / Moderator · `moderation:filter:read` |
| POST | `/rules` | `CreateModerationRuleRequest` | `StatusResponseDto<ModerationRuleDetail>` (201) | management / LeadModerator · `moderation:filter:write` |
| DELETE | `/rules/{ruleId}` | — | 204 | management / LeadModerator · `moderation:filter:write` |
| PUT | `/rules/{ruleId}` | `UpdateModerationRuleRequest` | `StatusResponseDto<ModerationRuleDetail>` | management / LeadModerator · `moderation:filter:write` |
| GET | `/shared-bans` | — | `StatusResponseDto<SharedBanSettingsDto>` | management / LeadModerator · `moderation:sharedban:read` |
| PUT | `/shared-bans` | `SaveSharedBanSettingsRequest` | `StatusResponseDto<SharedBanSettingsDto>` | management / LeadModerator · `moderation:sharedban:write` |
| POST | `/shared-bans/trusted` | `AddTrustedChannelRequest` | `StatusResponseDto<SharedBanTrustedChannelDto>` (201) | management / LeadModerator · `moderation:sharedban:write` |
| DELETE | `/shared-bans/trusted/{trustedChannelId}` | — | 204 | management / LeadModerator · `moderation:sharedban:write` |
| GET | `/shield` | — | `StatusResponseDto<Object>` | management / Moderator · `moderation:shieldmode:read` |
| PATCH | `/shield` | `SetShieldRequest` | `StatusResponseDto<Object>` | management / LeadModerator · `moderation:shieldmode:write` |
| POST | `/shoutout` | `ShoutoutRequest` | 204 sent, 202 queued behind a pending shoutout or Twitch cooldown | management / Moderator · `moderation:shoutout` |
| GET | `/shoutout-overrides` | — | `StatusResponseDto<List<ShoutoutOverrideDto>>` | management / Moderator · `moderation:read` |
| PUT | `/shoutout-overrides` | `UpsertShoutoutOverrideRequest` | 204 | management / Moderator · `moderation:shoutout` |
| DELETE | `/shoutout-overrides/{targetTwitchUserId}` | `kind` (query) | 204 | management / Moderator · `moderation:shoutout` |
| GET | `/shoutout-template` | — | `StatusResponseDto<ShoutoutTemplateDto>` | management / Moderator · `moderation:read` |
| PUT | `/shoutout-template` | `ShoutoutTemplateDto` | 204 | management / Moderator · `moderation:shoutout` |
| GET | `/stats` | — | `StatusResponseDto<Object>` | management / Moderator · `moderation:read` |
| POST | `/suspicious` | `SetSuspiciousStatusRequest` | `StatusResponseDto<SuspiciousStatusDto>` | management / LeadModerator · `moderation:suspicioususer:write` |
| DELETE | `/suspicious/{userId}` | — | `StatusResponseDto<SuspiciousStatusDto>` | management / LeadModerator · `moderation:suspicioususer:write` |
| GET | `/unban-requests` | `status` (query) | `StatusResponseDto<List<UnbanRequestDto>>` | management / Moderator · `moderation:unbanrequest:read` |
| POST | `/unban-requests/{unbanRequestId}/resolve` | `ResolveUnbanRequestRequest` | `StatusResponseDto<UnbanRequestDto>` | management / LeadModerator · `moderation:unbanrequest:resolve` |
| GET | `/users/{userId}/context` | — | `StatusResponseDto<UserModerationContextDto>` | management / Moderator · `moderation:usercontext:read` |
| GET | `/users/{userId}/notes` | — | `StatusResponseDto<List<UserNoteDto>>` | management / Moderator · `moderation:usercontext:read` |
| POST | `/users/{userId}/notes` | `CreateUserNoteRequest` | `StatusResponseDto<UserNoteDto>` | management / Moderator · `moderation:note:write` |
| DELETE | `/users/{userId}/standing` | `provider` (query) | 204 | management / LeadModerator · `moderation:suspicioususer:write` |
| POST | `/users/{userId}/standing` | `SetModerationStandingRequest` | `StatusResponseDto<ModerationStandingDto>` | management / LeadModerator · `moderation:suspicioususer:write` |
| POST | `/warn` | `WarnUserRequest` | `StatusResponseDto<ModerationActionResult>` | management / Moderator · `moderation:warn` |

Notes on the table:

- The floor column is the seeded `ActionDefinitions` default for the key (`ActionDefinitionSeeder`; `LeadModerator` = 20, the renamed LeadModerator tier). `moderation:nuke`, `moderation:sharedban:write` and `moderation:moderator:write` are **Critical** and **not permit-grantable**; `moderation:report:file` is a **community-plane** key (Everyone), so any viewer may file — the mod-facing dashboard uses the same route.
- `moderation:history:read` and `moderation:history:write` are seeded at Moderator(10), like `moderation:note:write`. The startup seeder adds missing rows to existing installations.
- `POST /nuke` and `POST /nuke/{batchId}/revert` are re-checked in-service: `NetworkNukeService` resolves the actor's effective level with `IRoleResolver.ResolveEffectiveLevelAsync` and requires LeadModerator(20) or above — never trust the gate alone.
- **Built today (bot-side restriction):** the two `…/users/{userId}/standing` rows are the per-platform-identity `ChannelModerationStanding` (`POST` body `SetModerationStandingRequest(Provider, Standing, Reason)`; `DELETE` takes `?provider=`), where `{userId}` is the platform's raw user-id string. The design's `POST|DELETE /users/{userId}/restriction` — `{userId}` = the surrogate `Users.Id`, body `SetViewerRestrictionRequest`, response `ViewerRestrictionDto`, reusing `moderation:suspicioususer:write` — is the **D1 target** and is **not built**: **S-VIEWER-RESTRICTION-D1**.
- **Target routes with no as-built counterpart:** `/actions/timeout` (built inside the generic `POST /actions`, whose body `PerformModerationActionRequest.Action` is `timeout`, `ban` or `unban`), `/actions/delete-message` (single-message delete is `DELETE /channels/{channelId}/chat/messages/{messageId}` on the chat controller via `IOperatorMessageDeleter`; `POST /chat/clear` clears the whole room), `/actions/warn` (built as `POST /warn`), `/queue` (built as `/automod/queue`), `/users/{targetUserId}/evidence-packet`, `PATCH /reports/{id}/status` (built as `PATCH /reports/{reportId}`), `PUT /chat/color`, `/vips/{id}` (built under `/community/{userId}/vip`), `PUT|DELETE /blocks/{id}`, `PUT /suspicious-users` (built as `POST|DELETE /suspicious`), `/notes/{id}/pin` (built as `PUT /notes/{noteId}`), and the nuke/shared-ban DTO shapes above.
- Routes that exist but the design never listed: chat-filter `GET /{filterId}` and `POST /test`, `automod/twitch` (Twitch-native automod level), `moderators` roster, `chat/clear`, `history`, `stats`, and the `shoutout*` family.

`SetModerationStandingRequest(Provider, Standing, Reason)` is the built bot-side standing body (per platform identity; standing is `muted`, `shadowbanned` or `blacklisted`); the D1 target is `SetViewerRestrictionRequest` (§4). `TimeoutUserRequest` and `BanUserRequest` are the canonical records in `Contracts.Twitch` (`twitch-helix.md` §4.1), bound directly by the controller.

---

## 6. Pipeline actions

**As built, three moderation pipeline actions exist** — `BanAction` (`"ban"`), `TimeoutAction` (`"timeout"`) and `DeleteMessageAction` (`"delete_message"`) — in `NomNomzBot.Infrastructure/Moderation/PipelineActions/`. They implement the **live `ICommandAction`** (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`): `string ActionType`; `LocalizedText Category` and `LocalizedText Description` (localization **keys**, e.g. `pipeline.category.moderation`); `IReadOnlyList<PipelineActionFieldDescriptor> Fields` (the typed step form: `TwitchUser`, `Number`, `Text`, `ResourceId`, with `Required` / `Templated` flags); `bool ResolvesOwnTemplates`; and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`, reading params through `action.GetString("…")` / `action.GetInt("…", default)` and falling back to `ctx.Variables` (`target.id` → `user.id`). **They call `IChatProvider` directly** (`BanUserAsync`, `TimeoutUserAsync`, `DeleteMessageAsync`), so no `ModerationAction` row, event or audit is written from a pipeline step; re-pointing them at `IModerationService` is part of the work below. **The missing actions — `warn`, `add_chat_filter_hit`, `apply_heat` — are tracked as S-MOD-PIPELINE-ACTIONS**, together with that re-point. Actions are discovered by the `ICommandAction` assembly scan; there is no manual registration.

| Type string | Config keys (`context.Parameters`) | Behavior |
|-------------|----------------------------------------|----------|
| `ban` *(exists; calls `IChatProvider` directly)* | `user_id`, `reason` | Resolve target → `IModerationService.BanAsync`. Writes J.2, fires events. (Re-point from raw `IChatProvider` — S-MOD-PIPELINE-ACTIONS.) |
| `timeout` *(exists; calls `IChatProvider` directly)* | `user_id`, `duration` (default 60), `reason` | Resolve target → `IModerationService.TimeoutAsync`. (Re-point — S-MOD-PIPELINE-ACTIONS.) |
| `delete_message` *(exists; `message_id` only, calls `IChatProvider` directly)* | `message_id`, `user_id` | `IModerationService.DeleteMessageAsync`. (Re-point — S-MOD-PIPELINE-ACTIONS.) |
| `warn` *(not built — S-MOD-PIPELINE-ACTIONS)* | `user_id`, `reason` | `IModerationService.WarnAsync`. |
| `add_chat_filter_hit` *(not built — S-MOD-PIPELINE-ACTIONS)* | `filter_id` | Increments `ChatFilter.MatchCount` (J.6) + may `EnqueueAsync` a `bot_flag` queue item. Used by the automod engine's pipeline path. |
| `apply_heat` *(not built — S-MOD-PIPELINE-ACTIONS)* | `user_id`, `delta` | Triggers `IModerationProjectionService.RecomputeTrustAsync` after a heat-bearing event; may fire `UserHeatThresholdCrossedEvent`. |

Each new action: `ActionType` = the snake_case string above; resolve `user_id`/`message_id` from the step's parameters then `ctx.Variables` (`target.id` → `user.id`) exactly like `BanAction`; return `ActionResult.Success/Failure`. No registration line is needed — the `ICommandAction` scan picks the class up.

---

## 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`. **As built, the moderation services are bound by the `*Service` naming-convention scan (`AddServicesByConvention`), event handlers by the `IEventHandler<>` scan, and pipeline actions by the `ICommandAction` scan** — no explicit registration lines. Services are **Scoped** (per-request, DbContext-bound) except the stateless calculator. The automod path is `AutoModerationHandler`, an `IEventHandler`. Profile-adapter variants are selected by `DeploymentProfile`/`App__DeploymentMode` exactly as the cache/bus/executor adapters.

**Deployment-profile adapter variants** (selected in the `App__DeploymentMode` switch, mirroring the existing DB/cache/bus/executor adapters):

| Capability | lite (self-host) | full / SaaS |
|-----------|------------------|-------------|
| Same-channel cross-platform fan-out (ban/timeout on every platform connection of the channel) | always on, in-process | always on, in-process |
| Shared-ban cross-instance delivery (`ISharedBanService` outbound + inbound) | in-process `IEventBus` locally; federation outbound only to configured trusted peers (`WebSocketRemoteEventBus` + mTLS `/federation/inbound`, `federation-oidc.md` §7) | federation event-bus (signed `SharedChatBanIssuedEvent` over `RedisRemoteEventBus` + `FederationPeers`) |
| Network-nuke fan-out target resolution | channels in the local DB the actor mods | local DB; cross-instance partner legs only via federation when enabled |
| Held-message expiry sweep (`IModerationQueueService.ExpireStaleAsync`) | `BackgroundService` + `PeriodicTimer` (single-instance safe) | same, behind `IRunOnceGuard` (no double-fire on multi-node) |

The core service interfaces have **one implementation each** regardless of profile (they call profile-agnostic abstractions: `ITwitchHelixClient`, `IEventBus`, `IUnitOfWork`); only the federation/sweep edges are adapter-swapped, so no second impl set is needed. `IModerationEscalationService` is likewise profile-agnostic (pure DB + `IModerationService` delegation).

---

## 8. Dependencies (from the stack doc)

This subsystem uses **only second-party + already-present** packages — **zero new third-party deps**:

- **Microsoft.EntityFrameworkCore 10.0.9** (+ provider via adapter: `Microsoft.EntityFrameworkCore.Sqlite` lite / `Npgsql.EntityFrameworkCore.PostgreSQL` SaaS) — all J.* persistence, soft-delete + tenant **named query filters** (EF10), `[VC:JSON]` converters on `ChatFilters.Terms`/`LinkPolicyJson`, `AutoModConfigs.CategoryLevelsJson`, `ModerationAuditLog.MetadataJson` via hand-rolled `ValueConverter<T,string>` + `ValueComparer` (Newtonsoft.Json per schema §1.4).
- **`ITwitchHelixClient`** (hand-rolled typed Helix client; uses **Microsoft.Extensions.Http.Resilience 10.7.0** + custom rate-limit `DelegatingHandler`) — ban/unban/timeout/delete-message/banned-list + the `ITwitchModerationApi`/`ITwitchChannelsApi` legs this subsystem drives: warn, automod held-message ALLOW/DENY, blocked-terms CRUD, VIP add/remove, moderator remove, unban-requests, blocks, suspicious-users, plus chat-settings/shield-mode/announcements/chat-color + Twitch-native automod level (`twitch-helix.md` §3.2/§3.3). No `TwitchLib`.
- **`IEventBus`** (in-process `EventBus` lite / thin `RedisEventBus` over StackExchange.Redis **2.13.17** SaaS) — domain events incl. cross-instance `SharedChatBanIssuedEvent`.
- **Background processing** — in-box `BackgroundService` + `PeriodicTimer` for the held-message TTL sweep; `IRunOnceGuard` (no-op lite / `pg_try_advisory_lock` SaaS) for multi-node.
- **In-box `System.Security.Cryptography`** — only indirectly, via the token vault behind `ITwitchHelixClient`; this subsystem holds no `[PII-shred]` columns of its own (Twitch ids are `[PII-hash]`, content is `[PII-scrub]` — row-level scrub, not crypto-shred).
- **Validation** — in-box **.NET 10 `AddValidation()`** source generator on request records; async/uniqueness rules in the service layer returning `Result<T>`.
- **Existing `TrustScoreCalculator`** (1st-party, `NomNomzBot.Domain.Trust`) — reused by `IModerationProjectionService.RecomputeTrustAsync`; **not** re-implemented.
- **Testing** — xunit.v3 3.2.2, NSubstitute 5.3.0, AwesomeAssertions 9.4.0; SQLite in-memory for service tests; Testcontainers Postgres only for the RLS-isolation subset (cross-tenant IDOR on `/moderation/*`).

---

## 9. Decisions (resolved)

1. **Authorization is the canonical Gate-2 — no moderation-local mechanism.** Every §5 endpoint gates via `IActionAuthorizationService.AuthorizeActionAsync(userId, channelId, actionKey)` against its `moderation:*` `ActionDefinitions` (B.3) row, resolved through `IRoleResolver` (`roles-permissions.md` §0/§3.3). This is a hard **dependency** on the roles/permissions subsystem, not an interim or parallel attribute — the `moderation:*` action keys listed in §5 are that subsystem's seed catalog for this domain.

2. **"Active Shared Chat session" verification source.** `ISharedBanService.ApplyInboundSharedBanAsync` reads active-session state from an EventSub-owned shared-chat session projection; moderation only consumes it. Twitch exposes shared-chat session state via EventSub `channel.shared_chat.begin`/`channel.shared_chat.update`/`channel.shared_chat.end`; the EventSub/Twitch subsystem persists current session membership as a one-row-per-active-session projection (`SharedChatSessions`) that this subsystem queries at apply time. That projection is **not** part of Domain J — it is owned by the EventSub/Twitch subsystem, and moderation's only coupling to it is the read at `ApplyInboundSharedBanAsync`. This is a **dependency** on the EventSub subsystem owning and populating that projection.

3. **Bot-side restriction tiers (muted / shadowbanned / blacklisted).** `ChannelViewerRestriction` (J.12, renamed from `ChannelModerationStanding`) is the graduated bot-side ignore axis; an absent row means normal, and the broadcaster can never be assigned a restriction. **Semantics:** `muted` — the bot ignores the user's interactions (commands, chat triggers, session-first-message welcome, poll votes, giveaway keyword entries, chat currency/engagement earning; chat song requests are covered because they are commands) while their chat still displays, persists, and folds into analytics. `shadowbanned` — everything `muted` does, PLUS the user's lines are excluded from bot-driven public overlay surfaces (the overlay event filter never pushes them). `blacklisted` — the user's chat events are DROPPED at the publisher seams (Twitch EventSub translation, the YouTube live-chat poll publisher, the Kick webhook ingest) before the bus fan-out: no persistence, no dashboard display, no feature sees them. **Enforcement placement:** blacklist at the 3 publishers; mute/shadowban as a guard at the top of the 4 feature subscribers (`ChatMessageHandler`, `ChatEarningHandler`, `EngagementChatActivityHandler`, `GiveawayKeywordListener`) reading a per-channel in-memory restriction map on `ChannelContext` (keyed by `Users.Id`, loaded by `ChannelRegistry`, invalidated on restriction writes; the publishers resolve the inbound platform identity to `Users.Id` via `IUserIdentityService.ResolveUserAsync` before the lookup) — never a per-message DB read; shadowban's overlay exclusion lives in the overlay event filter. **Separation from platform-native:** platform-native ban/timeout remain the only platform-visible punishments; bot-side restriction never calls a platform API. A restriction is per human (D1): a mute applies to the same human's Twitch, Kick, YouTube and X identities on every platform connection of the channel. Every restriction write's audit is a SYSTEM `UserNote` (J.3) riding the existing notes surface — no new domain event. **Built today:** the code enforces the same three tiers per **platform identity** through `ChannelModerationStanding` (`(BroadcasterId, Provider, raw platform UserId)`), set with `POST /moderation/users/{userId}/standing`; the per-human `ChannelViewerRestriction` keyed on `Users.Id` that this decision specifies is the D1 target — **S-VIEWER-RESTRICTION-D1**.

---

## 10. Multi-channel moderator (persona 2 — execution plan S075 / S074)

The moderator-of-many persona: one human moderating several channels on this instance, each channel possibly spanning several platforms. This section is the spec for that slice. It is tracked in `SHORTCOMINGS-EXECUTION-PLAN.md` as **S075** (cross-channel awareness: `GET /me/moderation/queue`, attributed notifications, "my channels" home) and **S074** (never act on the wrong channel), with per-platform discovery in **S073**.

> **Built vs not built (2026-09-30).** *Built (Twitch only):* `GET /channels/moderated` reads the caller's moderated channels from Helix (`ITwitchModeratorsApi.GetModeratedChannelsAsync`), `POST /channels/moderated/{twitchBroadcasterId}/enter` switches into one, and `ChannelsController` lazily grants a Moderator membership on onboarded channels the caller moderates. *Not built:* `IModerationDirectoryService.DiscoverModeratedChannelsAsync` and the per-platform (Kick/YouTube/X) discovery (S073), `POST /me/moderation/channels/refresh`, `GET /me/moderation/queue` and `ModeratedChannelQueueDto` (S075), the attributed `DashboardHub` notifications and their aggregate-count invalidation (S075). `ModeratedChannelQueueDto` is therefore not yet in `ApiContractTest` / `server/openapi/v1.json`.

- **Moderated-channel discovery, per platform.** `IModerationDirectoryService.DiscoverModeratedChannelsAsync(Guid userId, CancellationToken ct)` walks every linked `UserIdentity` of the caller and asks that platform's API for the channels the identity moderates (Twitch: Helix `GET /moderation/channels`; Kick/YouTube/X: their equivalent), intersects with local `Channels` (via `PlatformConnection(Provider, ExternalChannelId)`), and upserts `ChannelMembership(ManagementRole=Moderator)` for each hit (the platform's role list is the default source per opt-in/default-deny; the broadcaster may still raise/lower locally). Runs on login and on `POST /me/moderation/channels/refresh`.
- **Cross-channel queue (aggregate).** `GET /me/moderation/queue` → `StatusResponseDto<IReadOnlyList<ModeratedChannelQueueDto>>` with one row per moderated channel: `BroadcasterId`, `ChannelName`, `Platforms` (connected provider keys), `HeldMessages int`, `UnbanRequests int`, `OpenReports int`, `ShieldModeActive bool`, `OldestPendingAt DateTime?`. Platform-JWT self-scoped (no tenant — the caller's own memberships; each count is computed under that channel's tenant scope, Gate-2 `moderation:queue:read` evaluated per channel, channels the caller fails are omitted, never 403 the aggregate). Drill-in uses the existing per-channel §5 routes with the `{channelId}` target (channel-switch tenant targeting).
- **Attributed notifications.** Every held-message / unban-request / report / shield-mode change pushes a `DashboardHub` notification to each moderator's user group carrying `BroadcasterId` + `ChannelName` + `Platform`, so a moderator of many sees which channel (and platform) raised it; the aggregate counts are invalidated on the same events.
- **Action attribution.** Every action a multi-channel moderator takes is recorded on that channel's `ModerationAction.ActorUserId` (their `Users.Id`) and executed on that channel's platform tokens per §3.5 — nothing crosses channels except the shared-ban chain (§3.5).

`ModeratedChannelQueueDto` registers in `ApiContractTest`; `server/openapi/v1.json` refreshed.
