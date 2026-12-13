# Spec: moderation, spam and raid defence

> Merged on 2026-12-13 from 5 files. Moderation, spam defence, raid defence and engagement specs. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bff8fb930`.

Sources:

- `design/spec/moderation.md` (2026-10-09)
- `design/spec/spam-defense.md` (2026-11-29)
- `design/raid-defence-spec-2026-12-12.md` (2026-12-12)
- `design/spec/engagement.md` (2026-10-28)
- `design/2026-06-16-moderation.md` (2026-09-30)

<!-- merged-from: design/spec/moderation.md | last change 2026-10-09 -->

# Moderation — Interface Specification (implementable)

**Subsystem area:** bans, timeouts, automod settings, moderation action log, network-nuke batch + reversal, shared bans, viewer reports.

**Status:** the locked-schema **target** spec; the subsystem is **partly built** and the code departs from it in several places (below). Namespace is `NomNomzBot.*` in every `.cs` file; folders/products are `NomNomzBot.*`.

> **Implementation status (2026-09-30).** The moderation module is live in `server/src/NomNomzBot.{Domain,Application,Infrastructure}/Moderation/` (module-first — every path in this spec is under those folders, not the layer-first `Entities/Moderation`, `Services/Moderation`, `DTOs/Moderation` folders the original text used). Built and serving: ban/timeout/unban/warn/clear-chat, moderator roster, Twitch-relayed shield mode / blocked terms / unban requests / suspicious users, the automod queue, chat filters, the escalation ladder, viewer reports, user notes and history, network nuke, shared bans (both legs), the J.4/J.5 projections, spam defence and trust-and-safety review. Differences that matter are called out in place with **Built today** / **As built** notes. Whether to rewrite this spec to the as-built shape, or to migrate the code to the target shape, is an **open owner decision** — until then the sections below stay the target and the notes record the truth. Tracker ids used below: **S-VIEWER-RESTRICTION-D1**, **S-CHATFILTER-HOLD**, **S-MOD-PIPELINE-ACTIONS**.

**Grounding:**
- Locked schema — Domain J (Moderation), tables J.1–J.11; cross-cut O.8 `ModerationAuditLog`. `.claude/docs/design/2026-06-16-database-schema.md`.
- Design — `.claude/docs/design/2026-06-16-moderation.md` (unified queue, network-nuke split-by-safety, shared-chat ban propagation, evidence-packet-not-mass-report).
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

> **Pre-existing-code reconciliation (binding for the owner).** The live `IModerationService`, `ModerationDtos`, `ModerationController` use `string broadcasterId`/`string channelId`, `int ruleId`, and a free-form `Configuration` key/value bag (`shield.mode`, `blocked-terms`). This spec is the **locked-schema rebuild target**: `BroadcasterId` widens `string`→`Guid` (schema §1.1, owner decision #1), rule ids become the first-class `ChatFilters.Id (bigint)` / `AutoModConfigs.Id (guid)`, and the `Configuration`-bag automod/shield/blocked-terms storage is replaced by `AutoModConfigs` (J.7) + `ChatFilters` (J.6). **Extend the existing `IModerationService`** (same file, same name) to the surface below — do not create a parallel `IModerationServiceV2`. The existing four-built-in-rule `AutomodConfigDto` shape is superseded by `AutoModConfigDto` (J.7-shaped) below; migrate callers. New capabilities (queue, nuke, shared-bans, reports, notes, filters, trust) land as **sibling interfaces** in the same `NomNomzBot.Application.Services.Moderation` namespace, each one responsibility.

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

**Not built** from the catalogue below: `ModerationActionAppliedEvent`, `ModerationActionRevertedEvent`, `ModerationQueueItemEnqueuedEvent`, `ModerationQueueItemResolvedEvent`, `NetworkNukeRevertedEvent`, `ViewerReportFiledEvent`, `ChatSettingsUpdatedEvent`, `ShieldModeUpdatedEvent` (built as the Began/Ended pair), `ChatAnnouncementSentEvent`, `ChannelVipChangedEvent` (built as Added/Removed), `ChannelModeratorRemovedEvent` (built as `ModeratorRemovedEvent`), `UserBlockListChangedEvent`, `SuspiciousUserTreatmentUpdatedEvent` (built as `SuspiciousUserUpdatedEvent`). The action facts the projection and dashboard consume are the Twitch-relayed events above; the `moderation_action` provenance is a `Record` row, not a J.2 table.

The catalogue that follows is the **design target**.

```csharp
namespace NomNomzBot.Domain.Moderation.Events;

using NomNomzBot.Domain.Moderation.Enums;

/// <summary>A mod action was applied (local, shared-chat, nuke fan-out, or federation). One per ModerationAction row.</summary>
public sealed record ModerationActionAppliedEvent(
    long ActionId,
    ModerationActionType ActionType,
    Guid TargetUserId,
    string? TargetTwitchUserId,
    Guid ActorUserId,
    ModerationActorKind ActorKind,
    ModerationActionOrigin Origin,
    Guid? NetworkNukeBatchId,
    int? DurationSeconds,
    string? Reason
) : DomainEventBase;

/// <summary>A prior mod action was reverted (unban/untimeout, or un-nuke unit). Carries the reversing action id.</summary>
public sealed record ModerationActionRevertedEvent(
    long RevertedActionId,
    long RevertingActionId,
    ModerationActionType ActionType,
    Guid TargetUserId,
    Guid ActorUserId,
    Guid? NetworkNukeBatchId
) : DomainEventBase;

/// <summary>An item entered the unified queue (automod hold / viewer report / bot flag).</summary>
public sealed record ModerationQueueItemEnqueuedEvent(
    long QueueItemId,
    ModerationQueueSource Source,
    Guid TargetUserId,
    string? AutoModCategory,
    long? ChatMessageId
) : DomainEventBase;

/// <summary>A queue item was resolved (approve/deny/timeout/ban inline).</summary>
public sealed record ModerationQueueItemResolvedEvent(
    long QueueItemId,
    ModerationQueueStatus Status,
    string? ResolutionAction,
    Guid ResolvedByUserId
) : DomainEventBase;

/// <summary>A network-nuke batch finished fanning out. ChannelCount = channels actually actioned.</summary>
public sealed record NetworkNukeExecutedEvent(
    Guid BatchId,
    Guid OriginBroadcasterId,
    Guid InitiatedByUserId,
    Guid? TargetUserId,
    string? TargetTwitchUserId,
    int ChannelCount
) : DomainEventBase;

/// <summary>A network-nuke batch was reversed. Status = reverted (all) or partial (some legs failed).</summary>
public sealed record NetworkNukeRevertedEvent(
    Guid BatchId,
    Guid OriginBroadcasterId,
    Guid RevertedByUserId,
    NetworkNukeStatus Status,
    int RevertedChannelCount
) : DomainEventBase;

/// <summary>
/// Opt-in shareable event: a LeadModerator ban on the origin channel during an active Shared Chat session.
/// Delivered cross-instance via the federation bus; partner accepts iff it opted in + trusts the origin.
/// </summary>
public sealed record SharedChatBanIssuedEvent(
    long OriginActionId,
    Guid OriginBroadcasterId,
    string OriginTwitchChannelId,
    Guid TargetUserId,
    string TargetTwitchUserId,
    Guid ActorUserId,
    string? Reason,
    string SharedChatSessionId
) : DomainEventBase;

/// <summary>A viewer report was filed; feeds the queue and (optionally) an evidence packet.</summary>
public sealed record ViewerReportFiledEvent(
    long ReportId,
    Guid ReportedUserId,
    Guid? ReporterUserId,
    int EvidenceCount
) : DomainEventBase;

