# Moderation, spam defense and raid safety

Bans, timeouts, automod, the action log, spam and bot defense, raid recap and raid defence, mass-ban policy and the safety research conclusions. Each section keeps its old file name.

## moderation

**Subsystem area:** bans, timeouts, automod settings, moderation action log, network-nuke batch + reversal, shared bans, viewer reports.

**Status:** the locked-schema **target** spec; the subsystem is **partly built** and the code departs from it in several places (below). Namespace is `NomNomzBot.*` in every `.cs` file; folders/products are `NomNomzBot.*`.

> **Implementation status (2026-09-30).** The moderation module is live in `server/src/NomNomzBot.{Domain,Application,Infrastructure}/Moderation/` (module-first — every path in this spec is under those folders, not the layer-first `Entities/Moderation`, `Services/Moderation`, `DTOs/Moderation` folders the original text used). Built and serving: ban/timeout/unban/warn/clear-chat, moderator roster, Twitch-relayed shield mode / blocked terms / unban requests / suspicious users, the automod queue, chat filters, the escalation ladder, viewer reports, user notes and history, network nuke, shared bans (both legs), the J.4/J.5 projections, spam defence and trust-and-safety review. Differences that matter are called out in place with **Built today** / **As built** notes. Sections for what is not yet built stay the target; the **Built today** / **As built** notes record the truth. Tracker ids used below: **S-VIEWER-RESTRICTION-D1**, **S-CHATFILTER-HOLD**, **S-MOD-PIPELINE-ACTIONS**.

**Grounding:**
- Locked schema — Domain J (Moderation), tables J.1–J.11; cross-cut O.8 `ModerationAuditLog`. `.claude/docs/design/2026-06-16-database-schema.md`.
- Stack — `.claude/docs/design/2026-06-16-stack-and-dependencies.md` (EF Core 10, hand-rolled Helix, `Microsoft.Extensions.Http.Resilience`, profile adapters).
- Decisions — `.claude/docs/design/2026-06-16-decisions-resolved.md` (binding here: federation is feature-gated; the profile-adapter posture is the design).

#### Binding conventions applied here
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

### 1. Entities (locked-schema, this subsystem owns)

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

### 2. Domain events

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
> evaluate cannot stop one appearing (`moderation.md` SD12). `Hold` is therefore valid only for
> (a) Twitch's **own** AutoMod queue, where Twitch held the message and we approve/deny it via
> `ManageHeldAutoModMessageAsync`, and (b) surfaces **we** publish — overlays, TTS, song requests,
> bot output. A channel-authored filter on platform chat that sets `Action=Hold` **degrades to
> `Delete` plus a review-queue entry**, and the editor says so rather than implying interception
> we do not have.

> **`ChatFilterAction.Escalate`:** a `ChatFilter` (J.6) with `Action=Escalate` does **not** apply a fixed action — it defers to the per-channel escalation ladder, which decides warn/timeout/ban by the subject's running offense count (`IModerationEscalationService`, §3.11 below).

### 3. Service interfaces

**As built, every moderation service interface lives in `NomNomzBot.Application/Moderation/Services/`** (namespace `NomNomzBot.Application.Moderation.Services`) — including `IModerationService` — with implementations in `NomNomzBot.Infrastructure/Moderation/`. (The design text put the new interfaces in `NomNomzBot.Application.Services.Moderation` and left `IModerationService` at `NomNomzBot.Application.Services`.) Sibling interfaces that exist beyond the ones specified below: `IChatFilterService`, `IModerationHistoryService`, `INetworkBlockService`, `IOperatorNetworkBanService`, `IOperatorMessageDeleter`, `ISpamDefenseService`, `ITrustSafetyReviewService`. `IAutoModConfigService`, `IUserContextService`, `IChatControlService` and `IModerationDirectoryService` do **not** exist: their duties are folded into `IModerationService` (still `string`-keyed, see the reconciliation note above) and the controllers. Each interface = one responsibility. All take `Guid broadcasterId` (widened) and `CancellationToken` last.

#### 3.1 `IModerationService` — direct mod actions (EXTEND existing)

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

#### 3.2 Automod settings and chat filters — as built

There is no `IAutoModConfigService` and no `AutoModConfig` (J.7) table. Chat filters (J.6) are served by `IChatFilterService` (`ChatFiltersController`). The Twitch-native automod level, blocked terms and Shield Mode are relayed by `ModerationController` (`/automod/twitch`, `/blocked-terms`, `/shield`; §5). Blocked terms push through Helix `POST/DELETE /moderation/blocked_terms` (scope `moderator:manage:blocked_terms`).

#### 3.3 `IModerationQueueService` — unified action queue (J.1)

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

#### 3.4 `INetworkNukeService` — cross-channel mass ban + reversal (J.2a)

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

#### 3.5 `ISharedBanService` — shared-chat ban propagation + trust list (J.9/J.9a)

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

#### 3.6 `IViewerReportService` — viewer reports + evidence (J.8/J.8a)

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

#### 3.7 User context — as built

There is no `IUserContextService`. Notes (J.3), history (J.4) and trust (J.5) are served by `IModerationService`, `IModerationHistoryService` and `ModerationController` (`/users/{userId}/context`, `/users/{userId}/notes`, `/notes/{noteId}`; §5). The context read aggregates pinned and recent notes, the J.4 counts, J.5 trust and heat, recent actions and the bot-side standings (J.12). Note content is `[PII-scrub]`.

#### 3.8 `IModerationProjectionService` — rebuildable projections (J.4, J.5)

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

#### 3.9 Chat and channel controls — as built

There is no `IChatControlService`. Chat settings, announcements and Shield Mode are Helix-relayed (Twitch is the system of record) on the controllers listed at the top of §5. Scopes, all progressive (`TwitchScopeRequirements`, `twitch-helix.md` §9): chat settings `moderator:manage:chat_settings`, announcements `moderator:manage:announcements`, Shield Mode `moderator:manage:shield_mode`, the bot's own chat color `user:manage:chat_color` (bot identity). The built events are `ShieldModeBeganEvent` / `ShieldModeEndedEvent` and `ChatSettingsUpdatedEvent`. The `AutoModConfigs.ShieldModeActive` cache column is not built.

#### 3.10 Directory writes — as built

There is no `IModerationDirectoryService`; its one open method, `DiscoverModeratedChannelsAsync`, is planned in §10. As built, VIP add/remove is `/community/{userId}/vip`, moderator add/remove is `/moderators`, unban requests are `/unban-requests` and suspicious users are `/suspicious` (§5). Unban requests, blocks and suspicious-user treatment are **Twitch-owned state**: moderation relays the Helix call and persists no Domain-J table for them. Approving an unban request lifts the ban through the J.2 reversal path. Suspicious-user detection arrives through EventSub `channel.suspicious_user.*` (owned by the EventSub subsystem).

#### 3.11 `IModerationEscalationService` — auto-mod escalation ladder (J.10/J.11)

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

### 4. DTOs / contracts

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

### 5. Controller endpoints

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

### 6. Pipeline actions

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

### 7. DI registration

In `NomNomzBot.Infrastructure/DependencyInjection.cs`. **As built, the moderation services are bound by the `*Service` naming-convention scan (`AddServicesByConvention`), event handlers by the `IEventHandler<>` scan, and pipeline actions by the `ICommandAction` scan** — no explicit registration lines. Services are **Scoped** (per-request, DbContext-bound) except the stateless calculator. The automod path is `AutoModerationHandler`, an `IEventHandler`. Profile-adapter variants are selected by `DeploymentProfile`/`App__DeploymentMode` exactly as the cache/bus/executor adapters.

**Deployment-profile adapter variants** (selected in the `App__DeploymentMode` switch, mirroring the existing DB/cache/bus/executor adapters):

| Capability | lite (self-host) | full / SaaS |
|-----------|------------------|-------------|
| Same-channel cross-platform fan-out (ban/timeout on every platform connection of the channel) | always on, in-process | always on, in-process |
| Shared-ban cross-instance delivery (`ISharedBanService` outbound + inbound) | in-process `IEventBus` locally; federation outbound only to configured trusted peers (`WebSocketRemoteEventBus` + mTLS `/federation/inbound`, `federation-oidc.md` §7) | federation event-bus (signed `SharedChatBanIssuedEvent` over `RedisRemoteEventBus` + `FederationPeers`) |
| Network-nuke fan-out target resolution | channels in the local DB the actor mods | local DB; cross-instance partner legs only via federation when enabled |
| Held-message expiry sweep (`IModerationQueueService.ExpireStaleAsync`) | `BackgroundService` + `PeriodicTimer` (single-instance safe) | same, behind `IRunOnceGuard` (no double-fire on multi-node) |

The core service interfaces have **one implementation each** regardless of profile (they call profile-agnostic abstractions: `ITwitchHelixClient`, `IEventBus`, `IUnitOfWork`); only the federation/sweep edges are adapter-swapped, so no second impl set is needed. `IModerationEscalationService` is likewise profile-agnostic (pure DB + `IModerationService` delegation).

### 8. Dependencies (from the stack doc)

This subsystem uses **only second-party + already-present** packages — **zero new third-party deps**:

- **Microsoft.EntityFrameworkCore 10.0.9** (+ provider via adapter: `Microsoft.EntityFrameworkCore.Sqlite` lite / `Npgsql.EntityFrameworkCore.PostgreSQL` SaaS) — all J.* persistence, soft-delete + tenant **named query filters** (EF10), `[VC:JSON]` converters on `ChatFilters.Terms`/`LinkPolicyJson`, `AutoModConfigs.CategoryLevelsJson`, `ModerationAuditLog.MetadataJson` via hand-rolled `ValueConverter<T,string>` + `ValueComparer` (Newtonsoft.Json per schema §1.4).
- **`ITwitchHelixClient`** (hand-rolled typed Helix client; uses **Microsoft.Extensions.Http.Resilience 10.7.0** + custom rate-limit `DelegatingHandler`) — ban/unban/timeout/delete-message/banned-list + the `ITwitchModerationApi`/`ITwitchChannelsApi` legs this subsystem drives: warn, automod held-message ALLOW/DENY, blocked-terms CRUD, VIP add/remove, moderator remove, unban-requests, blocks, suspicious-users, plus chat-settings/shield-mode/announcements/chat-color + Twitch-native automod level (`twitch-helix.md` §3.2/§3.3). No `TwitchLib`.
- **`IEventBus`** (in-process `EventBus` lite / thin `RedisEventBus` over StackExchange.Redis **2.13.17** SaaS) — domain events incl. cross-instance `SharedChatBanIssuedEvent`.
- **Background processing** — in-box `BackgroundService` + `PeriodicTimer` for the held-message TTL sweep; `IRunOnceGuard` (no-op lite / `pg_try_advisory_lock` SaaS) for multi-node.
- **In-box `System.Security.Cryptography`** — only indirectly, via the token vault behind `ITwitchHelixClient`; this subsystem holds no `[PII-shred]` columns of its own (Twitch ids are `[PII-hash]`, content is `[PII-scrub]` — row-level scrub, not crypto-shred).
- **Validation** — in-box **.NET 10 `AddValidation()`** source generator on request records; async/uniqueness rules in the service layer returning `Result<T>`.
- **Existing `TrustScoreCalculator`** (1st-party, `NomNomzBot.Domain.Trust`) — reused by `IModerationProjectionService.RecomputeTrustAsync`; **not** re-implemented.
- **Testing** — xunit.v3 3.2.2, NSubstitute 5.3.0, AwesomeAssertions 9.4.0; SQLite in-memory for service tests; Testcontainers Postgres only for the RLS-isolation subset (cross-tenant IDOR on `/moderation/*`).

### 9. Decisions (resolved)

1. **Authorization is the canonical Gate-2 — no moderation-local mechanism.** Every §5 endpoint gates via `IActionAuthorizationService.AuthorizeActionAsync(userId, channelId, actionKey)` against its `moderation:*` `ActionDefinitions` (B.3) row, resolved through `IRoleResolver` (`roles-permissions.md` §0/§3.3). This is a hard **dependency** on the roles/permissions subsystem, not an interim or parallel attribute — the `moderation:*` action keys listed in §5 are that subsystem's seed catalog for this domain.

2. **"Active Shared Chat session" verification source.** `ISharedBanService.ApplyInboundSharedBanAsync` reads active-session state from an EventSub-owned shared-chat session projection; moderation only consumes it. Twitch exposes shared-chat session state via EventSub `channel.shared_chat.begin`/`channel.shared_chat.update`/`channel.shared_chat.end`; the EventSub/Twitch subsystem persists current session membership as a one-row-per-active-session projection (`SharedChatSessions`) that this subsystem queries at apply time. That projection is **not** part of Domain J — it is owned by the EventSub/Twitch subsystem, and moderation's only coupling to it is the read at `ApplyInboundSharedBanAsync`. This is a **dependency** on the EventSub subsystem owning and populating that projection.

3. **Bot-side restriction tiers (muted / shadowbanned / blacklisted).** `ChannelViewerRestriction` (J.12, renamed from `ChannelModerationStanding`) is the graduated bot-side ignore axis; an absent row means normal, and the broadcaster can never be assigned a restriction. **Semantics:** `muted` — the bot ignores the user's interactions (commands, chat triggers, session-first-message welcome, poll votes, giveaway keyword entries, chat currency/engagement earning; chat song requests are covered because they are commands) while their chat still displays, persists, and folds into analytics. `shadowbanned` — everything `muted` does, PLUS the user's lines are excluded from bot-driven public overlay surfaces (the overlay event filter never pushes them). `blacklisted` — the user's chat events are DROPPED at the publisher seams (Twitch EventSub translation, the YouTube live-chat poll publisher, the Kick webhook ingest) before the bus fan-out: no persistence, no dashboard display, no feature sees them. **Enforcement placement:** blacklist at the 3 publishers; mute/shadowban as a guard at the top of the 4 feature subscribers (`ChatMessageHandler`, `ChatEarningHandler`, `EngagementChatActivityHandler`, `GiveawayKeywordListener`) reading a per-channel in-memory restriction map on `ChannelContext` (keyed by `Users.Id`, loaded by `ChannelRegistry`, invalidated on restriction writes; the publishers resolve the inbound platform identity to `Users.Id` via `IUserIdentityService.ResolveUserAsync` before the lookup) — never a per-message DB read; shadowban's overlay exclusion lives in the overlay event filter. **Separation from platform-native:** platform-native ban/timeout remain the only platform-visible punishments; bot-side restriction never calls a platform API. A restriction is per human (D1): a mute applies to the same human's Twitch, Kick, YouTube and X identities on every platform connection of the channel. Every restriction write's audit is a SYSTEM `UserNote` (J.3) riding the existing notes surface — no new domain event. **Built today:** the code enforces the same three tiers per **platform identity** through `ChannelModerationStanding` (`(BroadcasterId, Provider, raw platform UserId)`), set with `POST /moderation/users/{userId}/standing`; the per-human `ChannelViewerRestriction` keyed on `Users.Id` that this decision specifies is the D1 target — **S-VIEWER-RESTRICTION-D1**.

### 10. Multi-channel moderator (persona 2 — execution plan S075 / S074)

The moderator-of-many persona: one human moderating several channels on this instance, each channel possibly spanning several platforms. This section is the spec for that slice. It is tracked in `SHORTCOMINGS-EXECUTION-PLAN.md` as **S075** (cross-channel awareness: `GET /me/moderation/queue`, attributed notifications, "my channels" home) and **S074** (never act on the wrong channel), with per-platform discovery in **S073**.

> **Built vs not built (2026-09-30).** *Built (Twitch only):* `GET /channels/moderated` reads the caller's moderated channels from Helix (`ITwitchModeratorsApi.GetModeratedChannelsAsync`), `POST /channels/moderated/{twitchBroadcasterId}/enter` switches into one, and `ChannelsController` lazily grants a Moderator membership on onboarded channels the caller moderates. *Not built:* `IModerationDirectoryService.DiscoverModeratedChannelsAsync` and the per-platform (Kick/YouTube/X) discovery (S073), `POST /me/moderation/channels/refresh`, `GET /me/moderation/queue` and `ModeratedChannelQueueDto` (S075), the attributed `DashboardHub` notifications and their aggregate-count invalidation (S075). `ModeratedChannelQueueDto` is therefore not yet in `ApiContractTest` / `server/openapi/v1.json`.