/// <summary>A user's trust/heat score was recomputed past a threshold that may trigger auto-action.</summary>
public sealed record UserHeatThresholdCrossedEvent(
    Guid SubjectUserId,
    decimal HeatScore,
    decimal Threshold
) : DomainEventBase;

/// <summary>Chat conversation controls changed (slow / follower-only / subs-only / emote-only / unique-chat / non-mod delay).</summary>
public sealed record ChatSettingsUpdatedEvent(
    bool? SlowModeEnabled,
    int? SlowModeWaitSeconds,
    bool? FollowerModeEnabled,
    int? FollowerModeDurationMinutes,
    bool? SubscriberModeEnabled,
    bool? EmoteModeEnabled,
    bool? UniqueChatModeEnabled,
    int? NonModeratorChatDelaySeconds,
    Guid ActorUserId
) : DomainEventBase;

/// <summary>Shield Mode was toggled for the channel (emergency lockdown on/off).</summary>
public sealed record ShieldModeUpdatedEvent(
    bool IsActive,
    Guid ActorUserId,
    string ModeratorTwitchUserId
) : DomainEventBase;

/// <summary>A chat announcement was sent (color = blue/green/orange/purple/primary).</summary>
public sealed record ChatAnnouncementSentEvent(
    string Color,
    Guid ActorUserId
) : DomainEventBase;

/// <summary>A VIP grant/removal was applied via Helix. Granted=true on add, false on remove.</summary>
public sealed record ChannelVipChangedEvent(
    Guid TargetUserId,
    string TargetTwitchUserId,
    bool Granted,
    Guid ActorUserId
) : DomainEventBase;

/// <summary>A moderator was removed from the channel via Helix (mod-grant is owned by the roles subsystem; this is the Twitch-native demotion leg).</summary>
public sealed record ChannelModeratorRemovedEvent(
    Guid TargetUserId,
    string TargetTwitchUserId,
    Guid ActorUserId
) : DomainEventBase;

/// <summary>A Twitch unban request was resolved (approved/denied) by a moderator.</summary>
public sealed record UnbanRequestResolvedEvent(
    string UnbanRequestId,
    Guid TargetUserId,
    string TargetTwitchUserId,
    UnbanRequestStatus Status,
    Guid ResolvedByUserId,
    string? ResolutionText
) : DomainEventBase;

/// <summary>The broadcaster's personal block list changed (block/unblock — distinct from a channel ban or shared-ban).</summary>
public sealed record UserBlockListChangedEvent(
    string TargetTwitchUserId,
    bool Blocked,
    Guid ActorUserId
) : DomainEventBase;

/// <summary>A suspicious user's monitoring treatment was changed (none/active-monitoring/restricted).</summary>
public sealed record SuspiciousUserTreatmentUpdatedEvent(
    Guid TargetUserId,
    string TargetTwitchUserId,
    SuspiciousUserTreatment Treatment,
    Guid ActorUserId
) : DomainEventBase;
```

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

> **Not yet enforced — S-CHATFILTER-HOLD.** `ChatFilterExecutionHandler` treats `Hold` (and `Flag`) as a logged no-op today: it only writes a debug line and neither degrades to `Delete` + a review-queue entry nor holds anything. Everything below is the intended behaviour.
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

> **Built today:** `ChannelModerationStanding` (`NomNomzBot.Domain/Moderation/Entities/ChannelModerationStanding.cs`) — one row per **platform identity**, unique on `(BroadcasterId, Provider, UserId)` where `UserId` is that platform's **raw user-id string** (max 64), with `Standing` (`muted`|`shadowbanned`|`blacklisted`), `Reason`, `CreatedByUserId`, `CreatedAt`/`UpdatedAt`; written by `IModerationService.SetModerationStandingAsync` / `ClearModerationStandingAsync` (string channel id, `operatorUserId`, `targetUserId`, `provider`), surfaced as `ModerationStandingDto` / `SetModerationStandingRequest`, routes `POST|DELETE /channels/{channelId}/moderation/users/{userId}/standing`, action key `moderation:suspicioususer:write` (LeadModerator). The one-row-per-human `ChannelViewerRestriction` keyed on `Users.Id` described in this spec (the **D1 target**) is **not built**; migrating the code to it is tracked as **S-VIEWER-RESTRICTION-D1**.

### 3.2 `IAutoModConfigService` — automod settings (J.7) + filters (J.6)

```csharp
namespace NomNomzBot.Application.Moderation.Services;

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;

public interface IAutoModConfigService
{
    /// Reads the single AutoModConfig (J.7) for the channel; returns a default-shaped config (not persisted) if none exists. Read-only.
    Task<Result<AutoModConfigDto>> GetConfigAsync(Guid broadcasterId, CancellationToken ct = default);

    /// Upserts the AutoModConfig (J.7) and pushes Twitch-native automod level via Helix; diffs the blocklist-type ChatFilter terms against Twitch and pushes the delta via Helix POST/DELETE /moderation/blocked_terms (scope moderator:manage:blocked_terms), reading current terms via GET /moderation/blocked_terms; sets BlockedTermsSyncedAt. Returns persisted config.
    Task<Result<AutoModConfigDto>> SaveConfigAsync(Guid broadcasterId, SaveAutoModConfigRequest request, CancellationToken ct = default);

    /// Lists custom ChatFilters (J.6) for the channel, paged. Read-only.
    Task<Result<PagedList<ChatFilterDto>>> ListFiltersAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);

    /// Inserts a ChatFilter (J.6) (regex/blocklist/link_policy). Validates the regex compiles. Returns created filter.
    Task<Result<ChatFilterDto>> CreateFilterAsync(Guid broadcasterId, CreateChatFilterRequest request, CancellationToken ct = default);

    /// Patches an existing ChatFilter (J.6). Returns updated filter. Fails NOT_FOUND if absent/soft-deleted.
    Task<Result<ChatFilterDto>> UpdateFilterAsync(Guid broadcasterId, long filterId, UpdateChatFilterRequest request, CancellationToken ct = default);

    /// Soft-deletes a ChatFilter (J.6). Idempotent-safe; returns NOT_FOUND if absent.
    Task<Result> DeleteFilterAsync(Guid broadcasterId, long filterId, CancellationToken ct = default);
}
```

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

### 3.7 `IUserContextService` — per-user mod panel (notes J.3, history J.4, trust J.5)

```csharp
namespace NomNomzBot.Application.Moderation.Services;

public interface IUserContextService
{
    /// Aggregated per-user context: pinned+recent notes (J.3), rollup counts (J.4), trust/heat (J.5), recent actions (J.2), current bot-side standings (J.12 — one per platform identity; empty = normal). Read-only.
    Task<Result<UserContextDto>> GetContextAsync(Guid broadcasterId, Guid subjectUserId, CancellationToken ct = default);

    /// Adds a shared UserNote (J.3). Returns created note. Content is [PII-scrub].
    Task<Result<UserNoteDto>> AddNoteAsync(Guid broadcasterId, Guid authorUserId, Guid subjectUserId, AddUserNoteRequest request, CancellationToken ct = default);

    /// Toggles UserNote.Pinned (J.3). NOT_FOUND if absent.
    Task<Result<UserNoteDto>> SetNotePinnedAsync(Guid broadcasterId, long noteId, bool pinned, CancellationToken ct = default);

    /// Soft-deletes a UserNote (J.3). NOT_FOUND if absent.
    Task<Result> DeleteNoteAsync(Guid broadcasterId, long noteId, CancellationToken ct = default);
}
```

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

### 3.9 `IChatControlService` — chat & channel controls (Group B)

Twitch-native chat/channel knobs that are **Helix-relayed, not row-owned** here: chat settings, Shield Mode, announcements, and the bot's own chat color all mutate Twitch state via `ITwitchHelixClient` (Helix sub-clients). The single persisted bit is `AutoModConfigs.ShieldModeActive` (J.7, new column — Twitch is the system of record for the live toggle; the flag is a denormalized cache for dashboard reads without a Helix round-trip). Each write fires the matching §2 event + appends `ModerationAuditLog` (O.8, `EventType=action_taken`); none writes a `ModerationAction` row (these aren't per-target actions).

```csharp
namespace NomNomzBot.Application.Moderation.Services;

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;

public interface IChatControlService
{
    /// Reads current chat settings from Helix (GET /chat/settings). Read-only.
    Task<Result<ChatSettingsDto>> GetChatSettingsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// Patches chat settings via Helix (PATCH /chat/settings — slow/follower-only/subs-only/emote-only/unique-chat/non-mod delay). Only set fields change. Fires ChatSettingsUpdatedEvent + audit. Returns the post-update settings.
    Task<Result<ChatSettingsDto>> UpdateChatSettingsAsync(Guid broadcasterId, Guid actorUserId, UpdateChatSettingsRequest request, CancellationToken ct = default);

    /// Reads Shield Mode status from Helix (GET /moderation/shield_mode), reconciling the AutoModConfigs.ShieldModeActive cache. Read-only.
    Task<Result<ShieldModeStatusDto>> GetShieldModeAsync(Guid broadcasterId, CancellationToken ct = default);

    /// Toggles Shield Mode via Helix (PUT /moderation/shield_mode); upserts AutoModConfigs.ShieldModeActive (J.7); fires ShieldModeUpdatedEvent + audit. Returns the post-update status.
    Task<Result<ShieldModeStatusDto>> SetShieldModeAsync(Guid broadcasterId, Guid actorUserId, bool isActive, CancellationToken ct = default);

    /// Sends a chat announcement via Helix (POST /chat/announcements, color blue/green/orange/purple/primary). Fires ChatAnnouncementSentEvent + audit. No row written.
    Task<Result> SendAnnouncementAsync(Guid broadcasterId, Guid actorUserId, SendAnnouncementRequest request, CancellationToken ct = default);

    /// Updates the BOT's own chat name color via Helix (PUT /chat/color, user:manage:chat_color on the bot identity). Cosmetic; fires no moderation event, appends audit only. Returns the applied color.
    Task<Result<string>> UpdateBotChatColorAsync(Guid broadcasterId, Guid actorUserId, string color, CancellationToken ct = default);
}
```

> **Identity note.** `UpdateBotChatColorAsync` is the only Group-B call made on the **bot** identity (`user:manage:chat_color`); the rest use the broadcaster/moderator identity exactly like the §3.1 direct actions. `SendAnnouncementAsync` uses `moderator:manage:announcements`; Shield Mode `moderator:manage:shield_mode`; chat settings `moderator:manage:chat_settings`. All are **progressive** scopes (requested when the feature is enabled), per the `TwitchScopeRequirements` map (`twitch-helix.md` §9).

### 3.10 `IModerationDirectoryService` — VIP / moderator / unban-request / block-list / suspicious-user writes (Group C)

The Twitch-native directory/treatment mutations that complete the moderation write surface. Each relays through the §3.3 `ITwitchModerationApi` Helix legs (VIP/moderator via `AddVipAsync`/`RemoveVipAsync`/`RemoveModeratorAsync`; unban-requests/blocks/suspicious-users via their Helix endpoints). VIP/moderator/block/suspicious changes fire the matching §2 event + audit (O.8); none writes a `ModerationAction` row (those are target-message/ban actions, not directory edits). Unban-request *resolve* additionally writes a `ModerationAction(unban, origin=local)` when the resolution approves and lifts the standing ban.

```csharp
namespace NomNomzBot.Application.Moderation.Services;

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;