- **Moderated-channel discovery, per platform.** `IModerationDirectoryService.DiscoverModeratedChannelsAsync(Guid userId, CancellationToken ct)` walks every linked `UserIdentity` of the caller and asks that platform's API for the channels the identity moderates (Twitch: Helix `GET /moderation/channels`; Kick/YouTube/X: their equivalent), intersects with local `Channels` (via `PlatformConnection(Provider, ExternalChannelId)`), and upserts `ChannelMembership(ManagementRole=Moderator)` for each hit (the platform's role list is the default source per opt-in/default-deny; the broadcaster may still raise/lower locally). Runs on login and on `POST /me/moderation/channels/refresh`.
- **Cross-channel queue (aggregate).** `GET /me/moderation/queue` → `StatusResponseDto<IReadOnlyList<ModeratedChannelQueueDto>>` with one row per moderated channel: `BroadcasterId`, `ChannelName`, `Platforms` (connected provider keys), `HeldMessages int`, `UnbanRequests int`, `OpenReports int`, `ShieldModeActive bool`, `OldestPendingAt DateTime?`. Platform-JWT self-scoped (no tenant — the caller's own memberships; each count is computed under that channel's tenant scope, Gate-2 `moderation:queue:read` evaluated per channel, channels the caller fails are omitted, never 403 the aggregate). Drill-in uses the existing per-channel §5 routes with the `{channelId}` target (channel-switch tenant targeting).
- **Attributed notifications.** Every held-message / unban-request / report / shield-mode change pushes a `DashboardHub` notification to each moderator's user group carrying `BroadcasterId` + `ChannelName` + `Platform`, so a moderator of many sees which channel (and platform) raised it; the aggregate counts are invalidated on the same events.
- **Action attribution.** Every action a multi-channel moderator takes is recorded on that channel's `ModerationAction.ActorUserId` (their `Users.Id`) and executed on that channel's platform tokens per §3.5 — nothing crosses channels except the shared-ban chain (§3.5).

`ModeratedChannelQueueDto` registers in `ApiContractTest`; `server/openapi/v1.json` refreshed.

## spam-defense

Status: **built and wired; only the cross-instance signature network (S-SPAM-NETWORK) is open** (design settled 2026-08-23)
Sibling spec: `moderation.md` (this spec extends it; it does not replace it)

**Design ledger — complete.** Decisions SD0–SD12 settled; L0–L5 specced; seed corpus built
(`data/spam-seed-corpus.md`); configuration surfaces specced (§6); moderation retraction merged
into `widgets-chat.md` §2a and `voice-sound.md` §3.4a; structural and consistency passes run.

**As-built status (2026-09-30).**

- **Built and wired on the live chat path** (`SpamDefenseHandler` → `ISpamDefenseService.EvaluateAsync` →
  `SpamCorrelationService` → `SpamEnforcementExecutor`):
  - L0 normalizer (`MessageNormalizer`).
  - L2 content signals (`ContentSignals`) — cosmetic abuse, intra-token script mixing, corpus match,
    near-duplicate, malicious link, promo shape and **selling-audience**.
  - L3 campaign correlation with exoneration and reversal (`SpamCorrelationService`, `CampaignCohort`,
    `SpamCampaignReversalExecutor`).
  - L4 trust tiers and the capability ladder (`TrustTierLadder`, the SD8/SD11 ceilings).
  - L5 enforcement with dry run (`SpamEnforcement`, `SpamEnforcementExecutor`).
  - The local signature store (`SpamSignature`: quarantine, corroboration, curated-skips-quarantine,
    withdrawal), the per-channel policy (`SpamDefensePolicy`) and the platform defaults, and the dashboard
    routes for policy, detections, campaigns and overturn (`SpamDefenseController`,
    `AdminSpamDefenseController`).
- **Also built and wired:** the follow-bot block track (`FollowBotSweepService` → `FollowBotTrack.Examine`, per-account blocks in `FollowBotBlock`), hate-raid lockdown (`LockdownService`, persisted `LockdownWindowRecord`, `LockdownExpiryWorker`, engage/end routes in `SpamDefenseController`), L1 account risk (`SpamDefenseService` calls `AccountRisk.Assess`), and the seed corpus as `Curated` signatures.
- **Open:** **S-SPAM-NETWORK** (signature subscribe/contribute across instances; blocked on a NoMercy signature service that does not exist).

§9 Build Order lists the steps; the state of each is annotated there.

Defends every channel against the automated-spam economy that plagues Twitch and its
siblings: chat-promo bots, follow bots, view bots, and hate raids. The reference bar is
`Sery_Bot` — matched on capability, exceeded on transparency and operator control.

### 1. Problem

Three distinct attacks, commonly conflated:

| Attack | Shape | Correct response |
|---|---|---|
| **Chat promo spam** | An account joins, posts one promo message ("best viewers on the stream — TG @…"), leaves | Delete + ban. It will never chat again. |
| **Follow / view bots** | Thousands of accounts follow or lurk; they never chat | **Block**, not ban. A ban on an account that never speaks is wasted API budget and pollutes the ban list. |
| **Hate raid** | 50–500 accounts arrive in seconds, each posting slur/harassment content | Lockdown **first** (SD0), then ban each account on its own evidence (SD9) — never the cohort as a set. |

#### 1.1 Why a word list loses

The observed real message that motivated this spec rendered as:

```
VI EWERS ON THE STREAM  STREAM_PROMOTION_BOT  TG
```

Pure ASCII. A blocklist entry for `viewers` does not match `VI EWERS`. The evasion families
in active use:

| Family | Example | Beats |
|---|---|---|
| Word splitting / injection | `VI EWERS`, `v.i.e.w.e.r.s` | substring match |
| Combining diacriticals | `B̟est`, `vie̟wers` (U+0300–U+036F) | substring match, most regex |
| Zero-width / invisible | `vie<ZWSP>wers` (U+200B–200D, U+FEFF, U+2060, U+E0000–E007F tag chars) | everything naive |
| Homoglyph substitution | Cyrillic `о`/`а`/`е`, Greek `ο`, fullwidth `ｖｉｅｗｅｒｓ` | substring match |
| Alt alphabets | Unicode math bold/script/monospace ranges | substring match |
| Leetspeak | `v13w3r5` | substring match |
| Link mutation | `t.me∕x`, `bit␣ly/x`, unicode dot U+2024 | link regex |

Each is cheap for the attacker and each defeats a filter written for the previous one. The
answer is therefore **not a longer blocklist**. It is normalization plus signal fusion plus
earned capability.

### 2. Decisions

| # | Decision |
|---|---|
| **SD0** | **A legitimate viewer is never punished. This governs every other decision here.** Where confidence is imperfect, the system acts on **the room, not the person** — it tightens the platform's own chat rules for everyone, reversibly, instead of punishing an individual it is not certain about. Tightening a room inconveniences people for minutes; a wrong ban costs someone a community. When those two trade off, the room loses every time. Any rule below that would punish an individual on imperfect confidence is wrong, and SD0 wins. |
| **SD1** | **Split enforcement by confidence.** High-confidence signals act immediately (ban/timeout/block), logged with one-click mod undo. Medium confidence — an unearned capability, a promo shape without a corpus hit — is a **reversible delete queued for mod review** and never touches the account. Subject to the SD8/SD11 ceilings, which cap what any confidence may do to someone with standing. |
| **SD2** | **Three charset tiers, not one gate.** Cosmetic-abuse characters are blocked at every tier for everyone; homoglyph script-mixing is detected within a token; whole non-Latin scripts are trust-gated per-channel, **default OFF**. |
| **SD3** | **Curated + earned-trust signature network.** Every instance may subscribe read-only. Contribution requires an earned reporter-trust score or NoMercy curation. Poisoning the feed must not be a viable attack. |
| **SD4** | **One subsystem.** Chat spam, follow/view-bot detection, and hate-raid burst detection ship in the same spec — they share the trust model, the account-risk scorer, the signature feed, and the action pipeline. |
| **SD5** | **Local-only is fully functional.** Every layer except the network feed works with zero NoMercy infrastructure. A self-hosted instance that never phones home is still protected. The network is an accelerator, never a dependency. |
| **SD6** | **Default-deny on capabilities, default-allow on chatting.** A brand-new anonymous account may always speak plain text. It may not, until it earns it, post links, mention crowds, or use exotic character classes. |
| **SD7** | **Every action is explainable.** Each enforcement records the normalized text, the signals that fired, their weights, and the resulting score. No black-box bans. |
| **SD8** | **Established regulars are immune — absolutely.** A long-term active participant is **never** auto-actioned by this subsystem, at any confidence, by any signal, from any source. The engine may flag for a human; it may not delete, hold, time out, ban, or block. This is a hard invariant, not a high threshold. |
| **SD9** | **Presence is never an offence.** No account is ever actioned for being silent, for being new, or for arriving at the same moment as an attack. Every action requires a signal *that account itself* produced. Bursts and spikes select a **window to scrutinise**, never a set to punish. |
| **SD10** | **Account risk multiplies, it never adds.** Score = content signal × account-risk coefficient, so zero content signal is zero score whatever the account looks like. Nobody is ever actioned for *what they are* — only for *what they said*. The two marks that describe silence are pinned at ×1.0 and move nothing (§L1.1). |
| **SD11** | **Standing is portable, and positive evidence outranks negative.** A viewer who is a mod or VIP anywhere, subscribed anywhere, or carrying real watch time on this instance is **semi-trusted by default** and cannot be auto-banned or auto-timed-out — the engine may delete and flag, a human decides the rest. Positive standing is checked **first**, and it can zero a risk coefficient outright (§L1.2). |
| **SD12** | **We are not the chat host — a message cannot be held.** Twitch, YouTube, Kick and X publish the message the instant it is sent. Our only pre-emptive lever is the platform's *own* controls (blocked terms, AutoMod, followers-only, slow, Shield Mode); everything else is reaction. `Hold` exists only on surfaces we publish ourselves (§L5.1). |

### 3. Architecture

Six layers. Each is independently testable and independently disableable.

```
chat.message ──> L0 Normalizer ──> L1 Account Risk ──> L2 Content Signals
                                                             │
                            L3 Correlation <─────────────────┤
                                    │                        │
                                    └──> L4 Scorer ──> L5 Enforcement
                                              ▲
follow / raid / join events ──> Burst Detector┘
```

#### L0 — Normalizer

The foundation. Every layer above it consumes normalized text, so every layer gets evasion
resistance for free. Produces a `NormalizedMessage` carrying both forms plus the audit of
what was stripped.

Pipeline, in order:

1. **Unicode NFKD decompose** — separates base characters from combining marks; folds
   fullwidth, math-alphanumeric, and compatibility forms to ASCII.
2. **Strip category Mn** (non-spacing marks) — kills `B̟est` → `Best`.
3. **Strip invisibles** — Cf (format) category, ZWSP/ZWNJ/ZWJ/BOM/word-joiner, RTL/LTR
   overrides, U+E0000–E007F tag block, and Unicode whitespace that is not U+0020.