public interface IModerationDirectoryService
{
    /// Grants VIP via Helix (POST /channels/vips). Fires ChannelVipChangedEvent(Granted=true) + audit. Surfaces Twitch's VIP-slot-limit as a Result.Failure.
    Task<Result> AddVipAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, CancellationToken ct = default);

    /// Removes VIP via Helix (DELETE /channels/vips). Fires ChannelVipChangedEvent(Granted=false) + audit.
    Task<Result> RemoveVipAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, CancellationToken ct = default);

    /// Removes a Twitch moderator via Helix (DELETE /moderation/moderators). Fires ChannelModeratorRemovedEvent + audit. The mirrored ManagementRole demotion is owned by the roles subsystem reacting to the resulting EventSub channel.moderator.remove, not written here.
    Task<Result> RemoveModeratorAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, CancellationToken ct = default);

    /// Lists pending Twitch unban requests via Helix (GET /moderation/unban_requests). Read-only. Twitch scope `moderator:read:unban_requests` (progressive).
    Task<Result<PagedList<UnbanRequestDto>>> ListUnbanRequestsAsync(Guid broadcasterId, UnbanRequestQuery query, CancellationToken ct = default);

    /// Resolves a Twitch unban request via Helix (PATCH /moderation/unban_requests, status approved/denied). Twitch scope `moderator:manage:unban_requests` (progressive). On approve, also writes ModerationAction(unban, origin=local) + bumps UserModerationHistory. Fires UnbanRequestResolvedEvent + audit. Returns the resolved request.
    Task<Result<UnbanRequestDto>> ResolveUnbanRequestAsync(Guid broadcasterId, Guid actorUserId, ResolveUnbanRequestRequest request, CancellationToken ct = default);

    /// Adds to the broadcaster's personal block list via Helix (PUT /users/blocks). Distinct from a channel ban / shared-ban. Fires UserBlockListChangedEvent(Blocked=true) + audit.
    Task<Result> BlockUserAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, CancellationToken ct = default);

    /// Removes from the broadcaster's personal block list via Helix (DELETE /users/blocks). Fires UserBlockListChangedEvent(Blocked=false) + audit.
    Task<Result> UnblockUserAsync(Guid broadcasterId, Guid actorUserId, string targetTwitchUserId, CancellationToken ct = default);

    /// Updates a suspicious user's treatment via Helix (PUT /moderation/suspicious_users — none/active_monitoring/restricted). Twitch scope `moderator:read:suspicious_users` (progressive). Fires SuspiciousUserTreatmentUpdatedEvent + audit.
    Task<Result> UpdateSuspiciousUserAsync(Guid broadcasterId, Guid actorUserId, UpdateSuspiciousUserRequest request, CancellationToken ct = default);
}
```

> **No new rows.** Unban-requests, blocks, and suspicious-user treatment are **Twitch-owned state** — moderation relays the call and emits its event/audit but persists no Domain-J table for them (Twitch is the system of record; the dashboard reads them live via the `List*`/`Get*` Helix reads). The lone exception is the `unban → ModerationAction(unban)` row when an unban request is *approved*, which reuses the existing J.2 ban-reversal path. Suspicious-user *detection* arrives via EventSub `channel.suspicious_user.*` (owned by the EventSub subsystem); this service only writes the treatment back.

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

**Kept/retyped from existing `ModerationDtos.cs`:** `ModerationActionResult(bool Success, string? Message)` (kept). `ModerationActionLog` retyped — `ModeratorId`/`TargetUserId` become `Guid`, adds `Origin`, `IsReverted`. `BannedUserDto` kept. The old `AutomodConfigDto`/`AutomodLinkFilterDto`/`AutomodCapsFilterDto`/`AutomodBannedPhrasesDto`/`AutomodEmoteSpamDto` and `ModerationRuleListItem`/`ModerationRuleDetail`/`CreateModerationRuleRequest`/`UpdateModerationRuleRequest`/`ModLogEntryDto` are **superseded** by the J.6/J.7-shaped records below; remove after migrating callers.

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

// ── AutoMod config (J.7) ───────────────────────────────────────────────────
public sealed record AutoModConfigDto(
    Guid Id, bool IsEnabled, int OverallLevel, IReadOnlyDictionary<string,int> CategoryLevels,
    int HeldMessageTimeoutSeconds, bool BlockHyperlinks, bool RequireVerifiedAccount,
    bool RequireVerifiedEmail, bool AutoTimeoutOnHeat, decimal? HeatTimeoutThreshold, DateTime? BlockedTermsSyncedAt);

public sealed record SaveAutoModConfigRequest
{
    public required bool IsEnabled { get; init; }
    public required int OverallLevel { get; init; }          // 0–4 (Twitch automod levels)
    public Dictionary<string,int>? CategoryLevels { get; init; }
    public int HeldMessageTimeoutSeconds { get; init; } = 300;
    public bool BlockHyperlinks { get; init; }
    public bool RequireVerifiedAccount { get; init; }
    public bool RequireVerifiedEmail { get; init; }
    public bool AutoTimeoutOnHeat { get; init; }
    public decimal? HeatTimeoutThreshold { get; init; }
}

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

// ── Chat & channel controls (Group B — Helix-relayed) ──────────────────────
public sealed record ChatSettingsDto(
    bool SlowMode, int? SlowModeWaitSeconds, bool FollowerMode, int? FollowerModeDurationMinutes,
    bool SubscriberMode, bool EmoteMode, bool UniqueChatMode, int? NonModeratorChatDelaySeconds);

public sealed record UpdateChatSettingsRequest
{
    public bool? SlowMode { get; init; }
    public int? SlowModeWaitSeconds { get; init; }              // 3–120 when SlowMode=true
    public bool? FollowerMode { get; init; }
    public int? FollowerModeDurationMinutes { get; init; }      // 0–129600
    public bool? SubscriberMode { get; init; }
    public bool? EmoteMode { get; init; }
    public bool? UniqueChatMode { get; init; }
    public int? NonModeratorChatDelaySeconds { get; init; }     // 2 | 4 | 6
}

public sealed record ShieldModeStatusDto(bool IsActive, string? ModeratorTwitchUserId, string? ModeratorName, DateTime? LastActivatedAt);

public sealed record SendAnnouncementRequest
{
    public required string Message { get; init; }              // ≤ 500 chars
    public string Color { get; init; } = "primary";           // blue | green | orange | purple | primary
}

// ── Moderation directory / treatment (Group C — Helix-relayed) ─────────────
public sealed record UnbanRequestDto(
    string UnbanRequestId, Guid TargetUserId, string TargetTwitchUserId, string TargetUsername,
    string Text, UnbanRequestStatus Status, string? ResolutionText, Guid? ResolvedByUserId,
    DateTime CreatedAt, DateTime? ResolvedAt);

public sealed record UnbanRequestQuery(int Page = 1, int PageSize = 25, UnbanRequestStatus Status = UnbanRequestStatus.Pending);

public sealed record ResolveUnbanRequestRequest
{
    public required string UnbanRequestId { get; init; }
    public required UnbanRequestStatus Status { get; init; }    // approved | denied
    public string? ResolutionText { get; init; }
}

public sealed record UpdateSuspiciousUserRequest
{
    public required string TargetTwitchUserId { get; init; }
    public required SuspiciousUserTreatment Treatment { get; init; }   // none | active_monitoring | restricted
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

**Thin request records added for controller binding** (namespace `NomNomzBot.Application.Moderation.Dtos`; design shapes — as built, several are named differently, see the route table):

```csharp
// TimeoutUserRequest + BanUserRequest are the canonical records in Contracts.Twitch (twitch-helix.md §4.1); the
// moderation controller binds those directly — NOT redeclared here (single owner, no duplicate).
public sealed record DeleteMessageRequest(string MessageId, Guid TargetUserId);
public sealed record WarnUserRequest(Guid TargetUserId, string Reason);
public sealed record SetReportStatusRequest(ViewerReportStatus Status);
public sealed record SetNotePinnedRequest(bool Pinned);
public sealed record SetModerationStandingRequest(string Provider, string Standing, string? Reason);   // BUILT TODAY (per platform identity); standing ∈ muted|shadowbanned|blacklisted. D1 target: SetViewerRestrictionRequest (§4)
public sealed record AddTrustedChannelRequest(Guid TrustedChannelId);
public sealed record SetShieldModeRequest(bool IsActive);
public sealed record SetChatColorRequest(string Color);   // bot's own chat color: blue/green/orange/… or hex (Prime/Turbo)
```

> The existing free-form `shield`, `blocked-terms`, `stats` actions on the current controller move to: `blocked-terms` → `ChatFilter(blocklist)` (J.6) plus the Twitch-native blocked-terms push (`IAutoModConfigService.SaveConfigAsync` → Helix `POST/DELETE /moderation/blocked_terms`, §3.2); `stats` → a `GetActionsAsync`-derived aggregate (or `IDashboardService`); `shield` → the first-class `IChatControlService.SetShieldModeAsync`/`GetShieldModeAsync` (§3.9, Helix Shield Mode via `ITwitchModerationApi`), persisted as the `AutoModConfigs.ShieldModeActive` cache column (J.7), NOT a `Configuration` key. These are migrations, not new surface — fold them in when porting the controller off `string` ids.

---

## 6. Pipeline actions

**As built, three moderation pipeline actions exist** — `BanAction` (`"ban"`), `TimeoutAction` (`"timeout"`) and `DeleteMessageAction` (`"delete_message"`) — in `NomNomzBot.Infrastructure/Moderation/PipelineActions/`. They implement the **live `ICommandAction`** (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`): `string ActionType`; `LocalizedText Category` and `LocalizedText Description` (localization **keys**, e.g. `pipeline.category.moderation`); `IReadOnlyList<PipelineActionFieldDescriptor> Fields` (the typed step form: `TwitchUser`, `Number`, `Text`, `ResourceId`, with `Required` / `Templated` flags); `bool ResolvesOwnTemplates`; and `Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action)`, reading params through `action.GetString("…")` / `action.GetInt("…", default)` and falling back to `ctx.Variables` (`target.id` → `user.id`). (The single-contract wording the earlier text attributed to `commands-pipelines.md` §3.13 — `Type` / `ExecuteAsync(ActionContext, CancellationToken)` / `context.Parameters` — is not the code.) **They call `IChatProvider` directly** (`BanUserAsync`, `TimeoutUserAsync`, `DeleteMessageAsync`), so no `ModerationAction` row, event or audit is written from a pipeline step; re-pointing them at `IModerationService` is part of the work below. **The missing actions — `warn`, `add_chat_filter_hit`, `apply_heat` — are tracked as S-MOD-PIPELINE-ACTIONS**, together with that re-point. Actions are discovered by the `ICommandAction` assembly scan; there is no manual registration.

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

In `NomNomzBot.Infrastructure/DependencyInjection.cs`. **As built, the moderation services are bound by the `*Service` naming-convention scan (`AddServicesByConvention`), event handlers by the `IEventHandler<>` scan, and pipeline actions by the `ICommandAction` scan** — the explicit lines below are the design listing, not code to add. All **Scoped** (per-request, DbContext-bound) except the stateless calculator. Profile-adapter variants are selected by `DeploymentProfile`/`App__DeploymentMode` exactly as the cache/bus/executor adapters.

```csharp
// Core moderation services — Scoped (DbContext / IUnitOfWork lifetime)
services.AddScoped<IModerationService, ModerationService>();                 // extend existing registration
services.AddScoped<IAutoModConfigService, AutoModConfigService>();
services.AddScoped<IModerationQueueService, ModerationQueueService>();
services.AddScoped<INetworkNukeService, NetworkNukeService>();
services.AddScoped<ISharedBanService, SharedBanService>();
services.AddScoped<IViewerReportService, ViewerReportService>();
services.AddScoped<IUserContextService, UserContextService>();
services.AddScoped<IModerationProjectionService, ModerationProjectionService>();
services.AddScoped<IChatControlService, ChatControlService>();               // Group B — chat/channel controls (Helix-relayed)
services.AddScoped<IModerationDirectoryService, ModerationDirectoryService>(); // Group C — VIP/mod/unban-request/block/suspicious
services.AddScoped<IModerationEscalationService, ModerationEscalationService>(); // auto-mod escalation ladder (J.10/J.11)

// Pipeline actions (ban / timeout / delete_message, and any added under S-MOD-PIPELINE-ACTIONS) are picked up by the
// ICommandAction assembly scan — no manual registration lines. The automod path is AutoModerationHandler, an IEventHandler
// discovered by the same kind of scan.

// Event handlers maintaining projections (Scoped, resolved per publish)
services.AddScoped<IEventHandler<ModerationActionAppliedEvent>, ModerationProjectionHandler>();
services.AddScoped<IEventHandler<ModerationActionRevertedEvent>, ModerationProjectionHandler>();
services.AddScoped<IEventHandler<ViewerReportFiledEvent>, ViewerReportQueueLinkHandler>();
```

**Deployment-profile adapter variants** (selected in the `App__DeploymentMode` switch, mirroring the existing DB/cache/bus/executor adapters):

| Capability | lite (self-host) | full / SaaS |
|-----------|------------------|-------------|
| Same-channel cross-platform fan-out (ban/timeout on every platform connection of the channel) | always on, in-process | always on, in-process |
| Shared-ban cross-instance delivery (`ISharedBanService` outbound + inbound) | in-process `IEventBus` locally; federation outbound only to configured trusted peers (`WebSocketRemoteEventBus` + mTLS `/federation/inbound`, `federation-oidc.md` §7) | federation event-bus (signed `SharedChatBanIssuedEvent` over `RedisRemoteEventBus` + `FederationPeers`) |
| Network-nuke fan-out target resolution | channels in the local DB the actor mods | local DB; cross-instance partner legs only via federation when enabled |
| Held-message expiry sweep (`IModerationQueueService.ExpireStaleAsync`) | `BackgroundService` + `PeriodicTimer` (single-instance safe) | same, behind `IRunOnceGuard` (no double-fire on multi-node) |

The eleven core service interfaces have **one implementation each** regardless of profile (they call profile-agnostic abstractions: `ITwitchHelixClient`, `IEventBus`, `IUnitOfWork`); only the federation/sweep edges are adapter-swapped, so no second impl set is needed. `IModerationEscalationService` is likewise profile-agnostic (pure DB + `IModerationService` delegation). `IChatControlService` and `IModerationDirectoryService` are pure Helix relays (Twitch is the system of record) — profile-agnostic, no adapter variants.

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

---

<!-- merged-from: design/spec/spam-defense.md | last change 2026-11-29 -->

# Spam & Bot Defense

Status: **partly built — the live chat path is wired; three pieces are open** (as-built 2026-09-30; design settled 2026-08-23)
Sibling spec: `moderation.md` (this spec extends it; it does not replace it)

**Design ledger — complete.** Decisions SD0–SD12 settled; L0–L5 specced; seed corpus built
(`data/spam-seed-corpus.md`); configuration surfaces specced (§6); moderation retraction merged
into `widgets-overlays.md` §2a and `tts.md` §3.4a; structural and consistency passes run.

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
- **Domain logic built, not wired:**
  - Follow-spike detection and the follow-bot block track (`FollowBotTrack`, `ChannelBaseline`) —
    **S-SPAM-FOLLOWBOT-WIRE**. The `FollowBotBlock` entity and the list/restore routes exist, but nothing
    writes a block.
  - Hate-raid lockdown (`Lockdown.Plan`, `LockdownWindow`) — **S-SPAM-LOCKDOWN-WIRE**. No caller applies a
    plan, and `LockdownWindow` has no persisted entity yet.
  - L1 account risk (`AccountRisk`) — unit-tested, but no live caller was found (grep, 2026-09-30); no slice
    id yet.
- **Open slices:** **S-SPAM-SEED-CORPUS** (load `data/spam-seed-corpus.md` into `SpamSignature`, §4.1),
  **S-SPAM-FOLLOWBOT-WIRE**, **S-SPAM-LOCKDOWN-WIRE**, **S-SPAM-NETWORK** (signature subscribe/contribute
  across instances — blocked on a NoMercy signature service that does not exist).

§9 Build Order lists the steps; the state of each is annotated there.

Defends every channel against the automated-spam economy that plagues Twitch and its
siblings: chat-promo bots, follow bots, view bots, and hate raids. The reference bar is
`Sery_Bot` — matched on capability, exceeded on transparency and operator control.

---

## 1. Problem

Three distinct attacks, commonly conflated:

| Attack | Shape | Correct response |
|---|---|---|
| **Chat promo spam** | An account joins, posts one promo message ("best viewers on the stream — TG @…"), leaves | Delete + ban. It will never chat again. |
| **Follow / view bots** | Thousands of accounts follow or lurk; they never chat | **Block**, not ban. A ban on an account that never speaks is wasted API budget and pollutes the ban list. |
| **Hate raid** | 50–500 accounts arrive in seconds, each posting slur/harassment content | Lockdown **first** (SD0), then ban each account on its own evidence (SD9) — never the cohort as a set. |

### 1.1 Why a word list loses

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

---

## 2. Decisions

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

---

## 3. Architecture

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

### L0 — Normalizer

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

### L1 — Account Risk

Account properties, cached per user per channel.

| Mark | Multiplier |
|---|---|
| Account age < 7d / < 30d / < 6mo | ×1.6 / ×1.3 / ×1.1 |
| Not following, or following < 24h | ×1.2 |
| Default profile (no avatar, empty bio, zero streams) | ×1.15 |
| Username matches generated-handle pattern (`word` + 4–8 digits, or high-entropy) | ×1.4 |
| First message ever in this channel | **×1.0 — a mark, never a multiplier** |
| Zero chat history across this instance's channels | **×1.0 — a mark, never a multiplier** |

#### L1.1 — L1 multiplies, it never adds (the lurker's-first-word rule)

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

#### L1.2 — Positive standing, checked first (SD11)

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

### L2 — Content Signals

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

### L3 — Correlation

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
  a ban on a silent account is wasted work). *(As built: domain logic built, not wired —
  `FollowBotTrack` + `ChannelBaseline` exist and are unit-tested, nothing calls them. S-SPAM-FOLLOWBOT-WIRE.)*

Baselines are per-channel and self-calibrating. A 50-viewer channel and a 50 000-viewer channel
must not share a threshold.

#### L3.0 — A campaign is a cohort of strangers (SD0)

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

#### L3.0.1 — Strangers start, regulars join: the exoneration window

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

#### L3.1 — Lurker protection (SD9)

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

### L4 — Scorer & Trust Tiers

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

#### L4.1 Established — the immunity invariant (SD8)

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

#### What counts as a posted link (owner decision 2026-10-11)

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

#### Owner correction 2026-10-12 — the review queue was all wrong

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