4. **Homoglyph fold** — map confusable non-Latin codepoints to their Latin skeleton using the
   Unicode `confusables.txt` skeleton algorithm (UTS #39). Record *which* tokens were mixed-script
   before folding — that record is itself a signal (§L2).
5. **Casefold + de-leet** — lowercase; `0→o 1→i 3→e 4→a 5→s 7→t @→a $→s`.
6. **Collapse** — runs of the same character to two (`heeeeey` → `heey`); then strip all
   non-alphanumerics and all whitespace to produce the **match skeleton**.

`VI EWERS ON THE STREAM` and `vie̟wers оn thе ѕtream` both reduce to `viewersonthestream`.
One corpus entry now covers both, and every future respacing of it.

**The normalizer never mutates the message shown in chat.** It exists only to decide.

#### L1 — Account Risk

Account properties, cached per user per channel.

| Mark | Multiplier |
|---|---|
| Account age < 7d / < 30d / < 6mo | ×1.6 / ×1.3 / ×1.1 |
| Not following, or following < 24h | ×1.2 |
| Default profile (no avatar, empty bio, zero streams) | ×1.15 |
| Username matches generated-handle pattern (`word` + 4–8 digits, or high-entropy) | ×1.4 |
| First message ever in this channel | **×1.0 — a mark, never a multiplier** |
| Zero chat history across this instance's channels | **×1.0 — a mark, never a multiplier** |

##### L1.1 — L1 multiplies, it never adds (the lurker's-first-word rule)

**Final score = ContentSignalScore × AccountRiskMultiplier.** L1 is a *coefficient*, and there is
no additive path from it into the score. The consequence is the point:

> **Content signal of zero × any multiplier = zero.** An account with every risk mark on it,
> saying something ordinary, scores zero and is not evaluated further.

An account cannot be actioned for *what it is*. Only for *what it said*. L1 decides how hard a
suspicious message is judged; it can never make an unsuspicious one suspicious.

The two marks pinned at ×1.0 are the ones that describe **silence**, and they are deliberately
inert. "First message ever" and "no chat history" are the definition of a lurker finally speaking
— the single most sympathetic person in the channel, and under any additive scheme the one who
stacks two mediums for the crime of having been quiet. They are recorded, they show in the mod's
explanation, and they move nothing. A ten-year lurker's first word is scored exactly like a
regular's thousandth.

They earn their keep in one place only: **corroboration**. Where a content signal has *already*
fired, they can raise a Low to Medium — which per SD1 means a reversible delete queued for review,
not an action against the account. Silence never bans anyone.

##### L1.2 — Positive standing, checked first (SD11)

Risk marks describe what we *don't* know about someone. Standing describes what we *do*. Standing
is evaluated **before** risk, and it wins.

| Positive evidence | Effect |
|---|---|
| Moderator or VIP in **any** channel on this instance | → **Semi-Trusted** |
| Moderator or VIP on the platform, observed via the network feed | → **Semi-Trusted** |
| Subscriber / member anywhere on this instance | → **Semi-Trusted** |
| ≥ 10h watch time in this channel | → **Semi-Trusted** |
| ≥ 25h watch time across this instance's channels | → **Semi-Trusted** |
| Partner / affiliate / verified account | risk coefficient → ×1.0 |
| Account ≥ 2y **with** genuine activity (streams, follows, history) | risk coefficient → ×1.0 |

**Semi-Trusted is a floor, not a score.** Reaching it means:

- **No automated ban. No automated timeout. Ever.** The engine's ceiling for a Semi-Trusted viewer
  is *delete the message and flag it*. A human decides everything past that.
- Risk coefficient is forced to ×1.0 — no account-shape mark can weigh against them.
- They are excluded from every cohort action and every burst sweep.
- Network signatures can flag them; nothing more.

Someone who moderates three other channels is not a spam bot. Someone with forty hours of watch
time here is not a throwaway. Punishing either automatically is the exact failure SD0 exists to
prevent, and no accumulation of suspicion is allowed to get there.

**Watch time is ours, and it is the strongest signal we own.** No public list has it, Sery_Bot
cannot see it, and it is nearly impossible to fake at scale — a bot farm would have to genuinely
watch. It is what lets us extend trust to a viewer who has never typed a word, which is precisely
the person every other system gets wrong.

**The network carries standing both ways (extends SD3).** Most anti-spam networks share only who
is bad. Ours shares who is *good* — cross-channel mod/VIP/sub standing and corroborated
legitimacy — because a shared bad-list makes false positives contagious, while a shared good-list
makes them rarer everywhere at once. Positive entries need no quarantine; they can only ever
reduce enforcement.

#### L2 — Content Signals

Evaluated against the L0 skeleton.

- **Cosmetic-abuse presence** — any codepoint stripped in L0 steps 2–3, judged **positionally**.
  Per **SD2** this fires as a standalone high-confidence signal, because there is no legitimate
  reason to put a zero-width joiner between the letters of a word. *(As-built correction,
  S-SPAM-4: there IS a legitimate reason to put one between two EMOJI — every family, skin-tone and
  profession sequence on the Windows emoji keyboard is a ZWJ sequence, as is every variation
  selector. The per-character test fired on all of them. A format character adjacent to an emoji is
  therefore not a signal. Stripping stays unconditional; only the signal is context-aware, because
  only the signal can hurt somebody.)* It is still bounded by the standing ceilings: Established → flag only
  (SD8), Semi-Trusted → delete + flag (SD11). "At every tier" means every *earnable* tier, never an
  override of the immunities.
- **Intra-token script mixing** — a single token containing codepoints from two scripts
  (`ѕtream`: Cyrillic ѕ + Latin). Near-zero false-positive rate; explicitly **not** the same as
  a message being wholly in another script.
- **Corpus match** — exact skeleton hit against the local + subscribed signature corpus.
- **Near-duplicate** — Jaccard similarity over the **sets of character 4-shingles** of the skeleton
  (`ContentSignals.Shingles` / `ContentSignals.Similarity`: shared 4-character runs ÷ all distinct 4-character runs);
  **≥ 0.6** (`NearDuplicateSimilarity`, `0` disables) against any corpus entry. Catches the next mutation of a
  known campaign before anyone reports it. Why the shingle sets are compared directly rather than fingerprinted:
  chat messages are ~30 characters, far too little input to settle a 64-bit fingerprint. Measured on the seed
  corpus, a two-character mutation of a campaign scores **0.73** and above, while unrelated chat scores
  **0.00–0.16** — including messages that share a whole word with the campaign — so 0.6 has a wide margin on both
  sides.
- **Link policy** — links extracted from the *skeleton* (so `t.me∕x` and `bit␣ly/x` are seen),
  checked against per-channel allow/deny plus the network's malicious-domain set.
- **Promo shape** — contact-handle patterns (`@handle`, `t.me/`, `discord.gg/`), price/offer
  vocabulary, and imperative CTAs.
- **Selling-audience** — an audience for sale (`viewers`, `followers`, `primes`, `prime subs`, `view bots`,
  `follow bots`) next to a **storefront domain**, including the spaced-out forms these campaigns use to slip past
  link filters (`twitchstar .com`, `growfast (.) net`, `name [.] shop`, `name dot com`). It is the viewbot-seller
  campaign's own shape and is **high-confidence on its own**, with no corpus or deny list needed — a campaign
  nobody has reported yet is still recognised. It is deliberately narrow: `subs`, `views` and `chatters` are not
  in the product list (real viewers say those); a link to a mainstream platform (`twitch.tv`, `youtube.com`,
  `kick.com`, the streamer tools, …) or to the channel's own allowed domain never carries it; and a storefront
  with no audience word beside it, or an audience word with no storefront, does not fire. Read from the raw text
  (the skeleton has lost the punctuation the spaced-out forms rely on).
- **Audience pitch** — a selling word (`best`, `cheap`, `buy`) followed within two words by `viewers`,
  `followers`, `primes`, `view bots` or `follow bots`, read from the folded text so accents and look-alike
  letters do not hide it. No link is needed. Alone it only flags (Low), and it never counts as a second weak
  signal, because it shares its words with the promo shape.
- **The newcomer pitch rule** (Stoney, 2026-11-28) — the service raises an audience pitch to High and *certain*
  (acted on at once, like the selling-audience advert) when all of these are true: the sender has no earned
  standing (below Semi-Trusted), has no other saved chat message in this channel, no incoming raid notice was
  saved for the channel in the last 10 minutes, and the channel did not save dry run on purpose. The raid is
  read from the saved chat notice, so the rule also works in a channel the bot only moderates. The raiders are
  approximated by time: Twitch does not say who came with a raid.
  Known risk: a real first-time viewer who praises with these words in this order ("what the best viewers")
  is banned. In a channel with no saved chat history, every chatter is a first-time chatter.
- **Caps / emote-only / wall-of-text** — retained from the existing chat-filter path (`ChatFilterService`,
  applied by `AutoModerationHandler`).

#### L3 — Correlation

Cross-message and cross-channel, over sliding windows.

- **Campaign** — N distinct accounts posting messages within the L2 near-duplicate threshold of
  each other inside M seconds (same instrument as L2 — 4-shingle Jaccard similarity). Qualifies the cohort as a whole, then actions each member on their own
  evidence (SD9), never as a set.
- **Cross-channel campaign** — the same, observed across channels on this instance (and, when
  subscribed, across the network). This is what turns one channel's catch into everyone's
  immunity.
- **Join burst** — abnormal chatter-join rate vs. the channel's own rolling baseline.
- **Follow spike** — follow rate exceeding the channel's baseline by a configurable factor.
  Feeds the follow-bot track, which **blocks** rather than bans (SD4, and Sery_Bot's rationale:
  a ban on a silent account is wasted work). *(Built and wired: `FollowBotSweepService`.)*

Baselines are per-channel and self-calibrating. A 50-viewer channel and a 50 000-viewer channel
must not share a threshold.

##### L3.0 — A campaign is a cohort of strangers (SD0)

Correlation is the most dangerous layer in this design, because **a beloved community copypasta
and a coordinated spam campaign are the same shape**: many accounts, near-identical text, tight
window. Hype spam, raid greetings, an inside joke everyone pastes, a "GG" wall after a clutch —
all of them trip a naive campaign detector, and the cost of getting it wrong is mass-banning the
most enthusiastic people in the room.

So a campaign is not defined by the message. It is defined by **who is sending it**:

> **A cohort is a campaign only when at least 80% of everyone posting the skeleton has no positive
> standing (§L1.2).** If regulars, subs, mods-elsewhere, or viewers with watch time are pasting it,
> it is community behaviour, and it is not a campaign — no matter how identical the text.

Two different sets, and conflating them is the classic error:

| Set | Who is in it | Purpose |
|---|---|---|
| **Qualification set** | **everyone** who posted the skeleton in the window, standing or not | decides *whether* this is a campaign |
| **Action set** | qualification set **minus** every Semi-Trusted and Established member | decides *who* can be acted on |

Standing viewers count toward qualification — that is exactly how they vouch for the phrase — and
are then excluded from action by SD11. A standing viewer can never be punished by a campaign, and
can always exonerate one.

- A cohort failing the threshold produces **no action at all** — not a downgraded one. It is
  recorded as `community_pattern` for the mod feed, and the skeleton is *not* added to the corpus.
- A cohort passing it still actions each member on their own evidence (SD9), never as a set.

##### L3.0.1 — Strangers start, regulars join: the exoneration window

The live case, and the one that decides whether this system is safe: twenty no-standing accounts
post a phrase, it qualifies at 100%, actions fire — and *then* the regulars pile in, because it
was a joke, a raid greeting, or the community mocking the spam.

**A cohort's verdict stays open for the life of its window, and it can only ever soften.**

| | |
|---|---|
| **Qualify** | ≥ 80% no-standing, minimum 5 distinct accounts |
| **De-qualify** | drops below **65%** — a hysteresis band, so a cohort hovering at the line cannot flap |
| **Window** | 10 minutes from first match, extended by each new match, capped at 30 |
| **Direction** | one-way. A cohort that de-qualifies never re-qualifies within its window. |

On de-qualification the system **reverses itself**, because the premise the actions rested on no
longer holds:

1. All further action stops immediately.
2. Every timeout and ban this campaign issued is **automatically undone** — untimeout, unban —
   and each reversal is logged with the campaign as its cause.
3. Deleted messages stay deleted (cheap, and a mod restores in one click), but the whole batch
   lands in the review queue flagged `campaign_dequalified`.
4. The skeleton is **removed** from the local corpus and withdrawn from any pending network
   contribution.
5. The operator is alerted, with the reason: *"N regulars joined this pattern; it is not spam."*

Reversal is automatic, not a suggestion. Waiting for a mod to notice means someone stays banned
through the rest of the stream for laughing along, which is the failure SD0 exists to prevent.

**The tuning knob is a real trade-off, and it is the operator's to make.** Requiring a 30-second
head start before acting makes exoneration nearly always beat the ban, at the cost of thirty
seconds of visible spam. Acting instantly catches the spam but leans on reversal. Both are honest;
the delay is `ActionDelaySeconds` in §6, defaulting to **8 seconds** — long enough for a regular
to react, short enough that the room does not fill.

**Channel-benign learning.** A skeleton repeatedly posted by standing viewers in a channel is
marked benign **for that channel** and stops contributing to correlation there. Communities get to
have catchphrases, and the system learns them instead of fighting them. Benign marks are
channel-local and are **never** contributed to the network — one channel's in-joke is another's
spam.

**Never network-contributed:** a skeleton first observed from a cohort that included any
standing viewer. Positive standing anywhere in a cohort disqualifies it as a signature source
outright, because a false signature propagated to every subscriber is the worst outcome this
system can produce.

##### L3.1 — Lurker protection (SD9)

The lurker is the easiest person in this system to hurt by accident, because they generate no
evidence of being real. Getting raided, going viral, being hosted, or landing on the front page
all produce exactly the follow spike and join burst this layer watches for — and the people
arriving are real viewers who will never type a word.

Therefore, per **SD9**:

- **A burst or spike is a trigger to scrutinise, never a set to action.** Detecting one raises
  the channel's evaluation sensitivity for its window. It does not, by itself, action a single
  account. There is no path in this design from "you were in the window" to "you were blocked".
- **Every block or ban needs that account's own evidence.** For the follow-bot track that means
  a per-account risk finding — a known-bot id, a generated-handle pattern, a zero-history
  profile created hours ago, a follow-and-unfollow oscillation. Not "followed at 14:03:07".
- **Being silent is not a signal.** Absence of chat history feeds only the *newcomer* side of
  L1; it never accumulates toward an action on its own. A lurker who never speaks can sit in a
  channel for years and never be evaluated for enforcement, because there is no message to
  evaluate.
- **Hate-raid lockdown is channel-scoped, and reversible.** It restricts *posting* for the
  cooldown window; it does not remove, block, or ban anyone for being present. Watching is never
  restricted. The window auto-expires.
- **Cohort actions require per-member confirmation.** An L3 campaign actions only the accounts
  that individually matched the campaign skeleton. Accounts merely present in the same window
  are not members.
- **Follow-spike blocks are reviewable and bulk-reversible.** Each spike batch is retained as a
  `FollowBotBlock` set with its per-account reason, and the operator can restore the whole batch
  in one action if a viral moment was misread. Nothing is silently unrecoverable.

#### L4 — Scorer & Trust Tiers

Signals fuse into a confidence score. Trust tier determines which capabilities are even available.

**Trust tiers** (ladder-valued, consistent with the existing permission ladder; users never see
numbers — see the role-name rule):

| Tier | Earned by |
|---|---|
| Untrusted | default for every unknown account |
| Newcomer | account ≥ 7d **and** following ≥ 24h |
| Known | account ≥ 30d, following ≥ 7d, ≥ 5 messages |
| Regular | account ≥ 6mo, following ≥ 30d, ≥ 50 messages, no strikes in 90d |
| **Semi-Trusted** | positive standing anywhere — see §L1.2 (SD11). **Never auto-banned or auto-timed-out.** |
| Trusted | sub / VIP / mod **in this channel**, or operator-granted |
| **Established** | **immune** — see §L4.1 |

##### L4.1 Established — the immunity invariant (SD8)

A viewer reaches **Established** in a channel by being a real, sustained participant there:

- ≥ 90 days since their first message **in this channel**, and
- ≥ 300 messages in this channel, and
- active in ≥ 30 distinct days (not 300 messages in one night), and
- zero mod strikes upheld in the last 180 days.

Operators may also grant it by hand, and it is granted implicitly to moderators and VIPs.
Thresholds are per-channel tunable; the **invariant is not**.

**What immunity means, precisely:** L5 is hard-wired to reduce every outcome for an Established
viewer to **Flag** — visible to mods in the chat feed, with the full signal explanation, and
nothing else. Not a lower score, not a higher threshold, not a heavy negative weight that a
sufficiently loud stack of signals could still overcome. A short-circuit **before** the scorer
runs, so no future signal, no network signature, and no correlation cohort can ever reach them.

This is the one part of the design that is not a tunable. The failure it prevents — a channel's
most loyal regular of three years banned by an automated system for pasting a zalgo meme, or for
being swept up in a campaign cohort because they quoted the spam to complain about it — is worse
than every spam message the system will ever catch.

**Consequences elsewhere in this spec:**

- The "cosmetic-abuse characters: never, at any tier" row in the capability table means *no
  Untrusted-through-Trusted tier earns the capability*. It does not override SD8. For an
  Established viewer, cosmetic-abuse characters flag and nothing more.
- L3 campaign cohorts are filtered for Established members **before** the cohort action is
  applied — quoting spam must never make someone a member of it.
- Network signatures act on the local channel's tiers. A signature contributed elsewhere can
  never reach an Established viewer here.
- Established status is **per channel**, and it is earned by participation, not by account age.
  A ten-year-old Twitch account that has never spoken here is Untrusted, correctly.

**Capability table** — the operator-editable heart of the system. Defaults:

| Capability | Minimum tier |
|---|---|
| Post plain text | Untrusted (always allowed) |
| Post a link | Known |
| Mention 3+ users in one message | Newcomer |
| Paste > 200 characters | Newcomer |
| Emote-only message | Newcomer |
| Whole non-Latin script | Regular — **channel toggle, default OFF** (SD2) |
| Cosmetic-abuse characters | **never, at any tier** (SD2) |

Per **SD2**, the whole-script gate defaults off because Japanese, Korean, Cyrillic and Arabic
chat is written by real viewers. A streamer with an international audience must never be
protected into silencing them. It exists for channels actively under attack, and it is a single
switch away.

##### What counts as a posted link (owner decision 2026-10-11)

Owner words, verbatim:

> Question: "When should a bare word like asp.net count as a posted link?"
> Answer: "Always, except tech names"
>
> Question: "An image URL inside a chat HTML message (the subscriber HTML feature). Should it count as a posted link?"
> Answer: "not when HTML is allowed but we do have a need for origin whitelisting so its not a complete wildcard"

Settled rules (from those answers):

- A URL with a scheme, a `www.` prefix, or a domain with a path counts as a posted link.
- A bare `name.tld` in a sentence counts as a posted link. The exception is a well-known technology name, for example `asp.net`, `node.js`, `vue.js`, `next.js`, `nuxt.js`, `socket.io`, `three.js`, `d3.js`. The list lives in code beside the link detector and is tested.
- A URL inside an HTML tag attribute (`img` src, `video` src, `source` src, `poster`, `srcset`) does not count as a posted link only when all three hold:
  - The channel has chat HTML on.
  - The sender may post HTML (the same gate the HTML fragment feature uses).
  - The URL's origin is on the allowed-origins list.
- Any other URL in an attribute counts as a posted link.

Proposal, not settled:

- The allowed-origins list is per channel. It is edited on the chat HTML settings. It also limits rendering: the HTML sanitizer drops any media element whose source origin is not on the list. A media URL from any origin loads inside the streamer's broadcast software and exposes the streamer's IP address to that host.
- Default list: `static-cdn.jtvnw.net`, `cdn.7tv.app`, `cdn.betterttv.net`, `cdn.frankerfacez.com`, `upload.wikimedia.org`, `i.imgur.com`, `media.giphy.com`, `media.tenor.com`.

##### Owner correction 2026-10-12 — the review queue was all wrong

Owner words, verbatim (on the itmustbeaidan "asp.net" removal):

> "i moderate for aidan at least 3 months, so that qualifies him instantly as trusted.
> the marked for reviews are all wrong.
> the alt account for keira was half-correct, i posted that message first so its just a user copying my code to see what happens for them, never flag what the streamer or mods have posted in chat"

The live queue on 2026-10-12 held 3 removals, and the owner marked all 3 wrong. The causes:

- `asp.net` was read as a link. The capability gate kept its own link regex, and that regex had no tech-name exception.
- A `gist.github.com` link from a viewer who was mid-conversation needed Known.
- A viewer pasted the streamer's own `<marquee>` message 23 seconds after the streamer posted it.

Settled rules:

- The streamer moderates in the sender's channel → the sender is **Trusted** in the streamer's channel.
- The streamer's and the moderators' own messages are never flagged. They are not evaluated, and they leave no detection row.
- A message that repeats what the streamer or a moderator posted in chat is never flagged.

Arc's reading (not settled):

- The moderator relationship itself grants Trusted. "At least 3 months" is context. Twitch's Get Moderated Channels gives no start date.
- "Repeats" means the same skeleton as a streamer or moderator message from the last 10 minutes.
- A link to a mainstream platform (the same list that never carries selling-audience, plus `github.com` and `gist.github.com`) does not need the PostLink capability.
- The same pass fixes the related false flags in the detection log: a reply that starts with `@name` read as a promo contact handle (7 rows), `ß` read as script mixing (3 rows), a symbol emoji with U+FE0F read as cosmetic abuse (387 rows), and the invisible repeat marker that chat clients append read as cosmetic abuse (11 rows).

##### Owner correction 2026-10-12 — emoji are counted, never the mark

Owner words, verbatim:

> "using emoji's is not a reason to ban someone, twitch loves to do emotes and emoji's in chat. and they are inherritly not bad, but they can be abused. they should be counted but not BE the mark itself"

Settled rules:
- An emoji or an emote is never a reason to flag, remove or time out a message.
- Emoji and emotes are counted. The count may add weight to a message that another signal already marks.

Arc's reading (not settled):
- Every character that belongs to an emoji (the base, U+FE0F, a skin tone, a joiner between emoji, a flag tag sequence) is part of the emoji. None of them is cosmetic abuse.
- The count becomes a weak signal (`EmojiFlood`) only when emoji and emotes make up most of a long message. It never fires on its own: a message with `EmojiFlood` and no other signal gets confidence Zero and leaves no detection row.
- Cosmetic abuse stays for characters that hide text: a zero-width or bidi character between two letters, and stacked combining marks (zalgo).

##### Owner correction 2026-10-12 — the most active chatter was marked "New here"

Owner words, verbatim (on MoehDev's "oh adele" card):

> "my most active chatter in the last 2 months is marked as new???? how does that work?"

What the live data shows:
- The card is from 2026-09-10. At that moment MoehDev had 761 messages in the channel, on 14 days, over 56 days, and about 59 hours of watch time.
- The trust code of 2026-09-03 to 2026-10-08 set "not following" for every chatter and did not read watch time. So every chatter without a badge and below the Established bar fell to the lowest tier, Untrusted ("New here"). 7 detections hold this wrong tier.
- The follow lookup and the watch time came in on 2026-10-08 (`b915a1cbc`, `20bb979e1`). From 2026-09-29 MoehDev is a VIP, so his later rows show Established.
- The card shows the tier stored at detection time. It stays wrong for the old rows.

Owner answer, verbatim: "that is impossible, my chat has a history of 14 months!" · "then stop" · "i have asked you before to merge the old bot's twitch events with the new one and replay the actions. what do you mean the chats don't exist?!"

The real cause: the old bot's 40,113 chat messages were imported into the event journal, but replay never writes them into `ChatMessages`, the table the trust ladder reads (slice S-CHAT-HISTORY-REPLAY). The proposal below is dropped; the bar stays.

Dropped proposal (kept for the record):
- The Established bar (90 days, 300 messages, 30 active days) is a fixed count. The channel had chat on 51 days since 2026-07-16; MoehDev was there on 22. On 2026-10-12 only one viewer (iFiLLz, 30 days) reaches 30 active days; the streamer has 41. The next viewers stop at 26 (DukaSoft, geennoob). By history alone the bar is out of reach for the channel's regulars.
- Proposal, not settled: measure active days against the channel's own chat days (for example 40% of them, at least 10), so "regular here" means the same on every channel.

#### L5 — Enforcement

Per **SD1**:

| Confidence | Response |
|---|---|
| **High** — cosmetic-abuse chars, corpus hit, confirmed campaign cohort, malicious link, selling-audience | Act immediately: delete + timeout/ban per the channel's escalation policy. Logged, explainable, one-click undo. |
| **Medium** — capability not yet earned (a Newcomer's first link), promo shape without a corpus hit | **Delete + queue**, reversible: the message is removed and the deletion lands in the mod review queue. Restoring it credits the sender's trust. **No timeout, no ban** — medium confidence never touches the account. |
| **Low** — a single weak signal | Flag only. Visible to mods in the chat feed, no action. |
| **Zero** — no content signal fired | Nothing. No record beyond the routine trust-counter update. Per SD10 this is where every silent, new, or odd-looking account saying something ordinary lands, regardless of its marks. |

`ChatFilterAction` already carries `Delete / Timeout / Hold / Flag / Escalate`, and
`ModerationEscalationService` already owns the strike ladder — L5 routes into both rather than
inventing a parallel action path.

**Follow/view-bot track** issues **block**, never ban, and strips the follow. *(Built and wired.)*

##### L5.1 — What "hold" and "lockdown" actually mean (SD12)

> **As built:** the lockdown plan (which platform controls to engage, with their prior values) is `Lockdown.Plan` + `PlatformLockdownCapabilities`; `LockdownService` applies it, persists a `LockdownWindowRecord`, and `LockdownExpiryWorker` restores expired windows.

We do not host the chat. Twitch, YouTube, Kick and X publish a message the moment it is sent;
there is no pre-publish hook we can stand in. So the vocabulary has to be exact:

| Lever | Reality |
|---|---|
| **Hold** | Only on surfaces **we** publish — overlays, TTS, song requests, our own bot output. Never available for platform chat. |
| **Platform's own hold** | Twitch's AutoMod queue is a genuine pre-publish hold, but **Twitch decides what enters it**, not us. We can auto-approve/deny via `ManageHeldAutoModMessageAsync`. |
| **Blocked terms** | The one place our detection becomes real *prevention*: push our skeletons into the platform's own blocked-term list (`AddBlockedTermAsync`) and the platform blocks at send time. |
| **Delete / timeout / ban** | Reaction. The message was visible for a second or two. This is the ceiling for anything we detect ourselves. |

**Lockdown is therefore not "we stop messages."** It is: *tighten the platform's own rules for the
room, all at once, reversibly.* Per **SD0** this is the preferred response to uncertainty, because
it costs everyone a few minutes and costs nobody their account.

Twitch — every one of these already exists in `TwitchModerationApi` / `TwitchChatApi`:

- Shield Mode on (`UpdateShieldModeStatusAsync`)
- Followers-only with a minimum follow age, slow mode, unique-chat, optionally sub-only
  (`UpdateChatSettingsAsync`)
- AutoMod to its strictest level (`UpdateAutoModSettingsAsync`)
- The active campaign's skeletons pushed as blocked terms (`AddBlockedTermAsync`), removed again
  when the window closes

YouTube, Kick and X get the same *intent* against a smaller control set — lockdown is a
**per-platform capability map**, not one uniform action. Where a platform offers nothing
pre-emptive, we are honestly reactive there and the dashboard says so rather than implying cover
we do not have.

**Lockdown restricts posting. It never removes, blocks, or bans anyone for being present.** It
carries a timer, restores every setting it changed, and is one click to end early. Semi-Trusted
and Established viewers keep talking through it.

**Hate-raid track** trips lockdown as its *first* action, not its last — tightening the room ahead
of judging individuals is the whole point of SD0.

##### L5.2 — Who removes spam in a channel that did not onboard

The bot never writes there. It removes spam only with a moderator's own access. An automatic removal needs
the chat to be read through some signed-in moderator. A removal needs one yes, checked in this order:

1. The signed-in moderator who asks for the action.
2. A moderator with their own yes for that one channel (Stoney, 2026-11-19: "Your own yes is enough").
3. A moderator with their own yes for every channel they moderate (Stoney, 2026-11-28). It covers channels
   they moderate later. Twitch's moderated-channel list proves the role, so this yes needs no membership row.
4. A moderator for whom the streamer said yes.

In 2 to 4, "a moderator" is the one whose reader holds the chat, or any signed-in moderator whose latest
Twitch list names the channel. A channel has only one reader, so the holder alone is not enough.

Without a yes the result is `NOT_OPTED_IN`: spam is seen and nothing is removed. The "spam was not removed"
notice ends when a yes covers the channel. Both moderator switches belong to that moderator. A support
session cannot turn either of them on or off (`FORBIDDEN`). The account-wide switch is
`GET|PUT /api/v1/users/me/own-name-spam-removal`. It shows on the Spam defense settings page and in the
Spam part of chat Mod tools.

The reader watches at most 37 channels per moderator (`ModeratorChatReader.MaxChannels`).

### 4. The Signature Network

Per **SD3** and **SD5**.

- **Subscribe** — any instance, free, read-only. Pulls the signature set: skeletons,
  malicious domains, known-bot account ids. Delta-synced. (Near-duplicate matching runs over each skeleton's
  4-shingle set, so no fingerprint is stored or synced.)
- **Contribute** — gated. A channel earns a **reporter-trust** score from its submission history
  (confirmed by independent corroboration or NoMercy curation). Low-trust submissions enter a
  quarantine tier that only *flags*, never auto-acts, until corroborated by K independent
  reporters. This is the anti-poisoning property: a single malicious contributor cannot cause a
  mass-ban anywhere.
- **Curation** — NoMercy-published entries carry a curator signature and skip quarantine.
- **Never sent** — message text from non-matching messages, viewer identities, or channel
  analytics. A signature is a skeleton hash plus metadata, nothing more.
- **Offline** — an instance that never subscribes loses only L2 corpus and L3 cross-network
  correlation. L0, L1, L2 heuristics, L3 in-instance correlation, L4 and L5 all still work.

#### 4.1 Seeding the corpus

Sery_Bot's own match set is **closed** — it is a hosted, closed-source service, and its corpus is
its product. There is no export, no API, and no repository. We cannot and should not take it.

Public seed material that *is* available, verified 2026-08-23:

| Source | Content | Usable? |
|---|---|---|
| [WolfwithSword gist](https://gist.github.com/WolfwithSword/364927fdddfdf6ede19111d4d373863b) | ~37 curated Twitch blocked terms, including live unicode-evasion variants | Yes — small, high-signal, ideal normalizer fixture |
| [dakkafex/streamer-spam-blacklist](https://github.com/dakkafex/streamer-spam-blacklist) | Thin phrase/regex lists (~270 bytes) plus a **2 481-entry known-bot account list** | Account list is the valuable half. **No LICENSE file** — treat as reference, do not vendor |
| [Stop The Bots](https://transparent-aluminium.net/2026/05/12/stop-the-bots-twitch-scam-spam-block-list-april-2026-update/) | ~200 terms across 7 categories: scam domains, viewer-bot promo, design-scammer phrases, Discord bait, a dedicated unicode-spam section, plus ~20 accounts to ban | Community-maintained, no stated licence — reference for building our own, not a redistributable asset |

**These lists validate the L0 design directly.** The WolfwithSword set contains
`bigfollows`, `igfollows`, `ͧ(ͧbigfollows`, `B͟est Viewers`, `*p viewers` and `*st viewers` as
six separate entries — six hand-written entries chasing mutations of two words, because the tool
consuming them has no normalizer. Under L0 all six collapse to two skeletons, and every *future*
mutation of them is covered without anyone adding a line. That is the whole argument for
normalizing before matching, written out by the people doing it the hard way.

**The seed corpus is built** — `data/spam-seed-corpus.md`. All 176 raw terms from the three
sources were pushed through the L0 algorithm and deduplicated to **119 phrase skeletons + 16
malicious domains**; 41 entries (23%) fell away as duplicates-under-normalization or artefacts. No file is
vendored; the entries are our own normalized derivations, with sources attributed per skeleton.

Measured against the motivating case: `VI EWERS ON THE STREAM` plus four mutations no list
contains (combining marks + Cyrillic, leetspeak, fullwidth, plain) → **one skeleton**.

Measured limit, also recorded there: exact-skeleton match does not unify `bestviewers` with
`bestviewerson`. Near-duplicate matching (Jaccard similarity over 4-shingles, §L2) is what closes that, which is
why L2 carries both rather than either alone.

**The seed corpus is loaded.** `SpamCorpusSeeder` (Infrastructure `Content/Moderation`) reads the embedded
`spam-seed-corpus.txt` (119 phrase skeletons + 16 malicious domains, copied from `data/spam-seed-corpus.md`) and
writes each as a `SpamSignature` row with `Source = Curated`, not quarantined. The merge is keyed by
(`Kind`, `Value`): a missing row is added; a `Local` or `Network` row is upgraded in place to `Curated`
(quarantine lifted, corroborations + 1); a withdrawn or deleted row is left alone, so an owner's withdrawal
survives a restart; an existing `Curated` row is untouched, so a second run changes nothing. Provenance is
file-level (the three source lists, as a comment block in the data file): the source lists do not record which
raw term each skeleton came from, so there is no per-skeleton attribution to keep.

The known-bot **account** ids in the `dak` list are a starting hint for L1, never a standing
auto-ban list (SD9: every block needs that account's own evidence).

Commercially this is the honest SaaS hook: the hosted tier's value is *the network*, not the
software. `saas` deployment mode is NoMercy Labs only: nobody else may earn money with NomNomzBot.

### 5. Data Model

New entities under `Domain/Moderation/Entities/`:

| Entity | Purpose |
|---|---|
| `SpamSignature` | Kind (skeleton / domain), value, source (local / network / curated), corroborations, quarantine state, withdrawn-at, first-seen / last-confirmed |
| `SpamDetection` | One evaluation: message ref, normalized skeleton, signals fired + weights, score, action taken, reviewer verdict |
| `TrustTierPolicy` | Per-channel capability → minimum-tier table + channel toggles |
| `SpamCampaign` | A correlated cohort: window, member accounts, representative skeleton, action outcome |
| `FollowBotBlock` | Blocked account, **per-account** detection reason (required, non-null — SD9), spike batch ref, restored-at. |
| `ReporterTrust` | Per-channel contribution history and earned reporter score |
| `ViewerStanding` | Portable positive standing (SD11): mod/VIP/sub elsewhere, watch-time totals here and instance-wide, partner/affiliate, resolved tier + why |
| `LockdownWindow` | An SD0 room-tightening: platform, settings changed **and their prior values**, trigger, expiry, restored-at. Persisted as `LockdownWindowRecord`. |
| `SpamDefensePolicy` | Per-channel settings (§6), with a pinned/tracking flag per field |
| `SpamDefenseDefaults` | Platform-wide defaults every channel inherits until it pins a field (global, admin-edited) |

Extended: `UserTrustScore` gains the L1 component breakdown so a tier is explainable, not just a
number, plus the per-channel participation counters that earn **Established** (first-message-at,
message count, distinct-active-days, last-upheld-strike-at).

### 6. Configuration — every knob, two surfaces

Nothing in this design is a magic number buried in code. Every threshold named anywhere in this
spec is a stored, editable setting with a documented default, a range, and a plain-language
explanation of what moving it costs. The operator can see the whole machine.

**Two surfaces, identical editor.** The channel page edits `SpamDefensePolicy` (per-channel); the
platform-admin page edits `SpamDefenseDefaults` (the ships-with values every new channel inherits).
Same component, same validation, same copy — only the scope differs, so learning one teaches the
other. A channel setting left untouched **tracks the default** and updates when the default moves;
editing it pins it, and a "reset to default" restores tracking. The admin page shows how many
channels have pinned each field, so a default change never silently misses the channels that
overrode it.

#### 6.1 The knobs

| Group | Setting | Default | Notes |
|---|---|---|---|
| **Master** | `IsEnabled` | on | kill switch |
| | `DryRun` | **on for the first 7 days** | detects and logs, acts on nothing — see §6.2 |
| **Layers** | `L0`–`L5` enable | all on | each layer independently disableable |
| **Trust tiers** | thresholds for Newcomer / Known / Regular | §L4 table | age, follow age, message count |
| | Established: days, messages, distinct active days, strike-free days | 90 / 300 / 30 / 180 | the SD8 immunity gate |
| | Semi-Trusted routes: watch-hours here, instance-wide | 10 / 25 | each route individually toggleable |
| **Capabilities** | the capability → minimum-tier grid | §L4 | editable per row |
| | non-Latin script gate | **off** | SD2 |
| **Content** | Near-duplicate similarity (Jaccard over 4-shingles, `NearDuplicateSimilarity`) | 0.6 | 0 disables near-duplicate matching |
| | minimum skeleton length | 8 | guards short-skeleton false positives |
| **Campaign** | `QualifyPercent` | 80 | ≥ this share with no standing → campaign |
| | `DeQualifyPercent` | 65 | below this → exonerate and reverse |
| | `MinCohortSize` | 5 | |
| | `WindowSeconds` / `MaxWindowSeconds` | 600 / 1800 | |
| | `ActionDelaySeconds` | 8 | the exoneration head start (§L3.0.1) |
| | `AutoReverseOnDeQualify` | **on** | off is allowed but warned against |
| **Bursts** | follow-spike factor over baseline | 5× | self-calibrating baseline |
| | join-burst factor over baseline | 4× | |
| **Lockdown** | which platform controls to engage, per platform | §L5.1 | checkboxes over the real capability map |
| | duration, auto-extend, max duration | 15 / on / 60 min | |
| **Network** | subscribe / contribute | subscribe on, contribute **off** | opt-in, SD3 |
| | corroborations before a quarantined signature acts | 3 | |
| **Escalation** | action per confidence tier, and the strike ladder | §L5 | routes into `ModerationEscalationService` |

Ranges are enforced server-side, and the five SD invariants are **not settings**: SD0, SD8, SD9,
SD11 and SD12 have no knob, because a switch that turns off "never punish a regular" is a switch
someone eventually flips at 3am during a raid.

#### 6.2 Dry run is the default, and it is the whole safety story

A new channel starts in **dry run for 7 days**: every layer evaluates, every detection is recorded
with its full explanation, and **nothing is acted on**. The dashboard shows exactly what *would*
have happened.

The operator turns enforcement on when they have looked at a week of their own chat and agree with
the verdicts. If the system would have banned a regular, they see it in a list instead of in an
apology. Dry run is also available permanently, and is the recommended state for a channel that
just wants the visibility.

Changing any threshold offers a **replay**: re-run the last 7 days of recorded detections against
the new value and show what changes, before saving. Tuning a spam filter blind is how
over-correction happens, so we do not make anyone do it.

### 7. Frontend

Under Moderation in the dashboard:

- **Spam Defense** — the §6 knobs in full, grouped as that table is: master + dry run, layer
  toggles, the trust-tier thresholds, the capability grid, campaign and burst thresholds, the
  lockdown control map, network subscription. Every field shows its default, whether this channel
  has pinned it, a one-line plain explanation of what moving it costs, and a **replay** preview
  against the last 7 days before saving. Invariant settings (SD0/SD8/SD9/SD11/SD12) render as
  stated guarantees, not switches.
- **Review Queue** — deletions awaiting review, each with the normalized skeleton and the signals
  that fired shown inline; restore (credits trust) / uphold / escalate to a ban.
- **Campaigns** — detected cohorts, their representative message, the qualification percentage
  live, member count, and bulk undo. De-qualified cohorts show what was auto-reversed and why
  (§L3.0.1). `community_pattern` cohorts are listed too, so the operator can see the catches the
  system declined to make.
- **Detections** — the audit log, filterable by signal, with per-detection explanation (SD7).
- **Follow-bot blocks** — spike batches with each block's own reason shown, and a bulk-restore
  action per batch (SD9). Immune/flagged-only entries are labelled as such, so a mod can see the
  system *chose not to act* on a regular and why.

**Platform admin** gets the same editor at `Admin → Spam Defense Defaults`: identical component
and copy, scoped to `SpamDefenseDefaults`, plus a per-field count of how many channels have pinned
it — so a default change never silently misses the channels that overrode it.

Every surface is role-gated per `frontend-ia.md`; the capability table is manage-floor and the
admin defaults page is platform-admin only.

### 8. Testing

The bar (`CLAUDE.md` testing standard) is behaviour, not surface.

- **Normalizer corpus test** — a fixture table of real evasion strings, each asserted to reduce
  to the expected skeleton. `VI EWERS ON THE STREAM`, `B̟est vie̟wers`, `ѕtreаm`, `v13w3r5`,
  `ｖｉｅｗｅｒｓ` all collapse to the same skeleton as the plain form.
- **False-positive corpus** — Japanese, Korean, Russian, Arabic, emoji, kaomoji, and ASCII-art
  messages asserted to trip **no** high-confidence signal with the non-Latin gate off.
- **Selling-audience corpus** — a fixture table of viewbot-seller messages (`Ai vIewers twitchstar .com`,
  `Cheap followers and primes at growfast (.) net`, `real viewbots here: viewerboss dot com`, …) each asserted
  **High** confidence with **no corpus and no deny list loaded**; plus the false-positive guards, asserted to fire
  nothing — an audience word beside a mainstream link (`twitch.tv/x`, `youtube.com/watch…`), a storefront with no
  audience for sale, `subs` / `views` / `chatters` vocabulary, and an audience for sale on the channel's own
  allowed domain.
- **Tier progression** — an account crossing an age/follow/message threshold gains the
  capability, asserted against persisted state.
- **Campaign correlation** — N synthetic accounts posting mutations of one skeleton produce one
  `SpamCampaign` and N actions, not N campaigns.
- **Quarantine** — a signature from an untrusted reporter flags but never auto-acts until K
  corroborations land; asserted on the resulting `SpamDetection.ActionTaken`.
- **Follow spike** — a burst against a calibrated baseline produces blocks, and asserts that
  **zero bans** were issued.

#### 8.1 Invariant tests — none of these may ever be allowed to rot

**SD8 — Established immunity.** For *every* signal the engine can produce, an Established viewer
emitting it asserts `ActionTaken == Flag` and asserts the message still posted. Written as a
table-driven test over the full signal enum, so **adding a new signal without covering it fails
the build** — the immunity cannot decay as the system grows. Plus: an Established viewer who
quotes a live campaign's exact spam text is asserted absent from the resulting `SpamCampaign`
member set, and unactioned.

**L3.0 — community copypasta is not a campaign.** 40 accounts post the same phrase inside 20
seconds; 15 are subs, regulars, or carry watch time. Assert **no** `SpamCampaign` is created, zero
actions, a `community_pattern` record instead, and that the skeleton is neither added to the local
corpus nor queued for network contribution. Then re-run with all 40 as fresh no-standing accounts
and assert a campaign *is* created — the test must be able to fail in both directions.

**L3.0.1 — exoneration reverses itself.** A cohort qualifies at 100% no-standing and issues bans;
then enough standing viewers post the same skeleton to drop it under 65%. Assert every ban and
timeout the campaign issued is **automatically reversed**, that the skeleton is removed from the
local corpus and withdrawn from pending contribution, that the deletion batch is queued flagged
`campaign_dequalified`, and that the operator alert fired. Then assert the hysteresis: a cohort
sitting at 72% neither qualifies nor de-qualifies repeatedly — one transition, not flapping.

**SD11 — Semi-Trusted can never be auto-banned.** Table-driven over the full signal enum, and over
each route into Semi-Trusted (mod elsewhere, VIP elsewhere, sub elsewhere, watch time here, watch
time instance-wide): assert every outcome caps at delete+flag, that `ActionTaken` is never
`Timeout` or `Ban`, and that the viewer is absent from every cohort and burst sweep. A new
enforcement path that does not honour the cap fails the build.

**SD0 — the room, not the person.** A synthetic hate raid where confidence is *medium* on 30
accounts: assert lockdown engaged, and assert **zero** bans and **zero** timeouts issued. Then
assert every setting lockdown changed is restored when its window closes, and that an Established
and a Semi-Trusted viewer both posted successfully throughout.

**SD12 — no phantom holds.** Assert that a platform-chat message never produces `ActionTaken ==
Hold`; the medium tier must resolve to delete+queue. Assert Hold remains reachable for an
overlay/TTS/song-request surface, so the capability is not silently lost.

**SD10 — L1 cannot act alone.** Construct the worst-looking account the risk table can describe —
2 days old, not following, default profile, generated-handle username, zero history anywhere,
first message ever — and have it say `hi`. Assert final score `0`, `ActionTaken == None`, and that
the message posted. Then assert the *stored explanation* still lists all six marks, so a mod can
see the system looked and chose not to act. Repeat for a plain greeting in Japanese with the
non-Latin gate off, and for a greeting containing an emote.

**SD9 — Lurker safety.** A synthetic viral moment: 500 accounts follow inside 60 seconds, 480 of
them ordinary profiles with real history, 20 matching known-bot patterns. Assert exactly 20
blocks, each carrying its own per-account reason, and assert the other 480 have **no**
`FollowBotBlock`, no ban, and no strike. Separately: a hate raid triggers lockdown, and a silent
lurker present for its entire window is asserted to have zero moderation records of any kind
afterwards.

### 9. Build Order

1. L0 Normalizer + its corpus tests. Standalone, zero dependencies, immediately useful — wiring
   it into the existing `ChatFilterService` alone kills most current evasion.
2. L1 Account Risk onto `UserTrustScore`.
3. L4 tiers + capability table + `TrustTierPolicy` + `ViewerStanding`, with L5's reversible
   delete-and-queue into the review queue, and dry run (§6.2) working before anything can act.
   **The SD8 short-circuit and its table-driven invariant test land here, in the same slice as
   the scorer** — never as a follow-up. An engine that can act before it can be immune has a
   window in which it will hurt someone.
4. L2 content signals + local corpus. *(Built, with the seed corpus loaded as `Curated` signatures.)*
5. L3 correlation + burst detection; follow-bot block track — with the SD9 per-account-evidence
   requirement and its viral-moment test in the same slice, for the same reason. *(Built and wired.)*
6. L5 hate-raid lockdown. *(Built and wired.)*
7. Signature network: subscribe first, contribute + quarantine second. *(**S-SPAM-NETWORK** — blocked on a
   NoMercy signature service; the local store and quarantine are built.)*
8. Frontend surfaces, per step.

Steps 1–3 alone would have stopped the message that motivated this spec.

## spam-seed-corpus

Companion data for `moderation.md` §4.1. Built 2026-08-23.

**What this is:** 176 raw blocked-terms from three public community lists, pushed through the L0
normalizer and deduplicated into **119 phrase skeletons + 16 malicious domains** (135 entries). This is
the seed for `SpamSignature`, not a finished corpus — the network feed (SD3) grows it.

**Provenance.** Compiled *from* the sources below; no file is vendored, and none of the three
states a licence. Entries are our own normalized derivations.

- `wol` — [WolfwithSword gist](https://gist.github.com/WolfwithSword/364927fdddfdf6ede19111d4d373863b) (74 lines)
- `dak` — [dakkafex/streamer-spam-blacklist](https://github.com/dakkafex/streamer-spam-blacklist) (nightbot/spam)
- `sto` — [Stop The Bots, April 2026](https://transparent-aluminium.net/2026/05/12/stop-the-bots-twitch-scam-spam-block-list-april-2026-update/)

### Measured result

| Metric | Value |
|---|---|
| Raw terms in | 176 |
| Skeletons out | 119 phrases + 16 domains = 135 |
| Collapsed away as duplicates-under-normalization | 37 by normalization + 4 excluded artefacts = 41 (23%) |
| Skeletons that absorbed more than one hand-written variant | 8 |

Nearly a quarter of the combined hand-maintained effort of three separate communities was people
writing the same entry twice because their tool could not normalize. The worst cases:

| Skeleton | Hand-written variants it replaces |
|---|---|
| `cheapviewers` | 6 — `Cheap Viewers`, `Cheap viewers`, `Che̢ap vie̮wers`, `Ch̍eap Viewers`, `Ch͟eap viewers`, `Ĉheap ͖Viewers` |
| `bestviewers` | 4 — `Best Viewers`, `B̟est viewers`, `B͟est Viewers`, `Bͦest vie̟wers` |
| `bigfollowscom` | 4 — `(bigfollows . com)`, `(bigfollows .com)!`, `bigfollows . com`, `bigfollows*com` |
| `wannabecomefamous` | 3 — across all three lists independently |
| `bigfollows` | 3 — incl. `ͧ(ͧbigfollows` |

### L0 verification against the motivating case

The message from the screenshot, plus four mutations of it that no list contains:

```
VI EWERS ON THE STREAM
viewers on the stream
vie̟wers оn thе ѕtream      (combining marks + Cyrillic о/е/ѕ)
v13w3r5 0n th3 5tr34m       (leetspeak)
ｖｉｅｗｅｒｓ on the stream        (fullwidth)
```

**5 variants → 1 skeleton** (`viewersonthestream`). One corpus entry covers all five and every
future respacing. Verified by running the L0 algorithm as specified in §L0.

**Honest limit found while measuring:** exact-skeleton matching does *not* unify `bestviewers`
with `bestviewerson` — they are genuinely different strings. Substring and near-duplicate
matching are what close that gap, which is why L2 carries shingle-set Jaccard similarity alongside
exact match rather than instead of it. The probe confirms the layer is load-bearing, not decorative.

### Excluded during dedupe

- `pviewers`, `stviewers`, `igfollows`, `viewersonon` — artefacts of Twitch wildcard entries
  (`*p viewers`, `*st viewers`). Already covered by `bestviewers` / `cheapviewers` / `bigfollows`
  under normalization; kept out to avoid short-skeleton false positives.
- Bare TLDs, `dot com`, `remove the space` — L0 already strips the evasion these targeted.
- Single generic words (`promotion`, `collab`, `logos`, `overlays`, `primes`, `pog`) — far too
  broad; they belong to L2's promo-shape signal with corroboration, never to exact match.
- Slurs and political names present in the `sto` list — those are `moderation.md`'s blocked-terms
  surface, a different feature with different operator consent. Not spam signatures.
- Anything with a skeleton under 8 characters.

### Domains (link-policy signal, not phrase corpus)

Classed separately: a domain match is a link-policy input, not a message-text match. `tinyurl.com`
and `cutt.ly` are deliberately **not** included — they are general-purpose shorteners used by real
people, and belong to per-channel link policy rather than a malicious-domain set.

```
boostmap.ru
botrush.ru
botsister.com
eliteviewers.ru
fastfanfollowers.ru
mrgadget.net
mystrm.store
nezhna.com
popularviewers.ru
punktru.ru
skintrevor.fun
smmdex.ru
smmgen.online
smmmega.online
streamboo.com
streamfollowers.online
```

### Phrase skeletons

```
addmeondiscord
addmeoninsta
addmeupondiscord
addviewers
aiviewersstreamboocom
artworkforstreamers
attractmorefollowersandviewers
banishthetumbleweeds
banneremotes
becomethemainevent
bestfollowers
bestfollowersandviewers
bestviewers
bestviewersandfollowers
bestviewerson
bigfollows
bigfollowscom
buyfollower
buyfollowers
buyviewers
canirunwyou
canyoudropyourdisscord
chatexplosions
chatssoempty
cheapfollow
cheapfollowers
cheapviewers
cheapviewerson
cheapviews
checkmyportfolio
connectingondiscord
connectondiscord
creativeandeyecatchystuff
customart
customartist
customgraphics
didyouseethegametwitch
discordcord
discordusername
dogehype
dogehypedotcom
dontforgetourveryown
everythingisinyourhands
feelfreetoaddme
feelfreetoreachouttomeondiscord
fixitwithbotsister
followergains
followonbot
freepackageforstreamers
getafreetestof
gotostreamrise
hiupgradeyourstreamon
howmuchyoupayme
iamprofessionallogodesigner
idlikeforustochatondiscord
idoartisticthings
idocustomartanimation
idoworkforstreamersandyoutubers
imnotarobotatall
improveryourchannel
insearchoffollowersprimesandviews
itsgivingnosignalvibes
iwanttoofferpromotion
iwanttoofferpromotionofyourchannel
justforafeedback
kindlychatmeondiscord
letslinkondiscord
linkupondiscord
logobanneremotes
logosbannersoverlays
lovetocollab
massivefollower
mountviewers
myinstaprofile
myportfolio
offerpromotion
offerpromotionofyourchannel
pleasesentmeamessage
priceislower
primesandviewers
professionalcustomartist
promotionofyourchannel
reachouttome
realviewers
resultinmassivefollower
seemylast
seemywork
sendmeawhisper
showyoumywork
streamboo
streamisreallyentertaining
streamrise
streamviewers
thebestserviceispromoting
topviewers
tumbleweedsfromyour
twitchfollowers
uncontrollablegrinning
upgradeyourstream
upgradeyourstreamon
usepromocode
usernameondiscord
viewersfollowersandprimes
viewersonthestream
wannabecomefamous
wannacheckmyportfolio
wanttobuyfeetpics
wanttoofferpromotion
workondiscord
wouldyouliketoseemywork
youcanbeagreatstreamer
youcanimproveyourstreamon
yourchatssoempty
yourfollows
yourfollowscom
yourfollowz
youseethegametwitch
youseethegametwitchannouncedtoday
youstreamprettycoolthatswhyifollowedyou
```

### Use

Seeded at startup by `SpamCorpusSeeder` as `SpamSignature` rows with `Source = Curated`. Per SD9, the ~2 500 known-bot
**account ids** in the `dak` list are deliberately **not** seeded as bans — they are an L1 risk
hint only, because every block must carry that account's own evidence.

Per SD8, none of these signatures can reach an Established viewer at any confidence.

## raid-recap

Status: built (`raid_recap.vue`, `StreamRecapService`, `ShowRaidRecapAction`, raid pipeline seeders). Date: 2026-10-16. Owner: Stoney.

### 1. Goal

Stoney, verbatim: "feature: i want an ending raid screen with all the stats from the stream like subs."

When the streamer raids out, the stream shows a recap screen. It lists what happened this stream. Every number is real. The screen thanks people. It never asks anyone to subscribe.

Rules this spec honors:
- All data real. No seed or sample numbers in production.
- No nudge to subscribe, follow, or give. The screen only reports what already happened.
- No bully data. No "worst", "most banned", or "most timed out" lists. Only the streamer's own totals and thanks.
- Plain English labels, as translation keys. No text in code.

### 2. Benchmark

Conclusion from Streamlabs End Credits, Streamer.bot Credits and StreamElements session data: all three show vertical lists by group and none has a raid trigger. We pick a grid of cards (a raid hands off in seconds, a scroll would be cut by the scene switch), per-block toggles, labels as fixed translation keys (no renaming), a stream window taken from the `Stream` row (no reset needed), and the raid commit pipeline as the trigger. Goal contributions, pyramids and hype trains are not recorded as stream totals and are out of scope.

### 3. Stat ledger

"Exists" means a record or count exists today. "Per stream" means it can be cut to one stream window.

| Stat | Source file:line | Exists | Per stream |
|---|---|---|---|
| Stream start and end time | server/src/NomNomzBot.Domain/Stream/Entities/Stream.cs:45,47 | yes | yes |
| Stream duration | derived from the two lines above; live uptime in DashboardStatsDto.cs:78-79 | yes | yes |
| Peak viewers | Stream.cs:54 (folded by StreamStatusPollingService.cs:222) | yes | yes |
| Average viewers | none | no | no |
| Current viewers | DashboardStatsDto.cs:31-32 | yes | live only |
| New followers | event journal `FollowEvent`; daily total ChannelAnalyticsDaily.cs:28 | yes | derive from journal window |
| New subs, resubs, gift subs (count) | journal events; daily total ChannelAnalyticsDaily.cs:29; fold at ChannelAnalyticsDailyProjection.cs:120-126 (all three kinds add 1 to one number) | yes | derive; daily number mixes kinds |
| Split of new / resub / gift | journal types in TwitchChannelEventLogProjection.cs:51-53 | yes | derive from journal |
| Gift subs: gifter name and count | GiftSubscriptionEvent.cs:26,29,35,38,41 (anonymous flag at :38) | yes | derive from journal |
| Bits total | ChannelAnalyticsDaily.cs:30; fold at ChannelAnalyticsDailyProjection.cs:135-136; CheerEvent.cs:33 | yes | derive from journal |
| Top cheerers | CheerEvent.cs:27,30,33; widget top_cheerers.vue:10-19 (in-widget running total) | yes | derive from journal |
| Raids in (who, viewers) | RaidEvent.cs:21-30; log row TwitchChannelEventLogProjection.cs:56 | yes | derive from journal |
| Redemptions (count) | ChannelAnalyticsDaily.cs:32; Redemption.cs:30,33,38 (title, cost, time) | yes | yes (RedeemedAt window) |
| Songs played | TrackChangedEvent.cs:19-34; MusicHistoryReader.cs:34 (GetRecentAsync) | yes | derive from window (not checked: whether GetRecentAsync filters by time) |
| Songs requested | ChannelAnalyticsDaily.cs:33 | yes | daily only |
| Top song requesters | MusicHistoryReader.cs:84 | yes | not checked |
| Chatters (unique) | ChannelAnalyticsDaily.cs:25; ChannelChatterDay.cs:46 (LastStreamId) | yes | yes via LastStreamId |
| Chat messages | ChannelAnalyticsDaily.cs:26; DashboardStatsDto.cs:74-75 (session since bot join) | yes | derive from journal window |
| Top chatters (names) | WatchSession.cs:34 (MessageCountInSession, with StreamId at :29) | yes | yes |
| New chatters (first time in channel) | no stored flag; AccountRisk.cs:88 is a spam signal, not a stat | no | no |
| Commands run | ChannelAnalyticsDaily.cs:31; DashboardStatsDto.cs:70-71 | yes | derive |
| Games played | ChannelAnalyticsDaily.cs:36 | yes | daily only |
| Follower and subscriber totals now | DashboardStatsDto.cs:36,40 | yes | live read |

Gaps: average viewers, new chatters, an exact per-stream bits and subs ledger. Section 4 closes the first and third. New chatters stays out of v1 (not-doing, no stored flag).

Privacy: chatter names appear only for people who gave a public Twitch name in chat. Lists show thanks (gifters, cheerers, raiders, top chatters), never a moderation list.

### 4. Design

One system widget, `raid_recap`, shown full scene (1920x1080 browser source). It has two layouts. The `layout` setting picks one. Both layouts show the same data from the same API call.

Stoney, verbatim, 2026-11-02: "this is an issue tho, both because we have my personal after stream report being forced upon everyone and also that my logo does not show in the downloaded image. this needs to be a more general default with a scrolling list like many streamers have as their end screen. this should be an easy to edit default overlay."

Benchmark rows 1, 2 and 4 (Streamlabs End Credits, Streamer.bot Credits, StreamElements) all show a vertical list of names by group. The default layout now does the same.

#### 4.1 The default: `credits`

The screen has two parts.

1. A fixed header. It shows the channel avatar (if the channel has one), the title, the channel name, the date and the time live.
2. A credits roll below it. The roll is one column of sections. Each section is a heading and a list of names.

The sections, in this order. A section with no data is gone.

1. Top chatters, with counts.
2. Subscriptions: gifters with their counts, then people who subscribed themselves.
3. New followers.
4. Raids in, with viewers.
5. Redemptions.
6. Song requests.
7. Bits.
8. Top commands.
9. The hype train line, only when a train ended during the stream.
10. The thank-you line, which closes every pass.

How it moves:
- The column rolls upward at a steady speed and loops. The loop is the same column twice, so no jump shows.
- `rollSeconds` sets the time of one pass. Default 40. The value is held between 10 and 300.
- A short list still rolls. A gap follows the list before the loop starts. The screen is never static.
- `prefers-reduced-motion` stops the roll. The sections show as a plain list that the viewer scrolls by hand.
- `roll` turned off holds the top of the list still. The dashboard preview and the downloaded PNG use this. The PNG is a still of the header and the first screenful.

How it looks:
- A neutral dark background. White text. No cards.
- One accent color, on one line: the time live. Nothing else uses it.
- The avatar is a circle. No rounded box sits inside another, so the concentric radius rule has nothing to break.
- No buttons. The overlay is not interactive.

#### 4.2 Settings

Every visible word is a label key. Every look knob is a setting with a default in the catalogue and a title in the settings editor. No number is hidden in the code.

| Setting | Default | What it does |
|---|---|---|
| `layout` | `credits` | `credits` is the rolling list. `grid` is the card grid of section 4.4. |
| `holdSeconds` | 60 | How long the recap stays, then it fades. |
| `rollSeconds` | 40 | One pass of the roll, 10 to 300 seconds. |
| `roll` | on | Off holds the first screenful still. |
| `hueByDay` | off | On: the color is the day-of-month rainbow (31 steps). Off: one neutral color. |
| `accentColor` | empty | The accent color. Empty uses the neutral color. |
| `timeZone` | empty | An IANA zone name. Empty uses the viewer's own time zone. |
| `showSubs`, `showRaids`, `showChatters`, `showSongs`, `showBits`, `showFollowers`, `showRedemptions`, `showTopCommands` | on | One switch per section. |
| `metrics` | all | The numbers the widget reads. |
| `labels` | English words | The words on the screen. |

The default `thanks` line is general: "Thanks for watching! You spent {duration} with us." A channel that wants its own words sets the `thanks` label in its own settings. The words "coding, tunes and vibes" belong to Stoney's channel only.

A stored widget with no `layout` key gets `credits`. This is the intended new default for every channel.

#### 4.3 How to edit it

The widget file is small and has five parts, each with one short comment: settings, data, sections, cards, styles. To change the words, change a label. To change the look, change a setting. To change the type sizes, change the variables at the top of the credits styles.

#### 4.4 The `grid` layout (Stoney's personal look)

Stoney's own recap stays available as `layout: grid`, with `hueByDay` on and `timeZone` set to `Europe/Amsterdam`. Nothing in it was removed. Stat cards sit in a 12-column grid, grouped by importance:

1. Headline row: duration, peak viewers, messages, commands run.
2. Data cards: subscriptions, raids, chatters, songs, bits, followers, redemptions, top commands.

Rules for the card look: shadcn new-york tokens, concentric radius, one accent only on the headline row. No buttons (it is an overlay).

An empty card is hidden, not shown as zero with a made-up note. A stat the bot could not read shows a dash.

Timing: appears on the "Raid committed" signal. Holds `holdSeconds`. Then fades. A new stream clears it.

Nothing on the screen asks to subscribe or follow.

#### 4.5 Owner feedback on the preview (2026-10-16)

This history shaped the `grid` layout.

Stoney, verbatim: "Some small changes for the end credits like who subbed themselves, a top leader board for what commands and such bit it's nice. It does not need to be static, so use scrolling lists that repeat to your hearts content"

- Add a list of the people who subscribed themselves (not gifted), by name.
- Add leaderboards: the most-used commands, and similar top lists.
- The screen moves: long lists scroll and loop, end-credits style. The fixed grid above becomes the frame; lists inside it scroll and repeat.

Stoney, verbatim, on preview v2: "no, the person who gifted and the amount, and then each user who subscribed themselves. music is a top 5, not individual titles, just user. you are trying to fit too much into this page now". And: "please use CET" (shown as local Amsterdam time; CEST in summer).

- Subscriptions card: each gifter with their gift count, then each person who subscribed themselves. Gift recipients are not listed.
- Music card: top 5 requesters by request count. No song titles.
- Fewer blocks: one card per topic, no second list inside a card.
- A list only scrolls when it is longer than its card.

Stoney, verbatim: "can you make it a bit more on brand with my overlay?" and "can we pick a rainbow color for 31 days and pick the color of the current stream day?"

- The look copies the channel's own Leaderboard and Logo badge widgets: one hue `--base` with five shades (`--color-100` to `--color-900`), the 45-degree see-through card gradient with blur, the same font.
- The hue is fixed per stream, not animated: `(day - 1) * 360 / 31` degrees, where `day` is the day of the month the stream started (Amsterdam time). Day 1 is red; day 15 is green.

Stoney, verbatim, on preview v4 (avatar watermark, bottom-left of the Subscriptions card): "this needs to be more dynamic/fluid and react according to what happened every stream. i don't get 22 subs every stream. i like it but it may needs some fluid behavior. this also needs to be generated at the end of the stream live on my obs scene"

- Fluid layout: the grid is built from the blocks that have data this stream. Empty blocks are gone and the others grow to fill the space. A quiet stream (no subs, no raids) still fills the screen without gaps; a busy one scrolls its long lists.
- Card size follows content weight: a block with many rows gets more space than a block with one.
- The channel avatar is a faint watermark in the bottom-left of the first tall card. (Replaced on 2026-10-20, see below.)
Stoney, verbatim, 2026-10-20: "i want my avatar to show up always in the left bottom card"

- The bottom-left grid cell is always the streamer card: the channel's real Twitch profile image, large, with the channel name. It is one of up to 12 grid cells (4 x 3), so no data block is dropped while a cell is free (8 data blocks plus the streamer card are 9 cells); blocks with no data still drop out and the rest grow to fill the row.
- The grid has 12 layouts by cell count (1 to 12): 1, 2 and 3 cells are one row; 4 is 2 over 2; 5 is 3 over 2; 6 is 3 over 3; 7 is 4 over 3; 8 is 4 over 4; 9 is 3/3/3; 10 is 4/3/3; 11 is 4/4/3; 12 is 4/4/4. The streamer card is the first cell of the last row in every one. The old tall card is gone.
- The image is loaded with `crossorigin="anonymous"` so a PNG export of the recap is not tainted.

Stoney, verbatim, 2026-10-20: "the stream report was nice but it needs to show longer, at least 60 seconds, that leaves 30 seconds for my default ending scene."

- `holdSeconds` defaults to 60. The raid countdown is at least 90 seconds, so the recap holds 60 s and the ending scene keeps the last 30 s.
Stoney, verbatim, right after: "i want to trigger this as my ending scene triggered by the !raid command"

- Trigger: the `!raid` command. Its raid commit pipeline (§7) shows the recap as the ending scene, built live from that stream's data. No stream-offline trigger.

### 5. API

New read endpoint, additive: `GET /api/v1/dashboard/{channelId}/stream-recap?streamId=` next to `DashboardController.cs:98` (`stats`). It returns `StreamRecapDto`. Default `streamId` is the latest stream, ended or live. The numbers are counted from the event journal and tables in the Stream window (`StartedAt` to `EndedAt`, or now). The journal has no stream id (EventJournal.cs fields at :27-77), so the window is by time.

DTO fields: `stream` (id, start, end, durationSeconds, peakViewers, title, game), `followers`, `subs` (`new`, `resub`, `gift`, `total`), `giftSubs` (list of gifter display name and count, anonymous merged as "Anonymous"), `bits` (total, top list), `raidsIn` (list), `redemptions` (count, top titles), `songs` (count, list), `chat` (messages, uniqueChatters, topChatters), `commandsRun`. Each list is capped (default 5).

Stoney, verbatim (2026-10-17): "all those hand made endpoints... can we not get something simpler like one endpoint that you can ask for any metric of today's stream?"

Decision: this replaces the single-purpose recap endpoint. One endpoint `GET /api/v1/dashboard/{channelId}/stream-stats?streamId=&metrics=a,b,c` (default: latest stream, all metrics). Each metric is one class implementing `IStreamMetric` (key, typed result, compute over the stream window), registered in DI. A new metric is a new class, never a new endpoint. The response maps each requested key to its typed result; OpenAPI describes every metric shape, so no client sees `unknown`. An unknown key is a 400 naming the key. The recap widget and the `show_raid_recap` action request the metric list from the widget settings.

Stoney, verbatim: "if we can fold this into the api and sdk as a single call with all the options that would be way cleaner than adding more and more endpoints and extra sdk calls"

- SDK: one call, `NomNomz.data.streamStats({ stream?, metrics })` for widgets and the same shape as `NomNomz.api.stats.stream(...)` for scripts, both generated in `SdkRuntimeSurface.cs`. The return type is `Pick<NnzStreamMetricMap, K>` over the requested keys, so a wrong key is a type error. A new metric extends the map; it never adds an SDK method.

Contract rule: land the `server/openapi/v1.json` change in the same commit as the endpoint.

### 6. Widget

- New file `server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/raid_recap.vue`, a compiled Vue SFC like `now_playing.vue` and `top_cheerers.vue`.
- New entry in `FirstPartyWidgetCatalogue.cs` and in `SystemSurfaceNaturalKeys` (channel-owned system surface, provisioned by `IWidgetService.EnsureSystemWidgetAsync`, WidgetService.cs:255). It is not a gallery item.
- Settings: `holdSeconds`, block toggles, `accentColor`. Defaults in the catalogue and the schema in `WidgetSettingsSchemaProvider.cs`.
- Data: the widget receives the full `StreamRecapDto` as the data of one hub event, `raid_recap.show`, sent through `IWidgetEventNotifier.SendWidgetEventAsync` (IWidgetEventNotifier.cs:20). It never computes numbers itself, so the numbers cannot drift from the API.
- Widget test samples in `WidgetTestSamples.cs` may carry fake data for the gallery preview only, as today (WidgetTestSamples.cs:40).

### 7. Pipeline step

The existing `widget_event` action (WidgetEventAction.cs:25-80) already pushes an event to a widget. It needs a `data` payload, and the payload must be built at run time. Plan: a new action `show_raid_recap` that builds `StreamRecapDto` for the channel's latest stream and sends `raid_recap.show` to the `raid_recap` system widget. It is fail-closed like `widget_event`: if the widget is not open in a browser source, it returns a typed failure and does not throw.

Seeder: `RaidCommitFlowSeeder.BuildSteps()` (RaidCommitFlowSeeder.cs:181-194) gets `show_raid_recap` as the FIRST step, before `obs_streaming stop`. Reason: the stop step ends the broadcast, so the recap must go out first. `ContinueOnError: true`, so a missing widget never blocks the stop or the raid message.

Existing channels: the seeder skips any channel already wired (RaidCommitFlowSeeder.cs:86-99). A new platform content version and a migration-free upgrade path adds the step to channels that still carry the untouched seeded pipeline only. A streamer's own edited pipeline is never touched. Because the seeder text and the platform payload share `BuildSteps()` (RaidCommitFlowSeeder.cs:156), one edit covers both.

### 8. Open

- Average viewers per stream is not recorded (no code folds samples beside `PeakViewers`; checked with git grep for AverageViewers, AvgViewers). Add it to `StreamStatusPollingService` with a migration in both sets.
- A stream ending right after the raid may cut the screen. The streamer adds a wait step in the raid pipeline; v1 adds none.

## raid-defence

Read on master `8616138e7`, 2026-12-12. Writer: Arc's researcher. Nothing was built or changed.

Stoney, 2026-12-12: "A rate defense is not tied to a number. I think you have this all wrong. Like, this is also a very sensitive thing. Usually, when someone hate rates, it's someone we don't know. Like, it's not someone from the community. It's not someone we have ever seen in chat. The people in there are not part of the community. So usually it means a hate rate maybe carries 1 or 2 people that we may have seen, but everyone else is new. The raider is new. So this is also not something you can just easily brush off with something as simple as you just told it."
Stoney, 2026-10-11: "Never punish the wrong person." / "A big raid should indeed not be a false trigger either."

### 0. The core rule (one sentence)

The bot suspects a hate raid only when a wave of **strangers** (never seen in this community) shows a
**shared attack pattern** (hateful or copy-paste text, coordinated names or timing) that **known members do not
share**; then it **silences only those strangers** (restrict, hide from every output) and a person decides.

### 1. Signals: what tells a hate raid from a friendly raid

| Signal | Why it matters | Does the bot hold it? | Source |
|---|---|---|---|
| Ever chatted here before | Stoney: hate raiders are "not someone we have ever seen in chat" | Yes. Every message is stored per channel and user; spam defence already asks "has this user said anything here" | `server/src/NomNomzBot.Infrastructure/Moderation/SpamDefenseService.cs:878-899`; `Domain/Chat/Entities/ChatMessage.cs:20` |
| First seen, message count, follower, sub | Known members are safe | Yes: `FirstSeenAt`, `TotalMessages`, `IsFollower`, `IsSubscriber` | `Domain/Analytics/Entities/ViewerProfile.cs:29-39`; writer `Infrastructure/Analytics/ViewerProfileProjection.cs:90-97` |
| Days active here (hashed) | Separates a regular from a one-day visitor | Yes, per day | `Domain/Analytics/Entities/ChannelChatterDay.cs:26-47` |
| Trust tier (Untrusted to Established) | Established is immune before any scoring | Yes | `Domain/Moderation/SpamDefense/TrustTierLadder.cs:23-45`, `:90-95`, `:231` |
| Good standing in other NomNomzBot channels | A stranger here can be a known good viewer elsewhere | Yes (SemiTrusted tier) | `TrustTierLadder.cs:38`; `docs/community-safety.md:133-142` |
| Twitch low-trust flag (restricted, monitored, ban evader) | Twitch's own detector | Yes, from EventSub `channel.suspicious_user.*` | `Infrastructure/Platform/Eventing/Translators/WarningSuspiciousShieldTranslators.cs:108-133`; `TrustTierLadder.cs:134` |
| Account age of each chatter | 25% of hate-raid bots were made within 2 days of first use | Yes: Helix Get Users `created_at` | `SpamDefenseService.cs:797-799`; https://arxiv.org/html/2301.03946v1 (Han, Seering, Kumar, Hancock, Durumeric, Stanford) |
| Follow age | New follows just before the wave | Yes | `SpamDefenseService.cs:849-855` |
| Raiding channel: earlier raids, banned, network-blocked, account age | The raider's own history with us | Yes, stored per raid | `Infrastructure/Moderation/RaidAssessmentService.cs:53-75`, verdict `:122-127` |
| Who is inside a raid | Would name the raiders up front | **No.** `channel.raid` and the chat raid notice carry only the raiding channel and a count | https://dev.twitch.tv/docs/eventsub/reference/channel (Channel Raid: from/to broadcaster, `viewers`); https://dev.twitch.tv/docs/eventsub/reference/chat (raid object: user_id, user_name, user_login, viewer_count, profile_image_url) |
| First-time chatter flag on the message | Twitch shows it in its own UI | **No** field in EventSub `channel.chat.message` (chatter fields only) | https://dev.twitch.tv/docs/eventsub/reference/chat. We derive it from our own record (row 1) |
| Random-looking names | 99.6% of bot names were letter-digit strings like "y9y7n18r0g6raem" | Computable from the login | arXiv 2301.03946 (above) |
| Same text from many accounts | "canned hate", "largely identical across channels"; 98% identity attacks | Spam correlation exists (cohorts) | arXiv 2301.03946; `Infrastructure/Moderation/SpamCorrelationService.cs:53` |
| Speed | "In the majority of raids, all of the messages were sent in less than 16 seconds" | Message timestamps | arXiv 2301.03946 |

**Key finding.** The Stanford study found no direct evidence that hate raids used Twitch's raid button:
"we did not find direct evidence of this in our dataset" (arXiv 2301.03946). So the defence **cannot hang on the
raid event**. It must also open on a burst of strangers with no raid event at all.

### 2. What the platforms already offer, and how we lean on them

| Platform | Native tool | Bot access | Our use | Source |
|---|---|---|---|---|
| Twitch | Restrict (suspicious status): messages show only to mods | Yes: Helix Add/Remove Suspicious Status, scope `moderator:manage:suspicious_users` | Our "silence" action | `.claude/docs/design/moderation-safety-research-2026-10-10.md:19`, `:35`; code `Infrastructure/Moderation/ModerationService.cs:1568`, `:1601` |
| Twitch | Shield Mode bundle (chat modes, "No First-Time Chatters", verification, AutoMod level, ban terms) | On/off only; the bundle is set in Twitch UI | Turn on; never rebuild the bundle | paper `:129`; code `Infrastructure/Moderation/Lockdown/TwitchLockdownAdapter.cs:130` |
| Twitch | Verified chat (phone/email) for all, first-time chatters, or by account age 1 h to 6 mo | No API | Show "set on Twitch" with link | paper `:133`; https://blog.twitch.tv/2021/09/29/securing-your-chat-with-phone-and-email-verification (via search result; page not opened) |
| Twitch | Incoming raid filters: min/max viewers, raider channel account age, who may raid you | No API (UI only) | Recommend on the setup card | Dexerto, Dylan Horetski, 2022-08-26 https://dexerto.com/entertainment/twitch-reveals-three-new-features-to-help-combat-hate-raids-1914798; paper `:141`, `:1394` |
| Twitch | Followers-only, slow, unique chat | Yes: Update Chat Settings | Lockdown already drives them | paper `:1394`; `Domain/Moderation/SpamDefense/Lockdown.cs:55-61` |
| Kick | Followers-only (30+ day follow screens new accounts), slow, emote-only, account-age gate | No chat-mode API; no raid or host webhook event | Output silence + mod alert only | https://help.kick.com/en/articles/15065745-emergency-moderation-tools-on-kick; https://docs.kick.com/events/event-types; paper `:1258` |
| YouTube | Subscribers-only with minimum time, members-only, slow, hold inappropriate (Basic/Strict), blocked words | No raid concept; chat-mode API not offered | Output silence + mod alert only | https://support.google.com/youtube/answer/9826490; paper `:1258` |

Rule: the platform guards the door (raid filters, verified chat, Shield). The bot guards what it owns: its
overlays, alerts, TTS, rewards, games and currency, plus the Twitch restrict call.

### 3. How other tools decide, and what went wrong

| Tool | How it decides | Problem | Source |
|---|---|---|---|
| Sery_Bot | "maintains a known bot list and uses pattern detection"; hate raids "detects and stops these automatically" | No public criteria. Admits "no automated system is perfect"; fix is "Simply unban them" (punish first, undo later) | https://docs.sery.bot/understanding-protection/ |
| Wick (Discord) | Join-rate record; "heat" panic mode needs "a set number of raiders", then times out raiders on any message; "Regular members are never touched" | Kicking all new accounts "leads to a loss of genuine new members"; short timeouts get waited out | https://docs.wickbot.com/intro/features; paper `:309-310` |
| Discord | Verification levels (10 min membership), raid protection | Room-level only | paper `:1836` |
| Fossabot | No raid or hate-raid page in its docs index | not checked beyond the index | https://fossabot.com/docs/llms.txt (grep: no raid, spam or protect page) |
| Twitch | Verified chat, Shield, raid filters | All UI-only; static; streamer must pre-set them | paper `:40`, `:141` |

Lesson: every tool keys on **newness alone** (account age, join rate). That is the blunt answer our own doc forbids:
"removing every new account, drives away real newcomers" (`docs/community-safety.md:95`).

### 4. The response: silence first, decide second

Base rule: `docs/community-safety.md:105-119` (silence first), `:121` (being present is never an offence), `:126` (regulars are safe).

To **suspected strangers in a confirmed wave** the bot does:
1. Restrict on Twitch (only mods see their lines). On Kick and YouTube: no restrict exists, so step 2 only.
2. Hide them from every output: alerts, overlays, overlay chat, TTS, song requests, rewards, games, currency.
3. Hold their raid/follow alerts in a queue instead of dropping them (released on undo).
4. Turn Shield Mode on (Twitch), if the streamer allowed it. Bot-started Shield ends when the wave closes.
5. Post one short note to mods (no public chat notice that gives attackers a stage, paper `:466`).

The bot **never**: bans or times out on its own in this flow; touches a known member; acts on a stranger who only
watches or who writes normal text; acts on viewer count alone.

**Undo, one click each**: "Friendly raid: release all" (removes every restriction of the wave, releases held
alerts, ends bot-started Shield); "Release" per person on the user card; "Ban all restricted" stays a mod's
own click with a confirm (open question Q1).

### 5. False-trigger cases

| Case | What happens | Why it does not trip |
|---|---|---|
| Big friendly raid from a stranger channel (9001 viewers) | Many strangers, many first messages | Text is varied and not hostile; no shared attack pattern. Size is never a signal |
| One troll inside a friendly raid | One stranger writes hate | One account is not a wave; normal spam defence handles that one line |
| Raid from a new friend | Raider has 0 earlier raids, verdict `unknown` | `unknown` opens a watch window only; no action without the pattern |
| Viewbot | Viewer count jumps, nobody talks | Presence is never an offence; no messages, no pattern |
| Known members quote the hate to complain | Same words as the attack | Known members are excluded before scoring (`TrustTierLadder.cs:90-95`) |
| Hate raid with no raid event | Bots just join chat | Wave also opens on a stranger burst, not only on `channel.raid` |
| Raid from a banned or network-blocked channel | Verdict `hostile` | Watch window opens at strict settings; still needs the pattern to silence people |

### 6. Spec draft

**Terms.** *Known member*: chatted here before the wave, or follower older than the wave, or sub/VIP/mod, or tier
Known or higher, or SemiTrusted, or operator-granted. *Stranger*: none of these. *Wave*: a time window that opens on
`channel.raid`, on the chat raid notice, or on a burst of first-time strangers.

**Decision (pattern, not a count).** A wave becomes a suspected hate raid when all three hold:
- A. Most chatters in the wave are strangers (known members are about 1 or 2 at most, per Stoney).
- B. Two or more strangers share an attack mark: a flagged hateful line, the same or near-same text, or
  names that look generated and were created close together.
- C. Known members in the same window do not share that mark.
A `hostile` raiding channel or a Twitch low-trust flag makes B easier (one shared mark is enough); it never skips B.
Only strangers who carry the mark, or who later carry it, are silenced. Strangers who write normal text stay untouched.

**What the streamer sees.** A banner in the dashboard shell: "Possible hate raid. 14 strangers silenced. Your
community is not affected." with one primary button "Friendly raid: release all" and a secondary "Review".
Review opens the wave list: each person, why (the mark, the message), account age, release button.

**Reference mockup (Stoney 2026-12-12: "we made a mock up with how things would play out remember?").**
`https://dev.nomercy.tv/posts/layout-mockups/3-live-split.html?ch=qtkitte&practice=raid`, the "Practice run:
hate raid" on the layout C (Live split) chat page. The build follows its flow, with restrict in place of ban:
- A stage strip on the chat page: Calm, Watch, Raid, Over, with a one-line head and text per stage
  ("Hate raid in progress, held back" once Shield Mode or followers-only is on).
- Four meters: new accounts in the last minute, messages a second, follows a minute, flagged lines a minute.
- One next-step button at a time: Watch → "Turn on followers-only"; Raid → "Turn on Shield mode"; then the
  wave review ("Review N raid accounts…"). In this build the review list restricts, never bans.
- The review list is ticked by default, each row can be unticked ("Untick anyone you are not sure about"),
  so no undeserved restriction. Release all stays the one primary button of the banner.
- Held lines are reported to mods as one summary every few seconds, never one bot line per message.
- A "Practice a hate raid" entry in the chat More menu runs a made-up raid in the same view, nothing reaches
  Twitch (it uses the existing `RaidDrillService`).
- The mockup's "Mass ban…" dialog is replaced by restrict across channels only (O2, S-MASSBAN-O2-BUILD).
Sibling surfaces it must match: `dashboard/src/views/dashboard/chat/components/ModToolsPanel.vue` (already lists
raid assessments), `views/dashboard/stream/RaidRulesPanel.vue`, `views/dashboard/settings/spam-defense`,
`views/dashboard/settings/trust-policy`. Layout is a proposal, not a build.

**Settings (defaults).**

| Setting | Default |
|---|---|
| Raid defence | On |
| Watch window after a raid | 10 min (same as `RaidArrivalWindow`, `SpamDefenseService.cs:872`) |
| Stranger burst opens a wave | On |
| Turn on Shield Mode when suspected | Ask streamer once at setup (Q2) |
| Hide silenced strangers from outputs | On (cannot be turned off while restricted) |
| Auto-close a wave after quiet | 15 min with no new marked stranger (Q3) |

**Failure model.** Restrict call fails (scope missing, rate limit): output silence still applies, mods get an alert
naming the gap. Shield call fails: alert, nothing else changes. Helix Get Users fails: account age is "unknown",
which is never counted as evidence. Bot restarts mid-wave: wave and members are stored, so release still works.
EventSub raid event lost: the stranger burst still opens a wave. Kick/YouTube: output silence and mod alert only,
the dashboard says so plainly.

**Data change (both migration sets: Postgres `Infrastructure/Platform/Persistence/Migrations` and
`NomNomzBot.Migrations.Sqlite`).** New `RaidWave` (id, broadcaster, provider, opened at, trigger: raid/notice/burst,
raid assessment id nullable, state: watching/suspected/released/closed, decided by, closed at). New
`RaidWaveMember` (wave id, platform user id, known or stranger, mark, silenced at, released at, released by).
Settings: new columns on `SpamDefensePolicy` (`Domain/Moderation/Entities/SpamDefensePolicy.cs`).

**Test cases** (made-up accounts; raid payload from Twitch's documented example: from `1234`/`cool_user`, to
`1337`/`cooler_user`, `viewers` 9001, https://dev.twitch.tv/docs/eventsub/reference/channel):
1. Friendly big raid: example raid, then 40 strangers post varied friendly lines. Assert no restrict call, no held alert, wave closes `closed`.
2. Hate raid via raid: example raid, 20 strangers with generated names post the same hateful line. Assert 20 restrict calls, 20 members hidden from TTS and alerts, 0 bans, banner shows 20.
3. Known member caught in the crowd: case 2 plus 2 known members posting the same line in protest. Assert the 2 are not restricted.
4. Hate raid with no raid event: 15 strangers, same text, within 16 s. Assert a `burst` wave opens and silences them.
5. Release all: after case 2, click release. Assert 20 remove-restrict calls, held alerts released, bot-started Shield off.
6. Viewbot: example raid with 9001 viewers and no messages. Assert no action.
7. One troll in a friendly raid: case 1 plus one hateful stranger. Assert only the normal per-message filter acts; no wave suspicion.
8. Restrict fails (fake Helix 403): case 2. Assert output silence holds and one mod alert names the missing scope.
9. Restart mid-wave: case 2, rebuild services, release. Assert all 20 released.

### 7. Open questions only Stoney can answer

- Q1. Earlier you said hate raids should be auto-banned ("but i do want to have hate raids and follow bots and best viewer spam to be autoban", paper `:106`; `docs/community-safety.md:150`). This draft never bans on its own. Keep restrict-only, or ban after a mod's confirm, or ban automatically after N minutes with no release?
- Q2. May the bot turn Shield Mode on by itself, or only offer it?
- Q3. Should a wave close on its own after quiet, or only when a person closes it?
- Q4. What counts as "seen before": any message ever, or a message within the last N months?

### Checked

| Source or code path | Result |
|---|---|
| Plan `SHORTCOMINGS-EXECUTION-PLAN.md:59-63`, `:1761-1777` | read |
| `moderation.md` raid lines (grep "raid", "shield", "suspicious") | read |
| `docs/community-safety.md:95-160`, `:490-516` | read |
| Commit a906a6e12: `RaidAssessmentService.cs`, `RaidAssessment.cs`, `RaidAssessmentHandler.cs` | read |
| `ViewerProfile.cs`, `ViewerProfileProjection.cs`, `ChannelChatterDay.cs`, `TrustContext.cs`, `ChannelCommunityStanding.cs` | read |
| `TrustTierLadder.cs`, `SpamDefenseDefaults.cs`, `SpamDefenseService.cs:435-450`, `:797-899` | read |
| `WarningSuspiciousShieldTranslators.cs`, `ModerationService.cs` restrict/shield, `TwitchLockdownAdapter.cs:130` | grep |
| Dashboard siblings (`ModToolsPanel.vue`, `RaidRulesPanel.vue`, settings folders) | listed |
| Grimoira workspace_search (repo nomnomzbot) / recall "hate raid defence ..." | search: "Workspace search unavailable: set CLAUDE_PROJECT_DIR"; recall: 59 hits, only old raid-command chat, nothing on defence; grep used |
| dev.twitch.tv EventSub reference channel + chat | read (suspicious_user section not reached: not checked on the web, code used) |
| help.twitch.tv raids and Shield Mode pages | not checked (script-only page / 404); paper quotes used |
| arxiv.org/html/2301.03946v1 | read |
| docs.sery.bot understanding-protection + raids | read |
| docs.wickbot.com/intro/features | read |
| fossabot.com/docs + llms.txt | read (no raid docs) |
| help.kick.com emergency tools; docs.kick.com event types | read |
| support.google.com/youtube/answer/9826490 | read |
| Dexerto 2022-08-26 (raid filters) | read |
| Twitch blog 2021-09-29 verified chat | search summary only, page not opened |

## massban-research

Builds on `moderation.md`. Not legal advice; no lawyer read this.
Stoney, 2026-12-12, verbatim: "I don't know what to do with the mass bands. They are a sensitive thing, and I don't know how we can do this right without getting people in trouble and without getting ourselves in trouble. So this needs to be completely researched."
Stoney, 2026-12-12, verbatim: "No more questions, figure out what is best for the product in the long run."

### Decision (settled by Arc on Stoney's instruction; build in S-MASSBAN-O2-BUILD)

- Bulk ban stays inside the acting mod's own channel.
- Across channels the bot only ever restricts (Twitch suspicious-user RESTRICTED), never bans, and only in channels whose streamer opted in. That channel's own mods ban or clear.
- This covers the network nuke (`NetworkNukeService.cs:50`), the admin network block and the blocked-term sweep.
- The owner-token leg (P3, a ban on the streamer's token that the streamer's mod did not ask for) is removed.
- The ban reason never travels. Another channel sees only "restricted after a ban in channel X".
- A DPIA (`massban-dpia-2026-12-12.md`) and one privacy-policy line ship in the same release. No lawyer for now.
- P1 (`Scope=all_moderated` ban and unban) is removed; it returns 400 (S-MASSBAN-P1-REMOVE closed, `ModerationControllerRemovedScopeTests.cs`).
- A request-plus-decision-card (O3, S-MOD-DECISION-CARD) may come later on top.

### Why

- Twitch itself spreads a ban as a restrict or flag, not a ban (Shared Ban Info: two-way consent per channel pair, restrict by default; no API). Shared Chat bans last only for the session.
- Twitch Developer Agreement: a tool must not create functionality that violates Twitch's Terms; Twitch Data may not be shared with third parties without permission; no defamatory material (a shared reason like "hater" is a risk); Twitch may terminate at will; delete end-user data on request. Community Guidelines name "malicious brigading" as harassment.
- Kick: "Mass-banning followers, attacking other channels, or organising counter-action puts your account at risk". YouTube API policies: Authorized Data may not be shown to anyone but the authorizing user. Our mass-ban code is Twitch-only.
- EU: a shared ban record is personal data about nuisance conduct; the Dutch DPA lists such "zwarte lijsten" as DPIA-mandatory. Our policy rests on legitimate interest, so an objection (GDPR Art 21) must be answerable; Art 14 requires telling the person within a month; hosted NoMercy Labs plus streamers look like joint controllers (Art 26).
- Harm: one wrong ban hits every switched-on channel at once and the viewer gets N appeals; a ban on the streamer's token shows the streamer as banner on Twitch; community view (Twitch forum): report the account rather than cross-ban.

### Code state that drove it (master 8616138e7)

P1 all_moderated ban (no opt-in, no hold, no batch row, no notice; removed). P2 `actions/mass-ban` (`MassBanConsentService`, `MassBanChannelPlanner`): mod opt-in is a free-text note, not the streamer's word. P3 owner-token leg (to remove). P4 shared-chat trust web (`SharedBanService`): matches Twitch scope, low risk. P5 admin network block (`NetworkBlockService.cs:36`, central operator-run list, "vendetta" shape). P6 network nuke (`NetworkNukeService.cs:50`).

### Corrections to the 2026-10-10 paper

Shared Ban Info cap: launch reporting says 30 (the paper said 50; current value not checked). The mass-ban endpoint now checks `moderation:massban` (floor still plain Mod, `ActionDefinitionSeeder.cs:248`). "Attacked from the body" is fixed (`MassBanChannelPlanner.cs:50-73`); the free-text opt-in half of S-MOD-ATTACKED-PROOF is open.

### Not checked

help.twitch.tv Shared Ban Info and safety.twitch.tv harassment pages (404), Kick developer terms, current Discord developer policy (403), WP65 text, exact national defamation law. Sources: Twitch Developer Agreement (12/04/2024), Twitch API reference (Ban User, Suspicious Status), Twitch blog 2020-12-09 and 2024-09-24, TechCrunch 2022-07-21, help.kick.com mass-harassment guide, YouTube API Developer Policies, gdpr-info.eu Art 14, 21, 26, Staatscourant 2019-64418.

## moderation-safety-research

Owner request, verbatim: "i like you to do deep research on moderation tooling that help streamers, moderators and viewers to keep the platform safe and fun, and cover all shortcommings of twith lacking proper oversight on its users. i want this to be a dedicated research paper in plain english terms that have all the other work folded in, and every already settled on things reevaluated and pulled out of the other docs and reorganized into one plan. leave no stone unturned"

"PLAN" means `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`. It owns every open slice and its done-when. This file keeps the conclusions and the settled decisions. The raw Twitch, product and source surveys, the per-order tables and the coverage ledger were removed once the decisions existed. Slices that shipped were closed in PLAN (for example S-MOD-BANLIST, S-MOD-LOCKDOWN, S-MOD-PROTECTION-STATUS, S-MOD-ECHO-AFTER-FILTER, S-MOD-MASSBAN-FLOOR, S-MOD-OPTIN-VISIBILITY, S-MOD-OWNER-WATCH, S-MOD-YOUTUBE-GAPS, S-MOD-ROUTER-UNBAN, S-MOD-OWN-ACTION-LOG, S-MOD-PLATFORM-INBOUND-FILTER, S-MOD-TEMPLATE-ESCAPE, S-MOD-WHISPER-FALLBACK, S-SPAM-FOLLOWBOT-WIRE, S-SPAM-SEED-CORPUS; `git log --grep "close S-MOD"`).

Terms: Ban = removal from one channel with no end time. Timeout = ban with an end. Restrict = Twitch suspicious-user status RESTRICTED (only mods and streamer see the user's messages). Monitor = ACTIVE_MONITORING. Mass ban = one moderator asks for a ban of one account in many channels. Request = one mass-ban ask to one channel. Entrust = a streamer gives one named moderator the mass-ban power for their channel. Decision card = what a channel's mods see for a request: who, why, last messages, "Ban here too". Queue = chat message waiting for a mod. Lockdown = room-wide chat tightening during an attack.

### 1. The owner's words (verbatim)

The incident of 2026-10-10: a mass ban of turk_bert / not_turk_bert was done by hand through the API, and a streamer caught by that user said:

- "here is some feedback from one of the streamers caught tonight by that user, and we agree that this is a dangerous tool that can be abused for self-gain. WE MUST ENSURE THAT USERS NEVER GET BANNED FOR THE WRONG REASON" (PLAN)
- thecodedrift: "Yep, and one bad node can ruin the trust layer" / "it's the auto-ban that causes issues. But flag+notify is usually just as effective"
- thecodedrift: "if you centralize ban authority, you'll both be targeted and hated because you cannot trust every leaf in the node" / "Bluesky went through this with ban lists, where a few centralized "lists" suddenly became personal vendetta tools"
- thecodedrift: "What's missing is me knowing why someone was banned from stoney's channel, seeing the last N messages, and with one click going "yeah, fuck that guy""
- Owner VETO: "that is because i VETO'd the decition as system owner and i vouch to not abuse my powers, and stand by my community. mass bans are for accounts that only spread hate and insults or cause harm to the community"
- "dude... i want to ban someone off all channels i manage for  easily, i had tasked you with this feature"
- "mods with this power should be aware of the consequenses of abusing it" / "a dispute on someone's stream should never result in using that tool" / "so basically we need to join our heads together and decide which mods can be objective with this power"
- "a system that sends a message in chat that says: this user is marked. could work"
- "but i do want to have hate raids and follow bots and best viewer spam to be autoban"
- "i have a trust scoring system that looks at your ban status on all channels part of the system and based on that it either lets things slide or acts"
- "an established viewer mentioning "i am tired of those best viewers spam" should not trigger the ban because they say best viewers"
- "right, i think we SHOULD fill the list. just so twitch starts paying attention about the fact that we joined forces to do THEIR job"
- "streamers can "entrust" a mod with this power."
- "the powers in my hand are to make it auto cleanup permanently banned accounts"
- "that is my primary goal, close the gaps twitch leaves open."
- "i am tired of playing whack-a-mole on 32 channels"
- "EVERYTHING must update live and fast, that includes all other pages on the dashboard, no delayed states"
- Answers 2026-10-10: "1: leadmods and up." / "2: opt outs should be an option for the broadcaster to make, and mods can use their own judgement on what channels the mass ban should cover, so the toggles should persist across sessions and changes should persist at toggle time."
- 2026-10-05: "bans happen! only when the streamer is live there is a need to hold them back. the actively botted channel will not need the allow command. bans happen when streamers are offline."
- 2026-10-08: "a streamer should never have to deal with hate raids, spam or other stuff that twitch and youtube come short when it comes to veing vigilant. it MUST be reliable, configurable and easy to reach and easy to understand. all monitoring must be flawless."

### 2. Conclusions

1. A ban across channels is a request, not a command (Kick warns that mass-banning followers and counter-action puts an account at risk; Bluesky shared lists became vendetta tools).
2. Twitch gives the "silence first" tool: Helix Add/Remove Suspicious Status (`moderator:manage:suspicious_users`; no Get). Code calls it (`ITwitchModerationApi.cs:316`, `:340`; `TwitchModerationApi.cs:937`); only the manual route uses it (`ModerationService.cs:1357`).
3. Twitch has no list of restricted users. Keep our own record from `channel.suspicious_user.*` events.
4. Twitch Shared Ban Info has no API (max 50 partner channels, consent per pair). "Fill the list" can only mean real Twitch bans.
5. Twitch hides these settings from bots: verified chat, Block Hyperlinks, permitted terms, private blocked terms, ban-evasion level, Shield Mode bundle, mod comments, Lead Moderator role, raid filters, appeals and reports. The dashboard shows "set this on Twitch" with a link and never pretends to control them (S-MOD-TWITCH-ONLY-SETTINGS).
6. AutoMod API trap: an update overwrites every field; a one-field update nulls `overall_level`. Always send the full set (S-MOD-PASSTHROUGH-TESTS). The map of 5 help categories to 8 API fields is unconfirmed by Twitch.
7. Twitch timeout cap is 1,209,600 s. Raider names are unknown until they talk.
8. Hate raids are identity attacks; scam links and impersonation are open; Block Hyperlinks exempts mods and VIPs, so our own link filter must also check VIPs.
9. Mature tools warn first and can undo: every automatic action needs a one-click "this was wrong" (S-MOD-WRONG-ACTION-REPORT).
10. Own output has gaps: the TTS censor has 24 mild words and no normalisation; alerts, command echoes, reward input, quotes, media titles and Discord text have no filter; lockdown stops Twitch chat only; a chat-filter delete must not run the command or keep the overlay line (the last is shipped).
11. Admin and security gaps: one stolen session or key can start a 1000-account batch (S-MOD-BAN-RATE-STEPUP); the nuke confirmation and "attacked" list come from the caller (S-MOD-NUKE-CAPS-AUDIT, S-MOD-ATTACKED-PROOF); act-as tokens have no limits (S-MOD-IMPERSONATION-LIMITS); streamer notice and per-leg actor audit are uneven (S-MOD-NOTICE-ALL-PATHS, S-MOD-ACTOR-AUDIT); an admin cannot revoke all sessions of a user (S-MOD-REVOKE-SESSIONS); automation keys have no brakes (S-MOD-APIKEY-LIMITS).
12. Token custody (S-TOKEN-*): a disconnect revokes locally only, not at the provider (S-TOKEN-REVOKE-ON-DISCONNECT); one root env-var key opens every tenant (S-TOKEN-KEY-CUSTODY); no kill switch (S-TOKEN-KILL-SWITCH); scopes grow with use (S-TOKEN-LEAST-SCOPE); no token-read audit or hourly validate (S-TOKEN-AUDIT, S-TOKEN-USE-AUDIT); federation sender and signing key (S-FEDERATION-SIGNED-REQUESTS). Order: revoke-on-disconnect, kill switch, key custody, audit, least scope, federation.
13. Multi-platform: Kick and YouTube have no chat-mode API, X Live has no chat-moderation API. Show "not available on this platform" with a reason, and run blocked-term logic bot-side (shipped for chat, S-MOD-PLATFORM-INBOUND-FILTER). Open: lockdown on Kick and YouTube where the API allows (S-MOD-LOCKDOWN-MULTI, S-SAFETY-ROOM-MODES), capability flags (S-MOD-CAPABILITY-FLAGS), EventSub topics with no consumer: `automod.settings.update`, `automod.terms.update`, `channel.chat_settings.update`, `channel.chat.user_message_hold`, `channel.chat.user_message_update` (S-MOD-EVENTSUB-CONSUMERS), rate-limit pacing for mass ban (S-MOD-RATE-HEADERS), cross-platform ban needs proof two accounts are one person (S-MOD-CROSS-PLATFORM-BAN), projection rebuild hard-codes Twitch (S-MOD-PROJECTION-PROVIDER, `ModerationProjectionService.cs:253`, `:296`).
14. Other harms (slices open): doxxing terms (S-MOD-DOX-TERMS, S-SAFETY-DOXX), fake names (S-SAFETY-FAKE-NAME), self-harm and minors (S-MOD-OTHER-HARMS, S-MOD-PHRASE-ALERT; alerts only, never an automatic action), clips (S-MOD-CLIP-WATCH, S-MOD-CLIP-TITLE-CHECK), redemption and poll text (S-MOD-TEXT-GATE), moderator burnout (S-MOD-MOD-LOAD). TTS incidents (Alfie 2019, Neuro-sama 2023, Nothing Forever 2023) all ended in a streamer suspension, so the filter runs before speech.
15. Direction: no mass-report automation (evidence pack for Twitch's own report flow, S-MOD-EVIDENCE-PACK); no central ban list (S-SPAM-NETWORK stays blocked, it shares signatures never bans; S-SHAREDBAN-FEDERATE-OUT delivers a published ban as a request, never a ban).

### 3. Lessons from other tools (kept as design rules)

- Shared lists turn into vendetta tools; the list title itself can harm; mass reporting is a second vendetta tool.
- Do not announce an attack repeatedly: it draws attackers (S-MOD-ANNOUNCE-RATELIMIT). Username similarity is not proof of evasion.
- Warn first; keep one meaning per word; bulk actions need a queue, progress and a report; blunt responses hurt real newcomers; escalate on repeats.
- A filter must be tested before it saves; an invalid regex is refused (S-MOD-FILTER-TEST). A removal log must persist.
- Rules must be visible and explainable (SD7). Show policy, severity and strike count in a notice; a won appeal undoes the action.
- Decide on purpose whether our bot's own posts are filtered. We must never look like Twitch.

### 4. Settled decisions

Rule: the owner's newest words win by date; the 2026-10-10 words are the newest.

- Mass ban: one switch per moderated channel, off at the start, saved at the click; the broadcaster's refusal wins (S-MASSBAN-OPTIN-TOGGLES). Being a moderator is the trust; `!allow massban` stays lead moderator and up. Entrust names who holds the power, not where it reaches (S-MASSBAN-ENTRUST).
- Mass-ban power is a named Critical grant (`moderation:nuke` for network nuke; mass ban has its own row, shipped). Two grants: origin (who may ask) and entrust per target.
- A switched-on channel bans at once, an own, attacked or offline channel bans at once, a live switched-on channel waits for `!allow massban`; a switched-off channel gets a decision card, restricted while it waits (guard h). An accepted request ends as a real Twitch ban. Every request carries evidence.
- Mass-ban reasons: hate, insults, harm only. Local actions keep all reason chips. Local bans get a 10 s Undo; a cross-channel request is undone by withdrawing it.
- System-owner VETO may skip the accept step for one batch, named and visible.
- Auto-ban only at high confidence for hate raids, "best viewers" spam and proven follow bots (S-SPAM-AUTOBAN, S-FOLLOWBOT-AUTOBAN); never for Trusted and up; established viewers only get a flag (S-SPAM-CONTEXT-TRUST, S-MOD-PASSTHROUGH-TESTS).
- A ban elsewhere may raise the watch level to Monitor, never cause a ban alone. Risk multiplies, never adds; trust weights are editable settings (S-MOD-RISK-WEIGHTS).
- Dry run is the default for 7 days; build the replay first (Q11, recommended).
- "Hold": mass ban = "waiting for a decision"; chat filters = "queue" (S-CHATFILTER-HOLD).
- One live protection card (S-SAFETY-MONITOR), one oldest-first queue (S-UF-M6a, S-MOD-QUEUE-ONE-LIST), one shared notes store (S-UF-M1a), one user hub with a floor per tab (S-USER-HUB), live everywhere (S-LIVE-EVERYWHERE), decision card as the core (S-MOD-DECISION-CARD), mass-ban history with deciding mod (S-MASSBAN-HISTORY, S-MASSBAN-REQUESTER-RECORD; nothing revokes the power on its own, the count is shown).
- Role name is LeadModerator, display "Lead Moderator". Users see role names, never numbers.
- Lockdown: S-MOD-LOCKDOWN (shipped) owns the spike banner and the automatic trigger; S-SPAM-LOCKDOWN-WIRE wires the trigger; S-MOD-LOCKDOWN-OUTPUT extends it to alerts, TTS and overlay chat.
- Safe default for a channel with no mods (S-MOD-ZERO-MOD-PRESET).
- Community data is real platform data only; a failed load never shows an empty list.

### 5. Questions

Settled: follow bots auto-ban, chatters spared (Q1); mod's own judgement per channel, streamer's word for a channel without our bot (Q3); nothing revokes the power on its own (Q5).

Recommended, not yet confirmed by Stoney:

- Q2 Who may press "Ban here too" in a target channel: LeadModerator and up, plus the streamer.
- Q4 Shared Chat: a partner may choose "accept this session's bans at once" for that session only.
- Q6 Nuke reversal: no time limit (spec said 24 h).
- Q7 A request nobody decides: restriction lifts after 7 days and the requester is told.
- Q9 A ban elsewhere may raise a viewer to Monitor here, never a ban.
- Q10 The "this user is marked" message goes to mods only.
- Q11 Spam dry run: build the replay first.
- Tokens: hosted refuses large streamers' tokens by the streamer's own choice; each self-host registers its own Twitch app; a throwaway Twitch app and test account are needed for the live revoke tests (only Stoney can make them); a cloud KMS or HSM only if hosted ever runs for third parties; a provider-revoke failure still completes the local disconnect and retries; the written incident mail to legal@twitch.tv comes from Stoney with a runbook template; a wrong root key stops the app on hosted and self-heals on self-contained (Stoney's call).

### 6. Doc lines still to change

- `research.md` section user-flow-behavioral-spec-2026-10-03 (line numbers below refer to the old file): M5 mass ban (:573-589), undo/withdraw (:582), reason chips (:547), M7 vs lockdown (:613-622), X2 row (:1036).
- `spec/moderation.md` :392-411, ~425-445; `spec/spam-defense.md` header :26-34 (the two named slices are built), :645-668, :740-743, :756-759, section 6.1.
- Code: `MassBanChannelPlanner.cs:216-224` still follows the 2026-10-05 live-only hold rule; the 2026-10-10 rule needs a code slice.