#### Owner correction 2026-10-12 — emoji are counted, never the mark

Owner words, verbatim:

> "using emoji's is not a reason to ban someone, twitch loves to do emotes and emoji's in chat. and they are inherritly not bad, but they can be abused. they should be counted but not BE the mark itself"

Settled rules:
- An emoji or an emote is never a reason to flag, remove or time out a message.
- Emoji and emotes are counted. The count may add weight to a message that another signal already marks.

Arc's reading (not settled):
- Every character that belongs to an emoji (the base, U+FE0F, a skin tone, a joiner between emoji, a flag tag sequence) is part of the emoji. None of them is cosmetic abuse.
- The count becomes a weak signal (`EmojiFlood`) only when emoji and emotes make up most of a long message. It never fires on its own: a message with `EmojiFlood` and no other signal gets confidence Zero and leaves no detection row.
- Cosmetic abuse stays for characters that hide text: a zero-width or bidi character between two letters, and stacked combining marks (zalgo).

#### Owner correction 2026-10-12 — the most active chatter was marked "New here"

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

### L5 — Enforcement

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

**Follow/view-bot track** issues **block**, never ban, and strips the follow. *(Domain logic built, not wired — S-SPAM-FOLLOWBOT-WIRE.)*

#### L5.1 — What "hold" and "lockdown" actually mean (SD12)

> **As built:** the lockdown plan (which platform controls to engage, with their prior values) is domain logic — `Lockdown.Plan`, `PlatformLockdownCapabilities`, `LockdownWindow` — and is unit-tested, but no live caller applies a plan and there is no persisted `LockdownWindow` entity: **domain logic built, not wired — S-SPAM-LOCKDOWN-WIRE.**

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

---

#### L5.2 — Who removes spam in a channel that did not onboard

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

---

## 4. The Signature Network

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

### 4.1 Seeding the corpus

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

---

## 5. Data Model

New entities under `Domain/Moderation/Entities/`:

| Entity | Purpose |
|---|---|
| `SpamSignature` | Kind (skeleton / domain), value, source (local / network / curated), corroborations, quarantine state, withdrawn-at, first-seen / last-confirmed |
| `SpamDetection` | One evaluation: message ref, normalized skeleton, signals fired + weights, score, action taken, reviewer verdict |
| `TrustTierPolicy` | Per-channel capability → minimum-tier table + channel toggles |
| `SpamCampaign` | A correlated cohort: window, member accounts, representative skeleton, action outcome |
| `FollowBotBlock` | Blocked account, **per-account** detection reason (required, non-null — SD9), spike batch ref, restored-at. *Entity built; nothing writes it until S-SPAM-FOLLOWBOT-WIRE.* |
| `ReporterTrust` | Per-channel contribution history and earned reporter score |
| `ViewerStanding` | Portable positive standing (SD11): mod/VIP/sub elsewhere, watch-time totals here and instance-wide, partner/affiliate, resolved tier + why |
| `LockdownWindow` | An SD0 room-tightening: platform, settings changed **and their prior values**, trigger, expiry, restored-at. *Domain class only — not persisted until S-SPAM-LOCKDOWN-WIRE.* |
| `SpamDefensePolicy` | Per-channel settings (§6), with a pinned/tracking flag per field |
| `SpamDefenseDefaults` | Platform-wide defaults every channel inherits until it pins a field (global, admin-edited) |

Extended: `UserTrustScore` gains the L1 component breakdown so a tier is explainable, not just a
number, plus the per-channel participation counters that earn **Established** (first-message-at,
message count, distinct-active-days, last-upheld-strike-at).

---

## 6. Configuration — every knob, two surfaces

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

### 6.1 The knobs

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

### 6.2 Dry run is the default, and it is the whole safety story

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

## 7. Frontend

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

---

## 8. Testing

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

### 8.1 Invariant tests — none of these may ever be allowed to rot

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

---

## 9. Build Order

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
   requirement and its viral-moment test in the same slice, for the same reason. *(Campaign correlation is
   built and wired. Follow-bot tracking: domain logic built, not wired — **S-SPAM-FOLLOWBOT-WIRE**.)*
6. L5 hate-raid lockdown. *(Domain logic built, not wired — **S-SPAM-LOCKDOWN-WIRE**.)*
7. Signature network: subscribe first, contribute + quarantine second. *(**S-SPAM-NETWORK** — blocked on a
   NoMercy signature service; the local store and quarantine are built.)*
8. Frontend surfaces, per step.

Steps 1–3 alone would have stopped the message that motivated this spec.

---

<!-- merged-from: design/raid-defence-spec-2026-12-12.md | last change 2026-12-12 -->

# Raid defence: research and spec draft (S-RAID-DEFENCE-SPEC)

Read on master `8616138e7`, 2026-12-12. Writer: Arc's researcher. Nothing was built or changed.

Stoney, 2026-12-12: "A rate defense is not tied to a number. I think you have this all wrong. Like, this is also a very sensitive thing. Usually, when someone hate rates, it's someone we don't know. Like, it's not someone from the community. It's not someone we have ever seen in chat. The people in there are not part of the community. So usually it means a hate rate maybe carries 1 or 2 people that we may have seen, but everyone else is new. The raider is new. So this is also not something you can just easily brush off with something as simple as you just told it."
Stoney, 2026-10-11: "Never punish the wrong person." / "A big raid should indeed not be a false trigger either."

## 0. The core rule (one sentence)

The bot suspects a hate raid only when a wave of **strangers** (never seen in this community) shows a
**shared attack pattern** (hateful or copy-paste text, coordinated names or timing) that **known members do not
share**; then it **silences only those strangers** (restrict, hide from every output) and a person decides.

## 1. Signals: what tells a hate raid from a friendly raid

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

## 2. What the platforms already offer, and how we lean on them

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

## 3. How other tools decide, and what went wrong

| Tool | How it decides | Problem | Source |
|---|---|---|---|
| Sery_Bot | "maintains a known bot list and uses pattern detection"; hate raids "detects and stops these automatically" | No public criteria. Admits "no automated system is perfect"; fix is "Simply unban them" (punish first, undo later) | https://docs.sery.bot/understanding-protection/ |
| Wick (Discord) | Join-rate record; "heat" panic mode needs "a set number of raiders", then times out raiders on any message; "Regular members are never touched" | Kicking all new accounts "leads to a loss of genuine new members"; short timeouts get waited out | https://docs.wickbot.com/intro/features; paper `:309-310` |
| Discord | Verification levels (10 min membership), raid protection | Room-level only | paper `:1836` |
| Fossabot | No raid or hate-raid page in its docs index | not checked beyond the index | https://fossabot.com/docs/llms.txt (grep: no raid, spam or protect page) |
| Twitch | Verified chat, Shield, raid filters | All UI-only; static; streamer must pre-set them | paper `:40`, `:141` |

Lesson: every tool keys on **newness alone** (account age, join rate). That is the blunt answer our own doc forbids:
"removing every new account, drives away real newcomers" (`docs/community-safety.md:95`).

## 4. The response: silence first, decide second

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

## 5. False-trigger cases

| Case | What happens | Why it does not trip |
|---|---|---|
| Big friendly raid from a stranger channel (9001 viewers) | Many strangers, many first messages | Text is varied and not hostile; no shared attack pattern. Size is never a signal |
| One troll inside a friendly raid | One stranger writes hate | One account is not a wave; normal spam defence handles that one line |
| Raid from a new friend | Raider has 0 earlier raids, verdict `unknown` | `unknown` opens a watch window only; no action without the pattern |
| Viewbot | Viewer count jumps, nobody talks | Presence is never an offence; no messages, no pattern |
| Known members quote the hate to complain | Same words as the attack | Known members are excluded before scoring (`TrustTierLadder.cs:90-95`) |
| Hate raid with no raid event | Bots just join chat | Wave also opens on a stranger burst, not only on `channel.raid` |
| Raid from a banned or network-blocked channel | Verdict `hostile` | Watch window opens at strict settings; still needs the pattern to silence people |

## 6. Spec draft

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

## 7. Open questions only Stoney can answer

- Q1. Earlier you said hate raids should be auto-banned ("but i do want to have hate raids and follow bots and best viewer spam to be autoban", paper `:106`; `docs/community-safety.md:150`). This draft never bans on its own. Keep restrict-only, or ban after a mod's confirm, or ban automatically after N minutes with no release?
- Q2. May the bot turn Shield Mode on by itself, or only offer it?
- Q3. Should a wave close on its own after quiet, or only when a person closes it?
- Q4. What counts as "seen before": any message ever, or a message within the last N months?

## Checked

| Source or code path | Result |
|---|---|
| Plan `SHORTCOMINGS-EXECUTION-PLAN.md:59-63`, `:1761-1777` | read |
| `moderation-safety-research-2026-10-10.md` raid lines (grep "raid", "shield", "suspicious") | read |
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

---

<!-- merged-from: design/spec/engagement.md | last change 2026-10-28 -->

# Interface Specification — Engagement Triggers Subsystem

**Status:** Implementable. Code the owner writes from this should compile first-try.
**Sources of truth:** locked schema `2026-06-16-database-schema.md` (Domain G — channel content); pipeline `commands-pipelines.md` (trigger kinds §4.1, `ITemplateEngine`); chat (the decorated `channel.chat.message` stream — `chat-decoration.md`); streams `stream-admin.md` (current live session); platform `platform-conventions.md` (`IEventBus`); roles `roles-permissions.md`.
**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; **explicit types — never `var`** (IDE0008 = error); async all the way; `Result<T>` over exceptions/null; Repository + `IUnitOfWork`; typed-interface DI, no MediatR, no Roslyn; `StatusResponseDto<T>`; `[ApiVersion("1.0")]`; Newtonsoft.Json; UUIDv7 `Guid` PKs; `BroadcasterId` `Guid`; soft-delete filter; PolyForm Noncommercial header on every source file.

> **Why.** "Welcome a first-time chatter", "shout out a returning regular", "reward a 50-stream watch streak" is the auto-greeting/loyalty-recognition layer every serious bot ships (StreamElements, Wizebot, Mix It Up) and the corpus had no *detect → act* layer over viewer activity. This subsystem detects three engagement moments from the chat stream (plus relays a fourth, Twitch's own modiversary notice) and fires them as **pipeline triggers**, so the streamer attaches whatever response they want (a message, bonus points, a TTS welcome). It owns the small per-viewer state needed to detect them; it adds no greeting *policy* — the pipeline decides. Fits the project's "personality is a core value" line.

---

## 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **Four trigger moments**, each a pipeline trigger kind. Three are **bot-detected from chat**: **`engagement.first_time_chatter`** (a viewer's first-ever message in this channel), **`engagement.returning_chatter`** (their first message *this stream*, having chatted before), **`engagement.watch_streak`** (they hit a configured consecutive-stream milestone). The fourth is **relayed from Twitch, not computed**: **`engagement.modiversary`** (a moderator's anniversary of moderating this channel — EventSub `channel.chat.notification`, `notice_type=modiversary`, translated by `ChannelChatNotificationTranslator` into `ModiversaryReachedEvent`; `Months` comes from Twitch's typed `modiversary.months`). The broadcaster's own notice and `shared_chat_modiversary` (another channel's mod) are ignored. Modiversary has no `EngagementConfig` toggle and no state row — it fires whenever a bound response exists. |
| D2 | **No greeting policy here — pure triggers.** The subsystem fires the event; the bound pipeline does the greeting/reward. Event fields surface as `{{engagement.*}}` / `{{viewer.*}}` vars. |
| D3 | **Self-contained streak counter.** Engagement owns `ViewerEngagementState.ConsecutiveStreams` — incremented when a viewer is first seen in a *new* stream after being seen in the *previous* one, reset when they miss a stream. It does not depend on analytics (avoids a cross-spec read on the chat hot path). |
| D4 | **Dedup + opt-in.** Each chat-detected moment fires **once per viewer per stream** (greet-dedup via `LastGreetedStreamSessionId`); a per-channel `GreetCooldownSeconds` rate-limits bursts. Every trigger is **off by default** (`EngagementConfig`) — opt-in per the default-deny rule. |
| D5 | **Schema additions (Domain G):** **G.11 `EngagementConfig`** (per channel), **G.12 `ViewerEngagementState`** (per channel+viewer). |

---

## 1. Entities

Domain G. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`EngagementConfig`** | **G.11 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` **Unique** (one per channel); `FirstTimeChatterEnabled bool` (default false); `ReturningChatterEnabled bool` (default false); `WatchStreakEnabled bool` (default false); `StreakMilestonesJson text?` **[VC:JSON]** (`int[]`, e.g. `[5,10,25,50,100]`, or empty = every stream); `GreetCooldownSeconds int` (default 5); `ConfigSchemaVersion int`; `CreatedAt/UpdatedAt/DeletedAt`. |
| **`ViewerEngagementState`** | **G.12 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK Index; `ViewerUserId Guid` FK→`Users.Id`; `ViewerTwitchUserId string(50)` **[PII-hash]**; `FirstChatAt DateTime`; `LastChatAt DateTime`; `LastSeenStreamSessionId Guid?` (the stream they last chatted in); `LastGreetedStreamSessionId Guid?` (dedup, D4); `ConsecutiveStreams int` (D3); `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, ViewerUserId)`. |

A "stream session" id is the current live `Stream` row (`stream-admin.md`), resolved by `ILiveWindowResolver`; there is none when offline.

**Live-only rule.** The three chat-detected moments fire **only while live**: `EngagementChatActivityHandler` returns without touching state when no stream covers the message's timestamp. **Muted/shadowbanned skip:** a chatter with a bot-side moderation standing (J.12, `ModerationStandingFor`) triggers no engagement moment and no state update. Both checks run before the viewer lookup; a channel with no trigger enabled exits after one config read. Neither rule applies to `engagement.modiversary` (it is not chat-detected).

---

## 2. Domain events (→ pipeline triggers)

Inherit `DomainEventBase` (platform-conventions §2.0). Published via `IEventBus`; consumed by the trigger sources (§4).

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record FirstTimeChatterDetectedEvent : DomainEventBase
{
    public required Guid ViewerUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
}

public sealed record ReturningChatterDetectedEvent : DomainEventBase
{
    public required Guid ViewerUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
    public required int DaysSinceLastSeen { get; init; }
}

public sealed record WatchStreakMilestoneEvent : DomainEventBase
{
    public required Guid ViewerUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
    public required int StreakCount { get; init; }
}

// Relayed from Twitch (not bot-computed): no internal user Guid, the mod may have no Users row yet.
public sealed class ModiversaryReachedEvent : DomainEventBase
{
    public required string ViewerExternalUserId { get; init; }
    public required string ViewerDisplayName { get; init; }
    public required string ViewerLogin { get; init; }
    public required int Months { get; init; }
}
```

---

## 3. Service interface

Namespace `NomNomzBot.Application.Engagement`. Returns `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/Engagement/`.

```csharp
public interface IEngagementService
{
    // The chat hot-path hook (called once per inbound decorated chat message, while live). Upserts
    // ViewerEngagementState in one tx and fires at most one engagement event per the rules (D1/D3/D4):
    //  • no prior row              → FirstTimeChatterDetectedEvent
    //  • prior row, new stream      → ReturningChatterDetectedEvent (+ streak update; milestone → WatchStreakMilestoneEvent)
    //  • same stream / on cooldown  → state update only, no event
    // No-op (fast return) when the matching trigger is disabled in EngagementConfig.
    Task<Result> OnChatActivityAsync(Guid broadcasterId, EngagementSignal signal, CancellationToken ct = default);

    Task<Result<EngagementConfigDto>> GetConfigAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<EngagementConfigDto>> UpdateConfigAsync(Guid broadcasterId, UpdateEngagementConfigRequest request, CancellationToken ct = default);
}

public sealed record EngagementSignal(Guid ViewerUserId, string ViewerTwitchUserId, string DisplayName, Guid? CurrentStreamSessionId, DateTime At);
public sealed record EngagementConfigDto(bool FirstTimeChatterEnabled, bool ReturningChatterEnabled, bool WatchStreakEnabled, IReadOnlyList<int> StreakMilestones, int GreetCooldownSeconds);
public sealed record UpdateEngagementConfigRequest(bool FirstTimeChatterEnabled, bool ReturningChatterEnabled, bool WatchStreakEnabled, IReadOnlyList<int>? StreakMilestones, int GreetCooldownSeconds);
```

**Streak logic (D3):** on the first activity of a *new* `CurrentStreamSessionId`: if `LastSeenStreamSessionId` was the immediately-previous live session → `ConsecutiveStreams += 1`, else reset to `1`; if `ConsecutiveStreams` ∈ `StreakMilestones` (or milestones empty) → fire `WatchStreakMilestoneEvent`. "Immediately-previous" is resolved against the channel's stream-session order (`stream-admin.md`).

---

## 4. Pipeline triggers

Four `TriggerKind`s registered with the pipeline trigger registry (commands-pipelines §4.1): `engagement.first_time_chatter`, `engagement.returning_chatter`, `engagement.watch_streak`, `engagement.modiversary`. Each engagement domain event (§2) is matched to bound pipelines/event-responses by its own **trigger-source class** — `FirstTimeChatterTriggerSource`, `ReturningChatterTriggerSource`, `WatchStreakTriggerSource`, `ModiversaryTriggerSource` (`Infrastructure/Engagement/EventHandlers/EngagementTriggerSources.cs`). Each derives from `TwitchAlertHandlerBase<TEvent>`, so it logs to `ChannelEvents` and runs the configured `EventResponse` through `IEventResponseExecutor` (the one path every trigger source shares; dashboard replay re-runs the same vars). There is no single `EngagementTriggerSource`. Template vars: every source exposes `{{user}}`, `{{user.id}}`, `{{viewer.name}}`; plus `{{engagement.streak}}` (watch_streak), `{{engagement.daysSinceLastSeen}}` (returning_chatter), `{{engagement.months}}` and `{{engagement.years}}` (modiversary; whole years, or one decimal such as `7.5` — the template language has no arithmetic). No new pipeline *actions* — the greeting/reward is whatever actions the streamer wires (send_message, grant_currency, play_tts, …).

---

## 5. REST surface

Controller `EngagementController`, `[Route("api/v{version:apiVersion}/engagement")]`. `[Authorize]`; Gate-2 keys.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/config` | — | `StatusResponseDto<EngagementConfigDto>` | management / Moderator · `engagement:read` |
| PUT | `/config` | `UpdateEngagementConfigRequest` | `StatusResponseDto<EngagementConfigDto>` | management / Moderator · `engagement:write` |

Seed `engagement:read` (Moderator), `engagement:write` (Moderator; default = floor, so it cannot be lowered) in `roles-permissions.md`. The trigger *bindings* themselves are ordinary pipeline/event-response config (gated by the pipeline editor's `pipelines:write`).

---

## 6. DI & testing

`NomNomzBot.Infrastructure/Engagement/DependencyInjection.cs` (`AddEngagement()`): `IEngagementService` → `EngagementService` (Scoped); `EngagementConfigRepository` + `ViewerEngagementStateRepository` (Scoped); the four trigger-source classes (§4, consume the §2 events). `OnChatActivityAsync` is invoked from the chat-message processing path (after decoration, `chat-decoration.md`) — a single call per message, guarded by the enabled-flags fast-path so a fully-disabled channel adds ~one cache read.

**Tests (prove behavior):** a viewer's **first-ever** message fires `FirstTimeChatterDetectedEvent` exactly once and creates the state row (a second message fires nothing); a first message in a **new** stream after a prior stream fires `ReturningChatterDetectedEvent` with the right `DaysSinceLastSeen` and increments `ConsecutiveStreams`; **consecutive** streams raise the streak and a configured milestone fires `WatchStreakMilestoneEvent`, while a **missed** stream resets it to 1; greet-dedup (`LastGreetedStreamSessionId`) and `GreetCooldownSeconds` suppress repeats within a stream; a disabled trigger fires **nothing** (state still updates).

---

## 7. Decisions (resolved)

Three engagement trigger moments (D1); pure triggers, no greeting policy (D2); self-owned streak counter, no analytics dependency (D3); once-per-viewer-per-stream dedup + cooldown, off by default (D4); schema deltas G.11 `EngagementConfig` + G.12 `ViewerEngagementState` (D5).

---

<!-- merged-from: design/2026-06-16-moderation.md | last change 2026-09-30 -->

# Moderation Tooling — Design (implemented; spec/moderation.md is the contract)

Source: design dialogue 2026-06-16 (decisions via Q&A). The "tools *for* moderators" differentiator.

## Mod surface
- **Dedicated mod dashboard** — a mod's-eye view distinct from the streamer dashboard: action queue, quick actions, per-user context. Gated ≥ Moderator; what's visible/doable scales with level.

## Core tools
- **Unified action queue:** AutoMod-held messages + viewer reports + bot flags in one place; approve / deny / timeout / ban inline.
- **User context:** shared mod notes, action/warning history, trust/heat score (reuse `TrustScoreCalculator`).
- **Custom filters:** regex, blocklists, link policy — per channel, opt-in.
- **Mod-action audit log:** who did what, when, why — every action recorded.

## Cross-channel moderation
- **Default:** channel rules apply — no cross-channel ban.
- **Shared-chat ban propagation:** during an **active** Twitch Shared Chat session, a ban issued by a **LeadModerator on their own channel** propagates to a partner channel **iff**: (a) the partner broadcaster has **enabled "accept shared-chat bans,"** and (b) the partner channel is registered to a listening bot — **any deployment, self-host *or* SaaS**. Delivered cross-instance via the federation event-bus (ban is an opt-in shareable event). The actor needs LeadModerator on the **originating** channel only (not the partner). Risky → LeadModerator tier only. Audited + reversible on both sides.
- Shared ban/trust lists between trusted channels = opt-in via the federation trust model, same LeadModerator gating.

## "Network nuke" (cross-channel mass action) — split by safety
- ✅ **Ban-everywhere-I-mod:** ban a user across every channel the actor holds ban rights on, in one action. **LeadModerator+ only**, one confirmation, **audited + reversible** (un-nuke). Legit — uses the real ban API on channels you control. Strong against serial harassers/bots.
- ⚠️ **NO automated mass-reporting to Twitch.** Coordinated/mass reports = **report brigading, against Twitch TOS** — could get the reporting channels (and the whole platform) banned for abuse. Instead: generate an **evidence packet** (offending messages, clips, timestamps, context) that makes it one-click to file a *legitimate individual* report through Twitch's own flow. Help streamers report correctly; never weaponize the report system.

---
