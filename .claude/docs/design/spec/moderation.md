# Moderation, spam defense and raid safety

Bans, timeouts, automod, the action log, spam and bot defense, raid recap and raid defence, mass-ban policy and the safety research conclusions. Each section keeps its old file name.

## moderation

**Subsystem area:** bans, timeouts, automod settings, moderation action log, network-nuke batch and reversal, shared bans, viewer reports.

**Status:** the locked-schema target spec. The subsystem is partly built. The code lives in `server/src/NomNomzBot.{Domain,Application,Infrastructure}/Moderation/` (module-first). Built and serving: ban, timeout, unban, warn and clear-chat, the moderator roster, Twitch-relayed shield mode, blocked terms, unban requests and suspicious users, the automod queue, chat filters, the escalation ladder, viewer reports, user notes and history, network nuke, shared bans (both legs), the J.4 and J.5 projections, spam defense and trust-and-safety review. **Built today** and **As built** notes mark each place where the code differs from the target. Open tracker ids: **S-VIEWER-RESTRICTION-D1**, **S-MOD-PIPELINE-ACTIONS**. (S-CHATFILTER-HOLD is built: see §2.)

**Grounding:** schema `spec/data-schema.md` Domain J (J.1 to J.12) and O.8; stack `spec/twitch-platform.md`; decisions `spec/identity-access.md`.

**Conventions:** .NET 10, file-scoped namespaces, `Result<T>` over exceptions, `IUnitOfWork` (no raw `DbContext` in services), typed DI (no MediatR), `StatusResponseDto<T>` and `PaginatedResponse<T>`, `Guid` v7 surrogate keys, Twitch ids as indexed attributes, never keys. Append-only journals use a `bigint` identity.

**Reconciliation rule.** Extend the existing `IModerationService` in place; never add a `IModerationServiceV2`. New capabilities land as sibling interfaces, one responsibility each. The live code still uses `string` channel ids and a few `Configuration`-bag keys. The target widens them to `Guid` and to first-class tables (`ChatFilters`, `AutoModConfigs`).

### 1. Entities

The schema doc `spec/data-schema.md` Domain J is authoritative for columns. Entity classes live in `NomNomzBot.Domain/Moderation/Entities/`.

| # | Entity | Note |
|---|--------|------|
| J.1 | `ModerationQueueItem` | Source `automod`, `viewer_report` or `bot_flag`. Built. |
| J.2 | `ModerationAction` | Append-only, one row per platform leg of a fan-out (`TargetProvider`, `TargetProviderUserId`). `Origin` is `local`, `shared_chat`, `network_nuke` or `federation`. **Not built** as a table: the action fact is a `moderation_action` Record row. |
| J.2a | `NetworkNukeBatch` | Built. Status `active`, `reverted` or `partial`. |
| J.3 | `UserNote` | **Not built** as an entity. Only the DTO and the service interface exist. |
| J.4, J.5 | `UserModerationHistory`, `UserTrustScore` | Rebuildable projections. Built. J.5 is unique on `(BroadcasterId, SubjectUserId)`. |
| J.6 | `ChatFilter` | Type `regex`, `blocklist` or `link_policy`. Action `delete`, `timeout`, `hold`, `flag`, `escalate`. Built. |
| J.7 | `AutoModConfig` | **Not built.** The four-rule `AutomodConfigDto` family and the Twitch-native automod relay serve it. |
| J.8, J.8a | `ViewerReport`, `ViewerReportEvidence` | `ViewerReport` built. Evidence join **not built**. |
| J.9, J.9a | `SharedBanSettings`, `SharedBanTrustedChannel` | Built. Default deny. |
| J.10, J.11 | `ModerationEscalationPolicy`, `ModerationEscalationState` | Built. |
| J.12 | `ChannelViewerRestriction` | **Not built** (D1 target, S-VIEWER-RESTRICTION-D1). |
| O.8 | `ModerationAuditLog` | **Not built.** |

**Built today (J.12).** `ChannelModerationStanding` is one row per platform identity, unique on `(BroadcasterId, Provider, UserId)` where `UserId` is the platform's raw id string. Standing is `muted`, `shadowbanned` or `blacklisted`. It is written by `IModerationService.SetModerationStandingAsync` and `ClearModerationStandingAsync`, and routed on `POST|DELETE /channels/{channelId}/moderation/users/{userId}/standing` (key `moderation:suspicioususer:write`, LeadModerator). The D1 target is one row per human, keyed on `Users.Id`. A restriction then applies to every linked `UserIdentity` on every platform connection of the channel. An absent row means normal. Clearing deletes the row. Enforcement seams resolve the inbound identity with `IUserIdentityService.ResolveUserAsync`.

**J.12 axis.** `ChannelViewerRestriction` is the negative, bot-side restriction axis. It is distinct from the positive `ChannelCommunityStanding` ladder and from platform-native ban and timeout (those stay API-enforced and are not mirrored). Platform-native moderation is keyed on `Users.Id` and fans out to every linked identity on every platform connection of the channel: one ban means banned everywhere on that channel.

Cross-subsystem owners: `Channels` (A.2), `Users` (A.1), `ChatMessages` (Content), `ChannelMemberships` (B.1), `ActionDefinitions` (B.3), `ChannelFederationOptIns` (D.3), `FederationPeers` (D.1).

### 2. Domain events

Events are `sealed class`es in `NomNomzBot.Domain/Moderation/Events/*.cs` (plus `Chat/Events/ChatModerationEvents.cs`). They derive `DomainEventBase` and inherit `EventId`, `BroadcasterId` and `OccurredAt`. They never redeclare these. The publisher sets `BroadcasterId` to the owning channel, never `Guid.Empty`. An event about a different channel carries it as `OriginBroadcasterId`. Moderator and target ids on the Twitch-relayed events are platform `string`s.

Built events: `ModerationActionTakenEvent`, `UserBannedEvent` (and `UserTimedOutEvent`, both `IProviderScopedEvent`), `UserUnbannedEvent`, `ChatUserMessagesClearedEvent`, `NetworkNukeExecutedEvent`, `SharedChatBanIssuedEvent`, `UserHeatThresholdCrossedEvent`, the AutoMod, Shield Mode, warning, unban-request, suspicious-user and moderator/VIP events, and `ChatSettingsUpdatedEvent`. Read the folder for the fields.

**Not built:** `ModerationActionAppliedEvent`, `ModerationActionRevertedEvent`, `ModerationQueueItemEnqueuedEvent`, `ModerationQueueItemResolvedEvent`, `NetworkNukeRevertedEvent`, `ViewerReportFiledEvent`, `ChatAnnouncementSentEvent`, `UserBlockListChangedEvent`. The Twitch-relayed events carry the facts the projection and dashboard consume.

**Enums** (`Domain/Moderation/Enums/`): built are `ModerationActionType { Timeout, Ban, Delete, Warn }`, `ModerationQueueSource`, `ModerationQueueStatus`, `ChatFilterType`, `ChatFilterAction { Delete, Timeout, Hold, Flag, Escalate }`, `UnbanAppealVerdict`. The target extends `ModerationActionType` (never a second enum) with `Unban`, `Untimeout`, `DeleteMessage`, `Nuke`, and adds `ModerationActorKind`, `ModerationActionOrigin`, `ViewerReportStatus`, `NetworkNukeStatus`. The `[VC:enum]` converter needs an explicit name map to the schema tokens (`delete_message`). Unban-request status and suspicious-user treatment back Helix-relayed state: no row is persisted (Twitch is the system of record).

**`ChatFilterAction.Hold`.** We are not the chat host. Twitch, YouTube, Kick and X publish a message the instant it is sent, so a filter we evaluate cannot stop it appearing (SD12 below). `Hold` is valid only for Twitch's own AutoMod queue (approve or deny through `ManageHeldAutoModMessageAsync`) and for surfaces we publish (overlays, TTS, song requests, bot output). On platform chat, a channel filter with `Action=Hold` degrades to `Delete` plus a review-queue entry, and the editor says so. `ChatFilterExecutionHandler.EnforceAsync` runs `Hold` (delete, then queue) and `Flag` (queue only).

**`ChatFilterAction.Escalate`.** The filter defers to the escalation ladder (§3.11), which picks warn, timeout or ban by the subject's offense count.

### 3. Service interfaces

Every interface lives in `NomNomzBot.Application/Moderation/Services/` with implementations in `NomNomzBot.Infrastructure/Moderation/`. Siblings beyond the ones below: `IChatFilterService`, `IModerationHistoryService`, `INetworkBlockService`, `IOperatorNetworkBanService`, `IOperatorMessageDeleter`, `ISpamDefenseService`, `ITrustSafetyReviewService`. `IAutoModConfigService`, `IUserContextService`, `IChatControlService` and `IModerationDirectoryService` do not exist: their duties sit in `IModerationService` and the controllers. DTOs are in `Application/Moderation/Dtos/`, one concern per file.

#### 3.1 `IModerationService`: direct mod actions

Methods: `TimeoutAsync`, `BanAsync`, `UnbanAsync`, `DeleteMessageAsync`, `WarnAsync`, `SetModerationStandingAsync` and `ClearModerationStandingAsync` (target: `SetViewerRestrictionAsync` and `ClearViewerRestrictionAsync`), `GetActionsAsync`, `GetBannedUsersAsync`. Each action calls Helix, records the action, fires the event and bumps the J.4 counts. `actorUserId` is the authenticated principal. The two standing methods are the exception: they never call a platform API and write no action row. Their audit is a SYSTEM `UserNote`, and each write is one `IUnitOfWork` operation. The broadcaster can never be assigned a restriction. If `ShareOutgoingBans` is on and a shared chat is active, a ban also fires `SharedChatBanIssuedEvent`. Warn uses Helix `POST /moderation/warnings` (scope `moderator:manage:warnings`).

#### 3.2 Automod settings and chat filters

There is no `IAutoModConfigService` and no J.7 table. Chat filters are served by `IChatFilterService` (`ChatFiltersController`). Twitch-native automod level, blocked terms and Shield Mode are relayed by `ModerationController` (`/automod/twitch`, `/blocked-terms`, `/shield`). Blocked terms use Helix `POST|DELETE /moderation/blocked_terms` (scope `moderator:manage:blocked_terms`).

#### 3.3 `IModerationQueueService`: unified queue (J.1)

`EnqueueAsync`, `ListAsync`, `ResolveAsync` (approve, deny, timeout, ban), `ExpireStaleAsync` (idempotent TTL sweep). For automod-source items, approve and deny relay through Helix `POST /moderation/automod/message` (scope `moderator:manage:automod`). Timeout and ban delegate to `IModerationService`.

#### 3.4 `INetworkNukeService`: cross-channel mass ban and reversal (J.2a)

`NukeAsync`, `RevertAsync`, `ListBatchesAsync`, `BuildEvidencePacketAsync`. LeadModerator or above only: Gate-2 `moderation:nuke` at the controller, re-checked in the service with `IRoleResolver.ResolveEffectiveLevelAsync >= LeadModerator(20)`. One batch row, one action row per channel; a partial leg failure sets the batch `partial`. `RequireConfirmation` must be true. Revert reverses the whole batch as one unit. It uses the legitimate ban API only and never files mass reports; the evidence packet is for one-click filing through Twitch's own flow. Consent rules for who may nuke are in the safety research (decision on network-nuke consent).

#### 3.5 `ISharedBanService`: shared-chat ban propagation and trust list (J.9, J.9a)

`GetSettingsAsync`, `SaveSettingsAsync`, `AddTrustedChannelAsync`, `RemoveTrustedChannelAsync`, `ApplyInboundSharedBanAsync` (origin `shared_chat`), `ApplyInboundFederatedBanAsync` (origin `federation`). One origin per method; neither writes the other's origin. A failed predicate is a truthful `Skipped(reason)`, never an error.

Inbound model (decided 2026-07-17), three legs:
- **Same-channel cross-platform fan-out** is always on and in-process. A ban or timeout on the one channel runs on every platform connection of that channel. No opt-in, no federation.
- **Local shared-ban chain** across channels on this instance. EventSub `channel.shared_chat.begin|update|end` feed the singleton `ISharedChatSessionTracker`. A subscriber on `UserBannedEvent` publishes `SharedChatBanIssuedEvent` only if the origin channel is in a session and `ShareOutgoingBans` is on. A consumer fans it out to every other local channel in the same session. Each applies it through `ApplyInboundSharedBanAsync`, which enforces accept flag, trusted origin (J.9a) and same session. The ban runs on the partner's own tenant token, system-initiated.
- **Cross-instance leg** uses origin `federation` and the `federation-oidc.md` transport (signed envelope, mTLS `/federation/inbound`, `ChannelFederationOptIns` opt-in). It needs no shared-chat session and no local trust list. No trusted peer means no outbound.

#### 3.6 `IViewerReportService`: viewer reports (J.8)

`FileReportAsync`, `ListAsync`, `GetAsync`, `SetStatusAsync` (triaged, dismissed, escalated). Filing a report enqueues a linked queue item with source `viewer_report`.

#### 3.7 User context

There is no `IUserContextService`. Notes, history and trust are served by `IModerationService`, `IModerationHistoryService` and `ModerationController` (`/users/{userId}/context`, `/users/{userId}/notes`, `/notes/{noteId}`). The context read joins pinned and recent notes, J.4 counts, J.5 trust and heat, recent actions and the bot-side standings. Note content is `[PII-scrub]`.

#### 3.8 `IModerationProjectionService`: rebuildable projections (J.4, J.5)

`ApplyActionToHistoryAsync` (idempotent per action), `RecomputeTrustAsync`, `RebuildAsync`. Called by event handlers, not controllers. `RecomputeTrustAsync` reuses the static `TrustScoreCalculator.Calculate` in `NomNomzBot.Domain.Trust`. Never fork the algorithm.

**HeatScore accrual (decided).** Heat is 0 to 100 with exponential decay: `HeatScore = clamp(HeatScore x 0.5^(dt / half-life) + delta, 0, 100)`, with `dt` since `LastHeatEventAt`. The half-life and deltas are the per-channel `TrustPolicy` defaults (`NomNomzBot.Domain/Trust/Entities/TrustPolicy.cs`): `HeatHalfLifeHours = 24`, ban 40, timeout 15, validated report 10, AutoMod denied 5, filter hit 5. They are tunable on `GET|PUT /channels/{channelId}/trust/policy` (`trust:policy:read|manage`). There is no negative accrual: decay is the only cool-down. `UserHeatThresholdCrossedEvent` fires only on an upward crossing of the heat threshold.

#### 3.9 Chat and channel controls

There is no `IChatControlService`. Chat settings, announcements and Shield Mode are Helix-relayed (Twitch is the system of record) on the controllers in §5. Progressive scopes: `moderator:manage:chat_settings`, `moderator:manage:announcements`, `moderator:manage:shield_mode`, and `user:manage:chat_color` (bot identity). Events: `ShieldModeBeganEvent`, `ShieldModeEndedEvent`, `ChatSettingsUpdatedEvent`.

#### 3.10 Directory writes

There is no `IModerationDirectoryService`; its open method is in §10. VIP add and remove is `/community/{userId}/vip`, moderator add and remove is `/moderators`, unban requests are `/unban-requests`, suspicious users are `/suspicious`. Unban requests, blocks and suspicious-user treatment are Twitch-owned state: moderation relays the Helix call and persists no J table. Approving an unban request lifts the ban through the J.2 reversal path. Suspicious-user detection arrives through EventSub `channel.suspicious_user.*`.

#### 3.11 `IModerationEscalationService`: escalation ladder (J.10, J.11)

`ResolveAndRecordAsync` (reset the window if `OffenseWindowHours` elapsed, else increment, pick the step, clamp to the top), `GetPolicyAsync`, `UpsertPolicyAsync`, `ResetUserAsync` (forgiveness). The caller applies the returned action through `IModerationService`. Types are in `Application/Moderation/Dtos/EscalationDtos.cs`.

**Default ladder** (seeded when a channel enables the ladder without one): offense 1 warn, 2 timeout 60 s, 3 timeout 600 s, 4 timeout 3600 s, 5 timeout 86400 s, 6 and up ban. `OffenseWindowHours` defaults to 168. `CountAutoModViolations` defaults to false.

**Discrete vs continuous.** The ladder is the explicit discrete path. `UserTrustScore.HeatScore` with the heat auto-timeout is the continuous AutoMod path. They are complementary: a channel may run either or both. A filter with `Action=Escalate` is decided by the ladder, not by heat. `CountAutoModViolations` governs whether native AutoMod violations also tick the ladder, so the two paths stay independent by default.

### 4. DTOs and contracts

DTOs are `sealed record`s in `NomNomzBot.Application/Moderation/Dtos/` (`ModerationDtos.cs`, `ChatFilterDtos.cs`, `EscalationDtos.cs`, `ModerationHistoryDtos.cs`, `ModerationQueueDtos.cs`, `NetworkBanDtos.cs`, `NetworkBlockDtos.cs`, `NetworkNukeDtos.cs`, `SharedBanDtos.cs`, `SpamDefenseDtos.cs`, `TrustSafetyReviewDtos.cs`, `ViewerReportDtos.cs`). Request records are validated by the .NET 10 `AddValidation()` generator. The OpenAPI snapshot `server/openapi/v1.json` is the contract.

Not built, D1 target (S-VIEWER-RESTRICTION-D1): `ViewerRestrictionDto(Guid UserId, string Restriction, string? Reason, Guid? CreatedByUserId, DateTime UpdatedAt)` and `SetViewerRestrictionRequest(Restriction, Reason)`; `UserContextDto` then carries `ViewerRestrictionDto? Restriction` in place of the per-identity standings. Not built, plan S075: `ModeratedChannelQueueDto` (§10). Built today: `ModerationStandingDto(UserId, Provider, Standing, Reason, UpdatedAt)` and `SetModerationStandingRequest(Provider, Standing, Reason)`.

### 5. Controller endpoints

The routes live on `ModerationController` (`api/v{version}/channels/{channelId}/moderation`, `channelId` bound as a string) and `ChatFiltersController` (`.../moderation/chat-filters`). Both are `[Authorize]` with a per-action `[RequireAction("...")]`. Read the controllers and `server/openapi/v1.json` for the route table. Related routes on other controllers: `GET|PUT|PATCH /channels/{channelId}/chat/settings`, `POST /channels/{channelId}/chat/announce`, `POST|DELETE /channels/{channelId}/community/{userId}/vip`, `GET /channels/moderated`, `POST /channels/moderated/{twitchBroadcasterId}/enter`, `GET|PUT /channels/{channelId}/trust/policy`.

**Role gate (`roles-permissions.md` §0 and §3.3).**
- **Gate-1** is `[Authorize]` plus tenant resolution. Entry is not permission.
- **Gate-2** is `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)`. It resolves the caller's effective level through `IRoleResolver` (the max of community standing, `ManagementRole` membership and active `!permit` grants) and compares it to the action's required level (`ActionDefinitions.DefaultLevel`, clamped to `FloorLevel`, channel-overridable). A broadcaster may raise a floor, never lower it below the seeded `FloorLevel`.
- The management ladder is `Moderator(10) < LeadModerator(20) < Editor(30) < Broadcaster(40)`, always PascalCase. No bespoke `[RequireManagementRole]` attribute. Staff cross-tenant access (Plane C) rides `ModerationAuditLog.ActorIamPrincipalId` and `IPlatformIamService.AuthorizePlatformAsync`, never the management ladder.

Notes:
- `moderation:nuke`, `moderation:sharedban:write` and `moderation:moderator:write` are **Critical** and not permit-grantable. The broadcaster may grant them to a named user, never to a whole role tier.
- `moderation:report:file` is a community-plane key (Everyone), so any viewer may file a report.
- `moderation:history:read|write` and `moderation:note:write` are seeded at Moderator(10). The startup seeder adds missing rows to existing installs.
- `POST /nuke` and `POST /nuke/{batchId}/revert` are re-checked in the service (LeadModerator or above).
- Built today: the two `.../users/{userId}/standing` routes (per platform identity, `DELETE` takes `?provider=`). Target: `POST|DELETE /users/{userId}/restriction` with `{userId}` = `Users.Id` (S-VIEWER-RESTRICTION-D1).
- Target routes with no counterpart: `/actions/timeout` (built inside `POST /actions`), `/users/{id}/evidence-packet`, `PUT /chat/color`.

### 6. Pipeline actions

Built: `BanAction` (`ban`), `TimeoutAction` (`timeout`) and `DeleteMessageAction` (`delete_message`) in `NomNomzBot.Infrastructure/Moderation/PipelineActions/`. They implement `ICommandAction` and are found by the assembly scan (no manual registration). They call `IChatProvider` directly, so a pipeline step writes no action row, event or audit.

**Open: S-MOD-PIPELINE-ACTIONS.** Add `warn` (`IModerationService.WarnAsync`), `add_chat_filter_hit` (increments `ChatFilter.MatchCount`, may enqueue a `bot_flag` item) and `apply_heat` (`user_id`, `delta`; triggers `RecomputeTrustAsync`). Re-point `ban`, `timeout` and `delete_message` at `IModerationService`. Each new action resolves `user_id` and `message_id` from step parameters then `ctx.Variables` (`target.id`, then `user.id`), like `BanAction`.

### 7. DI registration

Services bind by the `*Service` naming-convention scan, event handlers by the `IEventHandler<>` scan and pipeline actions by the `ICommandAction` scan. Services are Scoped. The automod path is `AutoModerationHandler`. Each core interface has one implementation for every deployment profile; only the edges differ. Shared-ban cross-instance delivery is in-process locally and federation-bus on full. The held-message expiry sweep is a `BackgroundService` with `PeriodicTimer`, behind `IRunOnceGuard` on multi-node.

### 8. Dependencies

No new third-party packages. Uses EF Core 10 (soft-delete and tenant named query filters, hand-rolled JSON value converters), the hand-rolled typed Helix client (`ITwitchModerationApi`, `ITwitchChannelsApi`; no TwitchLib), `IEventBus`, `BackgroundService`, `IRunOnceGuard`, the .NET 10 validation generator and the existing `TrustScoreCalculator`. Tests use xunit.v3, NSubstitute, AwesomeAssertions, SQLite in-memory, and Testcontainers Postgres for the RLS isolation subset.

### 9. Decisions

1. Decision: authorization is the canonical Gate-2 for every route, with no moderation-local mechanism (`roles-permissions.md` §0 and §3.3).
2. Decision: the "active Shared Chat session" source is the EventSub-owned session state (`ISharedChatSessionTracker` in `Infrastructure/Chat/`; EventSub `channel.shared_chat.*`). Moderation only reads it. It is not part of Domain J.
3. Decision: bot-side restriction tiers.
   - `muted`: the bot ignores the user's interactions (commands, chat triggers, welcome, poll votes, giveaway keywords, chat currency). Their chat still displays, persists and counts in analytics.
   - `shadowbanned`: everything `muted` does, plus the user's lines never reach bot-driven public overlays.
   - `blacklisted`: chat events are dropped at the publisher seams (Twitch EventSub translation, YouTube live-chat poll publisher, Kick webhook ingest) before the bus fan-out.
   - Placement: blacklist at the 3 publishers. Mute and shadowban as a guard at the top of `ChatMessageHandler`, `ChatEarningHandler`, `EngagementChatActivityHandler` and `GiveawayKeywordListener`, reading a per-channel in-memory map on `ChannelContext`, never a per-message DB read. The overlay event filter handles shadowban.
   - A restriction never calls a platform API and is per human (D1). The audit is a SYSTEM `UserNote`. Built today per platform identity; the D1 target is S-VIEWER-RESTRICTION-D1.

### 10. Multi-channel moderator (persona 2; plan S073, S074, S075)

One human moderates several channels on this instance, each possibly on several platforms.

**Built (Twitch only):** `GET /channels/moderated` (Helix `GetModeratedChannelsAsync`), `POST /channels/moderated/{twitchBroadcasterId}/enter`, and `ChannelsController` lazily grants a Moderator membership on onboarded channels the caller moderates.

**Open (no code match):**
- `IModerationDirectoryService.DiscoverModeratedChannelsAsync(userId)`. Walk every linked `UserIdentity`, ask that platform which channels it moderates (Twitch Helix `GET /moderation/channels`; Kick, YouTube, X equivalents, S073), intersect with local `Channels` through `PlatformConnection`, and upsert `ChannelMembership(Moderator)`. Runs at login and on `POST /me/moderation/channels/refresh`.
- `GET /me/moderation/queue` returns one `ModeratedChannelQueueDto` per moderated channel: `BroadcasterId`, `ChannelName`, `Platforms`, `HeldMessages`, `UnbanRequests`, `OpenReports`, `ShieldModeActive`, `OldestPendingAt`. It is self-scoped to the platform JWT. Each count is computed under that channel's tenant scope with Gate-2 `moderation:queue:read` evaluated per channel. A channel the caller fails is omitted, never a 403 on the aggregate. The DTO then registers in `ApiContractTest` and `v1.json`.
- Attributed `DashboardHub` notifications. Every held-message, unban-request, report or shield change pushes to each moderator's user group with `BroadcasterId`, `ChannelName` and `Platform`, and invalidates the aggregate counts.
- Every action a multi-channel moderator takes is recorded on that channel's `ActorUserId` and runs on that channel's platform tokens. Nothing crosses channels except the shared-ban chain (§3.5).

## spam-defense

**Status:** built and wired. Only the cross-instance signature network is open (**S-SPAM-NETWORK**, blocked on a NoMercy signature service that does not exist). Sibling spec: the moderation section above. Design settled 2026-08-23.

Built on the live chat path (`SpamDefenseHandler` to `ISpamDefenseService.EvaluateAsync` to `SpamCorrelationService` to `SpamEnforcementExecutor`): L0 `MessageNormalizer`, L1 `AccountRisk.Assess`, L2 `ContentSignals`, L3 `SpamCorrelationService` with `CampaignCohort` and `SpamCampaignReversalExecutor`, L4 `TrustTierLadder`, L5 `SpamEnforcement`. Also built: the local signature store (`SpamSignature`), `SpamDefensePolicy` and the platform defaults, the follow-bot track (`FollowBotSweepService`, `FollowBotTrack.Examine`, `FollowBotBlock`), hate-raid lockdown (`LockdownService`, `LockdownWindowRecord`, `LockdownExpiryWorker`), the dashboard routes (`SpamDefenseController`, `AdminSpamDefenseController`) and the seed corpus. Domain code is in `Domain/Moderation/SpamDefense/`.

The system defends against the automated-spam economy: chat-promo bots, follow bots, view bots and hate raids. The bar is `Sery_Bot`, matched on capability and exceeded on transparency and operator control.

### 1. Problem

| Attack | Shape | Response |
|---|---|---|
| Chat promo spam | An account joins, posts one promo message, leaves | Delete and ban. It never chats again. |
| Follow and view bots | Many accounts follow or lurk and never chat | **Block**, not ban. A ban on a silent account wastes API budget. |
| Hate raid | 50 to 500 accounts arrive in seconds with slur content | Lockdown **first** (SD0), then each account on its own evidence (SD9), never the cohort as a set. |

A word list loses: attackers use word splitting, combining marks, zero-width characters, homoglyphs, alt alphabets, leetspeak and link mutation. The answer is normalization plus signal fusion plus earned capability.

### 2. Decisions (SD0 to SD12, all settled)

- **SD0** Decision: a legitimate viewer is never punished. This wins over every other rule. Where confidence is imperfect, act on the room (tighten the platform's own chat rules, reversibly), not the person.
- **SD1** Decision: split enforcement by confidence. High confidence acts at once, with one-click undo. Medium confidence is a reversible delete queued for review and never touches the account. The SD8 and SD11 ceilings cap any confidence.
- **SD2** Decision: three charset tiers. Cosmetic-abuse characters are blocked for everyone. Homoglyph script mixing is detected within a token. Whole non-Latin scripts are trust-gated per channel, default OFF.
- **SD3** Decision: a curated and earned-trust signature network. Any instance may subscribe read-only. Contributing needs earned reporter trust or NoMercy curation.
- **SD4** Decision: one subsystem for chat spam, follow and view bots, and hate-raid bursts.
- **SD5** Decision: local-only is fully functional. The network is an accelerator, never a dependency.
- **SD6** Decision: default-deny on capabilities, default-allow on chatting. A new account may always post plain text. It earns links, crowd mentions and exotic characters.
- **SD7** Decision: every action is explainable. Each one records the normalized text, signals, weights and score.
- **SD8** Decision: Established regulars are immune, absolutely. The engine may flag for a human. It may not delete, hold, time out, ban or block. A hard invariant, not a threshold.
- **SD9** Decision: presence is never an offence. Every action needs a signal that account itself produced. Bursts select a window to scrutinize, never a set to punish.
- **SD10** Decision: account risk multiplies and never adds. Score is content signal times risk coefficient, so zero content is zero score.
- **SD11** Decision: standing is portable and positive evidence outranks negative. A mod or VIP anywhere, a subscriber anywhere, or a viewer with real watch time is Semi-Trusted: never auto-banned or auto-timed-out.
- **SD12** Decision: we are not the chat host, so a message cannot be held. Platforms publish at send time. Our only pre-emptive lever is the platform's own controls. `Hold` exists only on surfaces we publish.

The five invariants SD0, SD8, SD9, SD11 and SD12 have no setting.

### 3. Architecture

Six layers, each testable and independently disableable: chat message, L0 normalizer, L1 account risk, L2 content signals, L3 correlation, L4 scorer, L5 enforcement. Follow, raid and join events feed a burst detector into L3.

#### L0 Normalizer

Every layer above consumes normalized text. Order: Unicode NFKD, strip category Mn, strip invisibles (Cf, ZWSP/ZWNJ/ZWJ/BOM, bidi overrides, tag block, non-U+0020 whitespace), homoglyph fold (UTS #39 `confusables.txt`; the mixed-script record is itself a signal), casefold and de-leet (`0 1 3 4 5 7 @ $`), collapse repeats to two, then strip non-alphanumerics to produce the **match skeleton**. `VI EWERS ON THE STREAM` and `vie̟wers оn thе ѕtream` reduce to one skeleton. The normalizer never mutates the message shown in chat.

#### L1 Account Risk

Cached per user per channel. Multipliers: account age under 7 d, 30 d, 6 mo gives x1.6, x1.3, x1.1. Not following, or following under 24 h, x1.2. Default profile x1.15. Generated-handle username x1.4. "First message ever in this channel" and "zero chat history across this instance" are pinned at **x1.0**: marks, never multipliers.

**L1.1 Multiply, never add.** Final score is content score times the risk multiplier. Zero content times any multiplier is zero. An account is actioned for what it said, never for what it is. The two silent marks are recorded and shown in the mod's explanation but move nothing. A ten-year lurker's first word scores like a regular's thousandth. They only help corroboration: where a content signal already fired, they can lift Low to Medium, which per SD1 is a reversible delete for review.

**L1.2 Positive standing, checked first (SD11).** Moderator or VIP in any channel on this instance or on the platform (via the network feed), subscriber anywhere on this instance, 10 h watch time here or 25 h across this instance: **Semi-Trusted**. Partner, affiliate or verified, or an account of 2 years or more with real activity: risk coefficient x1.0. Semi-Trusted is a floor: no automated ban or timeout ever, the ceiling is delete and flag. The coefficient is forced to x1.0, and the viewer is excluded from every cohort action and burst sweep. Watch time is ours and the strongest signal we own: a bot farm would have to genuinely watch. The network carries standing both ways: positive entries need no quarantine and can only reduce enforcement.

#### L2 Content Signals

Evaluated against the L0 skeleton.
- **Cosmetic-abuse presence** (stripped codepoints, judged by position). High confidence by SD2, still bounded by SD8 (flag only) and SD11 (delete and flag). A format character next to an emoji is not a signal: every ZWJ emoji sequence and variation selector is legitimate. Stripping stays unconditional; only the signal is context-aware.
- **Intra-token script mixing** (`ѕtream`: Cyrillic and Latin in one token). Not the same as a message wholly in another script.
- **Corpus match.** Exact skeleton hit against the local and subscribed corpus.
- **Near-duplicate.** Jaccard similarity over character 4-shingles of the skeleton (`ContentSignals.Shingles`, `NearDuplicateSimilarity`, default 0.6, 0 disables). A two-character mutation of a campaign scores 0.73 and above; unrelated chat scores 0.00 to 0.16. Shingle sets are compared directly because chat messages are too short to fingerprint.
- **Link policy.** Links from the skeleton, checked against per-channel allow and deny plus the network's malicious-domain set.
- **Promo shape.** Contact handles (`@handle`, `t.me/`, `discord.gg/`), price vocabulary, imperative CTAs.
- **Selling-audience.** An audience for sale (`viewers`, `followers`, `primes`, `view bots`, `follow bots`) next to a storefront domain, including spaced forms (`twitchstar .com`, `name dot com`). High confidence alone, with no corpus. Narrow on purpose: `subs`, `views` and `chatters` are not product words, mainstream platform links and the channel's own domain never carry it, and one half alone does not fire. Read from the raw text.
- **Audience pitch.** A selling word (`best`, `cheap`, `buy`) within two words of an audience word, from the folded text, no link needed. Alone it only flags (Low) and never counts as a second weak signal.
- **Newcomer pitch rule** (Stoney, 2026-11-28). An audience pitch is raised to High and certain when all hold: the sender has no earned standing (below Semi-Trusted), has no other saved chat message in this channel, no incoming raid notice was saved in the last 10 minutes, and the channel did not choose dry run. The raid is read from the saved chat notice, so it works where the bot only moderates. Raiders are approximated by time. Known risk: a real first-timer who praises with these words in this order is banned, and in a channel with no saved history every chatter is a first-timer.
- **Caps, emote-only, wall-of-text** stay in the chat-filter path (`ChatFilterService`, `AutoModerationHandler`).

#### L3 Correlation

Sliding windows, per channel and across channels on this instance. Campaign: N distinct accounts posting near-duplicates inside M seconds; qualify the cohort, then action each member on their own evidence (SD9). Join burst and follow spike are measured against the channel's own rolling baseline (a 50-viewer and a 50,000-viewer channel must not share a threshold). A follow spike feeds the follow-bot track, which blocks.

**L3.0 A campaign is a cohort of strangers.** A beloved copypasta and a spam campaign have the same shape, so a campaign is defined by who sends it. A cohort is a campaign only when at least 80% of everyone posting the skeleton has no positive standing. The **qualification set** is everyone who posted it; the **action set** is that set minus every Semi-Trusted and Established member. Standing viewers vouch for a phrase and can never be punished by a campaign. A failing cohort produces no action, is recorded as `community_pattern`, and its skeleton is not added to the corpus.

**L3.0.1 Exoneration window.** Qualify at 80% no-standing with at least 5 distinct accounts. De-qualify below 65% (hysteresis, so it cannot flap). Window: 10 minutes from the first match, extended by each match, capped at 30. One-way: a de-qualified cohort never re-qualifies in its window. On de-qualification the system reverses itself: all action stops, every timeout and ban it issued is undone and logged with the campaign as cause, deleted messages stay deleted but the batch lands in review flagged `campaign_dequalified`, the skeleton is removed from the local corpus and withdrawn from pending contribution, and the operator is alerted ("N regulars joined this pattern; it is not spam"). The operator's trade-off is `ActionDelaySeconds` (default 8): a longer head start lets exoneration beat the ban at the cost of visible spam.

**Channel-benign learning.** A skeleton repeatedly posted by standing viewers is marked benign for that channel and stops contributing to correlation. Benign marks are channel-local and never contributed. A skeleton first seen from a cohort that included any standing viewer is never network-contributed.

**L3.1 Lurker protection (SD9).** A burst or spike raises the channel's evaluation sensitivity and never actions an account. Every block or ban needs that account's own evidence (known-bot id, generated-handle pattern, zero-history profile created hours ago, follow-unfollow oscillation). Silence is not a signal. Lockdown restricts posting and never removes anyone for being present. A campaign actions only accounts that individually matched. Follow-spike blocks are retained per batch as `FollowBotBlock` with a per-account reason, and the operator can restore the whole batch in one action.

#### L4 Scorer and Trust Tiers

| Tier | Earned by |
|---|---|
| Untrusted | default |
| Newcomer | account 7 d or more and following 24 h or more |
| Known | account 30 d, following 7 d, 5 messages |
| Regular | account 6 mo, following 30 d, 50 messages, no strikes in 90 d |
| Semi-Trusted | positive standing anywhere (L1.2). Never auto-banned or auto-timed-out. |
| Trusted | sub, VIP or mod in this channel, or operator-granted |
| Established | immune (L4.1) |

**L4.1 Established (SD8).** Reached by real, sustained participation in this channel: 90 days or more since the first message here, 300 messages or more, active on 30 distinct days or more, zero mod strikes upheld in 180 days. Operators may grant it by hand; moderators and VIPs get it implicitly. Thresholds are tunable; the invariant is not. L5 reduces every outcome for an Established viewer to **Flag** (visible to mods with the full explanation, nothing else), as a short-circuit before the scorer runs. Consequences: the "cosmetic-abuse: never, at any tier" row means no earnable tier gets it, not an override of SD8. Cohorts are filtered for Established members before action, so quoting spam never makes someone a member. A network signature can never reach an Established viewer. Status is per channel and earned by participation: a ten-year-old account that never spoke here is Untrusted.

**Capability table** (operator-editable defaults): plain text, Untrusted (always); a link, Known; 3 or more mentions, Newcomer; over 200 characters, Newcomer; emote-only, Newcomer; whole non-Latin script, Regular with a channel toggle default OFF (international chat is real viewers); cosmetic-abuse characters, never.

**What counts as a posted link** (owner decision 2026-10-11, answers in `owner-words.md`). Settled:
- A URL with a scheme, a `www.` prefix, or a domain with a path counts.
- A bare `name.tld` in a sentence counts, except a well-known technology name (`asp.net`, `node.js`, `vue.js`, `next.js`, `nuxt.js`, `socket.io`, `three.js`, `d3.js`). The list lives in code beside the link detector and is tested.
- A URL in an HTML tag attribute (`img` src, `video` src, `source` src, `poster`, `srcset`) does not count only when chat HTML is on, the sender may post HTML, and the origin is on the allowed-origins list. Any other attribute URL counts.

Proposal, not settled: the allowed-origins list is per channel, edited on the chat HTML settings, and the sanitizer drops any media element whose origin is not on it (a media URL from any origin exposes the streamer's IP to that host). Default list: `static-cdn.jtvnw.net`, `cdn.7tv.app`, `cdn.betterttv.net`, `cdn.frankerfacez.com`, `upload.wikimedia.org`, `i.imgur.com`, `media.giphy.com`, `media.tenor.com`.

**Owner correction 2026-10-12, the review queue (words in `owner-words.md`).** Settled:
- A sender whom the streamer moderates for is **Trusted** in the streamer's channel.
- The streamer's and the moderators' own messages are never evaluated and leave no detection row.
- A message that repeats what the streamer or a moderator posted is never flagged.

Not settled (Arc's reading): the moderator relationship itself grants Trusted (Twitch's moderated-channels list has no start date). "Repeats" means the same skeleton as a streamer or moderator message of the last 10 minutes. A link to a mainstream platform (the selling-audience list plus `github.com` and `gist.github.com`) does not need the PostLink capability. The same pass also fixes false flags: an `@name` reply read as a promo handle, `ß` read as script mixing, U+FE0F on a symbol emoji, and the invisible repeat marker chat clients append, all read as cosmetic abuse. Open: no code match for the repeat rule or the mainstream-link exemption was checked.

**Owner correction 2026-10-12, emoji are counted, never the mark (words in `owner-words.md`).** Settled: an emoji or emote is never a reason to flag, remove or time out. They are counted, and the count may add weight to a message another signal already marks. Not settled (Arc's reading): every character of an emoji (base, U+FE0F, skin tone, joiner, flag tag sequence) belongs to the emoji and is never cosmetic abuse. The count becomes a weak `EmojiFlood` signal only when emoji and emotes are most of a long message, and a message with only `EmojiFlood` scores Zero and leaves no detection row. Cosmetic abuse stays for characters that hide text: a zero-width or bidi character between two letters, and stacked combining marks.

**Owner correction 2026-10-12, "New here" on a regular.** The tier is stored at detection time, so old rows stay wrong after the fix of 2026-10-08 (`b915a1cbc`, `20bb979e1`: follow lookup and watch time). The real cause was missing chat history, closed by S-CHAT-HISTORY-REPLAY (`1d32ebfc5`). The Established bar stays a fixed count. Proposal, not settled: measure active days against the channel's own chat days (about 40%, at least 10), so "regular here" means the same on every channel.

#### L5 Enforcement

| Confidence | Response |
|---|---|
| High (cosmetic-abuse, corpus hit, confirmed cohort, malicious link, selling-audience) | Act at once: delete plus timeout or ban per the escalation policy. Logged, explainable, one-click undo. |
| Medium (capability not earned, promo shape without a corpus hit) | Delete and queue, reversible. Restoring credits the sender's trust. No timeout, no ban. |
| Low (one weak signal) | Flag only. |
| Zero | Nothing. Silent, new or odd-looking accounts saying something ordinary land here (SD10). |

L5 routes into `ChatFilterAction` and `ModerationEscalationService` and invents no parallel path. The follow and view-bot track issues a **block** and strips the follow, never a ban.

**L5.1 What hold and lockdown mean (SD12).** Hold exists only on surfaces we publish (overlays, TTS, song requests, bot output). Twitch's AutoMod queue is a real pre-publish hold, but Twitch decides what enters it; we auto-approve or deny with `ManageHeldAutoModMessageAsync`. Blocked terms are the one place detection becomes prevention: push skeletons to the platform list (`AddBlockedTermAsync`). Delete, timeout and ban are reaction. **Lockdown tightens the platform's own rules for the room, reversibly.** On Twitch: Shield Mode (`UpdateShieldModeStatusAsync`), followers-only with a minimum age, slow, unique-chat and optional sub-only (`UpdateChatSettingsAsync`), AutoMod at its strictest (`UpdateAutoModSettingsAsync`), and the campaign's skeletons as blocked terms, removed when the window closes. YouTube, Kick and X get the same intent against a smaller control set; the lockdown is a per-platform capability map and the dashboard says where a platform is only reactive. The plan is `Lockdown.Plan` plus `PlatformLockdownCapabilities`; `LockdownService` applies it and `LockdownExpiryWorker` restores expired windows. Lockdown restricts posting only, carries a timer, restores every setting it changed, ends in one click, and Semi-Trusted and Established viewers keep talking. The hate-raid track trips lockdown as its first action.

**L5.2 Who removes spam in a channel that did not onboard.** The bot never writes there. It removes spam only with a moderator's own access, and the chat must be read through some signed-in moderator. A removal needs one yes, checked in this order:
1. The signed-in moderator who asks for the action.
2. A moderator with their own yes for that one channel (Stoney, 2026-11-19, in `owner-words.md`).
3. A moderator with their own yes for every channel they moderate (Stoney, 2026-11-28), covering channels they moderate later. Twitch's moderated-channel list proves the role, so no membership row is needed.
4. A moderator for whom the streamer said yes.

In 2 to 4, "a moderator" is the one whose reader holds the chat, or any signed-in moderator whose latest Twitch list names the channel. Without a yes the result is `NOT_OPTED_IN`: spam is seen, nothing is removed, and the "spam was not removed" notice ends when a yes covers the channel. Both switches belong to that moderator; a support session cannot change them (`FORBIDDEN`). The account-wide switch is `GET|PUT /api/v1/users/me/own-name-spam-removal`, shown on the Spam defense settings page and in chat Mod tools. The reader watches at most 37 channels per moderator (`ModeratorChatReader.MaxChannels`).

### 4. The signature network

- **Subscribe:** any instance, free, read-only, delta-synced (skeletons, malicious domains, known-bot ids).
- **Contribute:** gated by earned reporter trust. Low-trust submissions enter a quarantine that only flags until K independent reporters corroborate. A single malicious contributor cannot cause a mass ban.
- **Curation:** NoMercy-published entries carry a curator signature and skip quarantine.
- **Never sent:** non-matching message text, viewer identities, channel analytics. A signature is a skeleton hash plus metadata.
- **Offline:** an instance that never subscribes loses only the network corpus and cross-network correlation.

**Seed corpus (built).** Sery_Bot's match set is closed and not taken. We derived our own from three public lists (WolfwithSword gist, dakkafex blacklist, Stop The Bots), all run through L0: 176 raw terms became 119 phrase skeletons plus 16 malicious domains (see the spam-seed-corpus section). `SpamCorpusSeeder` (`Infrastructure/Content/Moderation/SpamCorpusSeeder.cs`, test `SpamCorpusSeederTests.cs`) loads the embedded `spam-seed-corpus.txt` as `Curated`, not quarantined, keyed by (`Kind`, `Value`): add a missing row, upgrade a `Local` or `Network` row to `Curated`, leave a withdrawn or deleted row alone, leave an existing `Curated` row untouched. Exact-skeleton match does not unify `bestviewers` with `bestviewerson`; near-duplicate matching closes that, which is why L2 carries both. The known-bot account ids are a hint for L1, never a standing auto-ban list (SD9). The hosted tier's value is the network; `saas` mode is NoMercy Labs only.

### 5. Data model

Entities under `Domain/Moderation/Entities/`: `SpamSignature` (kind, value, source local/network/curated, corroborations, quarantine, withdrawn-at), `SpamDetection` (message ref, skeleton, signals and weights, score, action, reviewer verdict), `SpamCampaignRecord`, `LockdownWindowRecord` (platform, settings changed and their prior values, expiry, restored-at), `SpamDefensePolicy` (per-channel settings with a pinned flag per field), `SpamDefenseDefaults` (platform-wide defaults). `FollowBotBlock` holds the per-account reason (required, SD9). Planned but not built as separate tables: `TrustTierPolicy`, `ReporterTrust`, `ViewerStanding`. `UserTrustScore` gains the L1 component breakdown and the participation counters for Established.

### 6. Configuration

Every threshold is a stored, editable setting with a default, a range and a plain explanation of what moving it costs. The channel page edits `SpamDefensePolicy`; the platform-admin page edits `SpamDefenseDefaults`, with the same component and copy. An untouched channel field tracks the default; editing pins it; reset restores tracking; the admin page shows how many channels pinned each field. Ranges are enforced server-side.

| Setting | Default |
|---|---|
| `IsEnabled` (kill switch) | on |
| `DryRun` | on for the first 7 days |
| Layers L0 to L5 | all on, each disableable |
| Established: days, messages, active days, strike-free days | 90 / 300 / 30 / 180 |
| Semi-Trusted watch hours, here / instance-wide | 10 / 25 (each route toggleable) |
| Non-Latin script gate | off |
| `NearDuplicateSimilarity` | 0.6 (0 disables) |
| Minimum skeleton length | 8 |
| Campaign `QualifyPercent` / `DeQualifyPercent` / `MinCohortSize` | 80 / 65 / 5 |
| `WindowSeconds` / `MaxWindowSeconds` | 600 / 1800 |
| `ActionDelaySeconds` | 8 |
| `AutoReverseOnDeQualify` | on (off is allowed but warned against) |
| Follow-spike / join-burst factor over baseline | 5x / 4x |
| Lockdown duration, auto-extend, max | 15 / on / 60 min |
| Network subscribe / contribute | on / off (opt-in) |
| Corroborations before a quarantined signature acts | 3 |

**Dry run is the default and the whole safety story.** A new channel runs 7 days with every layer evaluating and recording, and nothing acted on. The operator turns enforcement on after reading a week of their own chat. Changing a threshold offers a **replay** of the last 7 days of detections against the new value before saving.

### 7. Frontend

Under Moderation: **Spam Defense** (the §6 knobs, each with default, pinned state, plain explanation and replay preview; invariants shown as stated guarantees, not switches), **Review Queue** (deletions with the skeleton and signals; restore, uphold or escalate), **Campaigns** (cohorts, live qualification percent, bulk undo, `community_pattern` entries and auto-reversals), **Detections** (audit log by signal), **Follow-bot blocks** (batches with bulk restore; immune or flag-only entries labelled). Platform admin gets the same editor at `Admin, Spam Defense Defaults`. Every surface is role-gated per `frontend-ia.md`.

### 8. Testing

The bar is behavior. The invariant tests must never rot, and each must be able to fail in both directions:
- **SD8:** table-driven over the full signal enum, an Established viewer emitting any signal gets `ActionTaken == Flag` and the message still posts. A new signal without coverage fails the build. An Established viewer quoting a live campaign is absent from its member set.
- **L3.0:** 40 accounts post one phrase in 20 s with 15 standing viewers: no campaign, zero actions, a `community_pattern` record, no corpus entry. With 40 fresh accounts a campaign is created.
- **L3.0.1:** a campaign qualifies at 100%, issues bans, then drops under 65%: every ban and timeout is reversed, the skeleton is removed, the batch is flagged `campaign_dequalified`, the operator alert fires. A cohort at 72% changes state once.
- **SD11:** table-driven over every signal and every route into Semi-Trusted, the outcome caps at delete and flag and never Timeout or Ban.
- **SD0:** a hate raid at medium confidence on 30 accounts (below the auto-ban bar; owner 2026-10-10 allows auto-ban only at high confidence) engages lockdown, issues zero bans and timeouts, restores every setting, and an Established and a Semi-Trusted viewer post throughout.
- **SD12:** a platform-chat message never produces `Hold`; Hold stays reachable for overlay, TTS and song requests.
- **SD10:** the worst-looking account (2 days old, not following, default profile, generated handle, zero history, first message) saying `hi` scores 0 and posts, while the stored explanation still lists all six marks. Same for a Japanese greeting with the gate off and for an emote.
- **SD9:** 500 follows in 60 s, 480 ordinary and 20 known-bot patterns, give exactly 20 blocks, each with its own reason and no bans or strikes on the other 480. A silent lurker through a lockdown has zero moderation records.
- Also: normalizer evasion corpus, false-positive corpus (Japanese, Korean, Russian, Arabic, emoji, kaomoji, ASCII art), selling-audience corpus with false-positive guards, tier progression, campaign correlation, quarantine, and follow spike: only proven follow-bot patterns are blocked or banned, ordinary follows get zero bans.

### 9. Build order

Steps 1 to 6 are built: L0 normalizer, L1 account risk, L4 tiers with dry run and the SD8 short-circuit, L2 signals with the seed corpus, L3 correlation and the follow-bot track, L5 lockdown. Step 7, the signature network (subscribe first, then contribute with quarantine), is open as **S-SPAM-NETWORK** (the local store and quarantine are built). Step 8, frontend, shipped per step.

## spam-seed-corpus

Companion data for spam-defense L2. Built 2026-08-23. `SpamCorpusSeeder` loads it at startup as `SpamSignature` rows with `Source = Curated`.

Decision: 176 raw blocked terms from three public community lists went through the L0 normalizer. They collapsed to 135 entries (119 phrase skeletons + 16 malicious domains). 41 terms (23%) were duplicates under normalization or excluded artifacts. Nothing is vendored; entries are our own derivations. Sources: [WolfwithSword gist](https://gist.github.com/WolfwithSword/364927fdddfdf6ede19111d4d373863b), [dakkafex/streamer-spam-blacklist](https://github.com/dakkafex/streamer-spam-blacklist), [Stop The Bots, April 2026](https://transparent-aluminium.net/2026/05/12/stop-the-bots-twitch-scam-spam-block-list-april-2026-update/).

Findings that still bind the design:
- Five spellings of one scam line (spacing, combining marks, Cyrillic, leetspeak, fullwidth) reduce to one skeleton. One entry covers every future respacing.
- Exact-skeleton match does not unify `bestviewers` with `bestviewerson`. This is why L2 also carries shingle-set Jaccard similarity.
- Excluded on purpose: wildcard artifacts, bare TLDs, single generic words (they belong to L2's promo-shape signal with corroboration), slurs and political names (that is the blocked-terms feature, with different operator consent), any skeleton under 8 characters.
- Domains are a link-policy input, not a message-text match. General shorteners (`tinyurl.com`, `cutt.ly`) are not in the set; they belong to per-channel link policy.
- SD9: the ~2 500 known-bot account ids in the `dak` list are an L1 risk hint only, never seeded as bans.
- SD8: none of these signatures can reach an Established viewer at any confidence.

The raw phrase and domain lists were cut. The seeder file is the source of truth: `server/src/NomNomzBot.Infrastructure/` (search `SpamCorpusSeeder`).

## raid-recap

Status: built. Code: `raid_recap.vue` in `Infrastructure/Content/Widgets/Assets/`, `Infrastructure/Dashboard/Stats/StreamRecapService.cs`, `IStreamMetric.cs` and `StreamStatsService.cs`, `show_raid_recap` in `RaidStartFlowSeeder.cs` and `PipelinePlatformContentSeeder.cs`. The stream-stats endpoint is commit 56c6f9d20. Commit e4b7cdf60 keeps every stream's end credits. Owner: Stoney.

### 1. Goal

Stoney, 2026-10-16: "feature: i want an ending raid screen with all the stats from the stream like subs." (owner-words.md)

When the streamer raids out, the stream shows a recap. Every number is real. It thanks people. It never asks anyone to subscribe, follow or give. No bully data: no "worst", "most banned" or "most timed out" lists. Labels are translation keys, no text in code.

### 2. Benchmark

Decision: Streamlabs End Credits, Streamer.bot Credits and StreamElements all show vertical lists and none has a raid trigger. We use a grid of cards (a raid hands off in seconds), per-block toggles, fixed label keys, a stream window from the `Stream` row, and the raid commit pipeline as trigger. Goal contributions, pyramids and hype trains are out of scope.

### 3. Stat ledger

Every stat exists today and can be cut to the stream window (from the event journal by time, since the journal has no stream id), except:
- Average viewers: not recorded. Open (section 8).
- New chatters (first time in channel): no stored flag. Not in v1.
- Daily-only stats (songs requested, games played) are not per stream.

Chatter names appear only for people who gave a public Twitch name in chat. Lists show thanks (gifters, cheerers, raiders, top chatters), never a moderation list.

### 4. Design

One system widget, `raid_recap`, full scene (1920x1080 browser source). The `layout` setting picks `credits` (default) or `grid`. Both read the same data from the same API call.

Decision (Stoney, 2026-11-02, owner-words.md): the default is a general rolling credits list that is easy to edit, not Stoney's personal report.

#### 4.1 The default: `credits`

- A fixed header: avatar (if any), title, channel name, date, time live.
- One column of sections that rolls upward and loops. A section with no data is gone. Order: top chatters, subscriptions (gifters with counts, then self-subscribers), new followers, raids in, redemptions, song requests, bits, top commands, hype train line (only if a train ended), thank-you line.
- `rollSeconds` default 40, held between 10 and 300. A short list still rolls with a gap before the loop.
- `prefers-reduced-motion` stops the roll. `roll` off holds the top still.
- The saved picture (Analytics, Recaps; Stoney, 2026-12-23) is drawn from the channel's own recap widget, in its own saved code, at the size of the stream. The built-in widget draws its cards instead of the rolling list there: rows of four on a wide picture, rows of two on a tall one. A list that does not fit says how many more there are.
- Neutral dark background, white text, no cards. One accent color on one line (time live). Avatar is a circle. No buttons.

#### 4.2 Settings

Every visible word is a label key and every look knob is a catalogue setting.

| Setting | Default | Does |
|---|---|---|
| `layout` | `credits` | `credits` rolling list or `grid` card grid |
| `holdSeconds` | 60 | How long the recap stays, then fades |
| `rollSeconds` | 40 | One pass, 10 to 300 |
| `roll` | on | Off holds the first screenful |
| `hueByDay` | off | On: day-of-month rainbow (31 steps) |
| `accentColor`, `timeZone` | empty | Empty = neutral color, viewer's own zone |
| `show*` (Subs, Raids, Chatters, Songs, Bits, Followers, Redemptions, TopCommands) | on | One switch per section |
| `metrics`, `labels` | all, English | The numbers read, the words shown |

The default `thanks` label is general. "coding, tunes and vibes" belongs to Stoney's channel only. A stored widget with no `layout` key gets `credits`.

#### 4.3 How to edit it

The widget file has five parts, each with one short comment: settings, data, sections, cards, styles. Change a label for words, a setting for look, the top variables for type sizes.

#### 4.4 The `grid` layout (Stoney's personal look)

Stoney's own recap stays as `layout: grid`, with `hueByDay` on and `timeZone` `Europe/Amsterdam`. Stat cards in a 12-column grid: headline row (duration, peak viewers, messages, commands run), then data cards (subscriptions, raids, chatters, songs, bits, followers, redemptions, top commands). shadcn new-york tokens, concentric radius, one accent on the headline row, no buttons. An empty card is hidden; a stat the bot could not read shows a dash. It appears on the "Raid committed" signal, holds `holdSeconds`, then fades. A new stream clears it.

#### 4.5 Owner feedback on the preview (2026-10-16 to 10-20)

Settled rules from Stoney's feedback (all quotes are in owner-words.md):
- Subscriptions card: each gifter with their gift count, then each person who subscribed themselves. Gift recipients are not listed.
- Music card: top 5 requesters by count, no song titles.
- One card per topic, no second list inside a card. A list only scrolls when longer than its card. Time shown in CET/CEST (Amsterdam).
- Look copies the channel's Leaderboard and Logo badge widgets: one hue `--base`, five shades, 45-degree see-through gradient with blur. Hue is fixed per stream: `(day - 1) * 360 / 31`, day of month the stream started (Amsterdam). Day 1 red, day 15 green.
- Fluid layout: the grid is built only from blocks with data. Empty blocks drop out and the rest grow. Card size follows content weight.
- The bottom-left cell is always the streamer card: real Twitch profile image, large, with the channel name, loaded with `crossorigin="anonymous"` so PNG export is not tainted. Up to 12 cells (4 x 3). Layouts by cell count 1 to 12: 1, 2, 3 = one row; 4 = 2/2; 5 = 3/2; 6 = 3/3; 7 = 4/3; 8 = 4/4; 9 = 3/3/3; 10 = 4/3/3; 11 = 4/4/3; 12 = 4/4/4. The streamer card is the first cell of the last row.
- `holdSeconds` is 60. The raid countdown is at least 90 s, so the ending scene keeps the last 30 s.
- Trigger is the `!raid` command's raid commit pipeline. No stream-offline trigger.

### 5. API

Decision (Stoney, 2026-10-17, owner-words.md): no hand-made endpoint per stat. One endpoint `GET /api/v1/dashboard/{channelId}/stream-stats?streamId=&metrics=a,b,c` (default latest stream, all metrics). Each metric is one class implementing `IStreamMetric`, registered in DI. A new metric is a new class, never a new endpoint. An unknown key is a 400 naming the key. OpenAPI describes every metric shape.

SDK: one call, `NomNomz.data.streamStats({ stream?, metrics })` for widgets and `NomNomz.api.stats.stream(...)` for scripts, generated in `SdkRuntimeSurface.cs`. The return type is `Pick<NnzStreamMetricMap, K>`. A new metric extends the map, never adds an SDK method. A contract change lands with its `server/openapi/v1.json` change in one commit.

### 6. Widget and 7. Pipeline step

- The widget receives the full data as one hub event, `raid_recap.show`, sent through `IWidgetEventNotifier.SendWidgetEventAsync`. It never computes numbers itself. It is a channel-owned system surface, not a gallery item.
- The `show_raid_recap` action builds the data and sends the event. It is fail-closed like `widget_event`: a widget not open in a browser source gives a typed failure, no throw.
- It is the FIRST step of the raid commit flow, before `obs_streaming stop`, with `ContinueOnError: true`. A streamer's own edited pipeline is never touched.

### 8. Open

- Average viewers per stream is not recorded (no code match for AverageViewers or AvgViewers). Add it to `StreamStatusPollingService` with a migration in both sets.
- A stream ending right after the raid may cut the screen. The streamer adds a wait step in the raid pipeline; v1 adds none.

## raid-defence

Status: backend built, dashboard and a few routes open. Read on master `8616138e7`, 2026-12-12.

Built (checked this round): `RaidWave`, `RaidWaveMember`, `RaidWaveJudge` in Domain; `Infrastructure/Moderation/RaidDefence/` (`RaidDefenceService`, `RaidDefenceActions`, `RaidObservationWindow`, `RaidSilenceGate`, `RaidWaveSweepWorker`), `RaidDefenceHandlers.cs`, `RaidWaveConfiguration`; `SpamDefensePolicy` columns `RaidDefenceEnabled`, `ShieldAuto`, `BurstOpensWave`, `WatchMinutes`; `IRaidDefenceService.ReleaseAllAsync`. Commits ab2795c4b (restrict-and-hide with release-all) and a906a6e12 (raider assessment). Tests: `RaidDefenceServiceTests.cs`, `RaidAssessmentServiceTests.cs`.

Watch-only (chosen, never configured, or the first seven days): the wave is recorded and a notice shows, nothing in the channel changes. A flag cleared on Twitch releases that person too. Routes: `RaidWavesController` (release all, release one).

Still open: the dashboard raid-wave banner and review list (nothing in `dashboard/src`), and Q1 to Q4 below.

Stoney's words (2026-12-12 rate-defense quote, 2026-10-11 "Never punish the wrong person") are in owner-words.md.

### 0. The core rule

The bot suspects a hate raid only when a wave of strangers (never seen in this community) shows a shared attack pattern (hateful or copy-paste text, coordinated names or timing) that known members do not share. It then silences only those strangers (restrict, hide from every output) and a person decides.

### 1. Signals

Decision: size and newness alone are never a signal. Every signal below is already held by the bot unless noted.

- Ever chatted here before (own message record), first seen, message count, follower, sub (`ViewerProfile`), days active (`ChannelChatterDay`).
- Trust tier: Established is immune before any scoring; SemiTrusted covers good standing in other NomNomzBot channels (`TrustTierLadder.cs`).
- Twitch low-trust flag from EventSub `channel.suspicious_user.*`.
- Account age and follow age. Stanford study (arXiv 2301.03946): 25% of hate-raid bots were created within 2 days of first use, 99.6% of bot names were letter-digit strings, messages in most raids were sent in under 16 seconds, text is largely identical.
- Raiding channel history (`RaidAssessmentService`, verdict unknown or hostile).
- Not available: who is inside a raid (`channel.raid` carries only the raiding channel and a count) and a first-time chatter flag on the message (derive it from our own record).

Key finding: the study found no direct evidence hate raids used the raid button. The defence cannot hang on the raid event. It also opens on a burst of strangers.

### 2. Platform tools

Rule: the platform guards the door (raid filters, verified chat, Shield). The bot guards what it owns: overlays, alerts, TTS, rewards, games, currency, plus the Twitch restrict call.

- Twitch: restrict (Helix suspicious status, `moderator:manage:suspicious_users`) is our silence action. Shield Mode is on/off only (`TwitchLockdownAdapter.cs`); never rebuild its bundle. Verified chat and incoming raid filters have no API: show "set on Twitch" with a link.
- Kick and YouTube have no chat-mode or raid API: output silence and mod alert only, and the dashboard says so.
- Other tools (Sery_Bot, Wick) key on newness alone, which `docs/community-safety.md:95` forbids ("removing every new account, drives away real newcomers").

### 3. The response: silence first, decide second

Base rule: `docs/community-safety.md:105-126`. To suspected strangers in a confirmed wave the bot:
1. Restricts on Twitch (Kick and YouTube: skip).
2. Hides them from every output: alerts, overlays, overlay chat, TTS, song requests, rewards, games, currency.
3. Holds their raid and follow alerts in a queue, released on undo.
4. Turns Shield Mode on, if the streamer allowed it. Bot-started Shield ends when the wave closes.
5. Posts one short note to mods. No public notice.

The bot never bans or times out on its own in this flow, never touches a known member, never acts on a stranger who only watches or writes normal text, never acts on viewer count.

Undo: "Friendly raid: release all" (primary button), "Release" per person, "Ban all restricted" stays a mod's own click with a confirm.

### 4. False-trigger rules

- Big friendly raid: varied non-hostile text, no shared pattern, no action.
- One troll in a friendly raid: one account is not a wave; normal spam defence handles the line.
- New friend raid (verdict `unknown`): opens a watch window only.
- Viewbot: presence is never an offence.
- Known members quoting the hate: excluded before scoring.
- Raid from a banned or network-blocked channel (`hostile`): strict watch, still needs the pattern.

### 5. Spec

Terms: known member = chatted here before the wave, or older follower, or sub/VIP/mod, or tier Known or higher, or SemiTrusted, or operator-granted. Stranger = none of these. Wave = a window opened by `channel.raid`, the chat raid notice, or a burst of first-time strangers.

Decision (pattern, not a count): a wave is a suspected hate raid when (A) most chatters are strangers, (B) two or more strangers share an attack mark (flagged hateful line, same or near-same text, generated names created close together), and (C) known members in the window do not share the mark. A `hostile` raider or a Twitch low-trust flag makes B easier, never skips it. Only strangers who carry the mark are silenced.

Streamer view: a banner "Possible hate raid. N strangers silenced. Your community is not affected." with primary "Friendly raid: release all" and secondary "Review" (per person: mark, message, account age, release). Mockup: `https://dev.nomercy.tv/posts/layout-mockups/3-live-split.html?ch=qtkitte&practice=raid` (stage strip Calm/Watch/Raid/Over, four meters, one next-step button at a time, review list ticked by default and untickable, held lines summarized every few seconds, practice run via `RaidDrillService`). Restrict replaces its ban. The mockup's mass-ban dialog is replaced by restrict across channels (O2). Sibling surfaces to match: `ModToolsPanel.vue`, `RaidRulesPanel.vue`, settings `spam-defense` and `trust-policy`.

Defaults: raid defence on; watch window 10 min; stranger burst opens a wave on; hide silenced strangers on (not switchable while restricted); Shield on suspicion asked once at setup (Q2); auto-close after 15 min quiet (Q3).

Failure model: restrict fails, output silence still holds and mods get an alert naming the gap. Shield fails: alert only. Helix account age fails: "unknown", never evidence. Restart mid-wave: wave and members are stored. Lost raid event: the burst still opens a wave.

### 6. Tests

Cases to prove (made-up accounts; raid payload from the Twitch documented example, 9001 viewers): friendly big raid (no restrict); hate raid via raid (20 restricted, 0 bans); known members in the crowd are spared; hate raid with no raid event opens a `burst` wave; release all removes every restriction and held alert; viewbot no action; one troll no wave; restrict 403 keeps output silence plus one alert; restart mid-wave then release.

### 7. Open questions only Stoney can answer

- Q1. Settled (owner 2026-10-10: "i do want to have hate raids and follow bots and best viewer spam to be autoban"). Hate raids, follow bots and viewer spam may auto-ban at high confidence. Every other case flags only. Across channels it stays restrict only.
- Q2. May the bot turn Shield Mode on by itself, or only offer it?
- Q3. Close a wave after quiet, or only when a person closes it?
- Q4. "Seen before": any message ever, or within the last N months?

## massban-research

Not legal advice; no lawyer read this. Stoney's two 2026-12-12 requests are in owner-words.md.

### Decision (Arc, on Stoney's instruction "figure out what is best for the product in the long run"; build S-MASSBAN-O2-BUILD)

- Bulk ban stays inside the acting mod's own channel.
- Across channels the bot only restricts (Twitch suspicious-user RESTRICTED), never bans, and only in channels whose streamer opted in. That channel's own mods ban or clear. This covers the network nuke (`NetworkNukeService.cs:50`), the admin network block and the blocked-term sweep.
- The owner-token leg (P3) is removed.
- The ban reason never travels. Another channel sees only "restricted after a ban in channel X".
- The privacy assessment is `docs/massban-dpia.md`; its short form is the privacy line on the opt-in card (`MassBanOptInCard.vue`). Change them together. The privacy policy itself has no line about this yet.
- P1 (`Scope=all_moderated`) is removed and returns 400 (proof: commit 8ba831eda, `ModerationControllerRemovedScopeTests.cs`).
- A request-plus-decision-card (O3, S-MOD-DECISION-CARD) may come later on top.

### Why

- Twitch spreads a ban as a restrict or flag, not a ban (Shared Ban Info: two-way consent per pair; no API). Shared Chat bans last only for the session.
- Twitch Developer Agreement: no functionality that violates Twitch's Terms, no sharing Twitch Data with third parties without permission, no defamatory material (a shared reason like "hater" is a risk), delete end-user data on request. Community Guidelines name "malicious brigading" as harassment.
- Kick: mass-banning followers or organizing counter-action risks the account. YouTube API policies: Authorized Data may not be shown to anyone but the authorizing user.
- EU: a shared ban record is personal data; the Dutch DPA lists such "zwarte lijsten" as DPIA-mandatory; objection (GDPR Art 21) must be answerable; Art 14 needs notice within a month; hosted NoMercy Labs plus streamers look like joint controllers (Art 26).
- Harm: one wrong ban hits every switched-on channel and the viewer gets N appeals.

### Code state that drove it (master 8616138e7)

P1 all_moderated ban (removed). P2 `actions/mass-ban` (`MassBanConsentService`, `MassBanChannelPlanner`): mod opt-in is a free-text note, not the streamer's word. P3 owner-token leg (removed). P4 shared-chat trust web (`SharedBanService`): low risk. P5 admin network block (`NetworkBlockService.cs:36`). P6 network nuke. The free-text opt-in half of S-MOD-ATTACKED-PROOF is open.

### Not checked

help.twitch.tv Shared Ban Info and safety.twitch.tv harassment pages (404), Kick developer terms, current Discord developer policy, WP65 text, national defamation law, the current Shared Ban Info cap (launch reporting said 30).

## moderation-safety-research

"PLAN" is `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`. It owns every open slice and its done-when. This section keeps the conclusions and settled decisions. Shipped slices are closed in PLAN (for example S-MOD-BANLIST, S-MOD-LOCKDOWN, S-MOD-PROTECTION-STATUS, S-MOD-MASSBAN-FLOOR, S-MOD-OPTIN-VISIBILITY, S-MOD-OWNER-WATCH, S-SPAM-SEED-CORPUS; `git log --grep "close S-MOD"`). The owner request and every verbatim owner quote of the 2026-10-10 incident are in owner-words.md.

Terms: Ban = removal from one channel, no end time. Timeout = ban with an end. Restrict = Twitch suspicious-user status RESTRICTED. Monitor = ACTIVE_MONITORING. Mass ban = one moderator asks for a ban of one account in many channels. Request = one mass-ban ask to one channel. Entrust = a streamer gives one named moderator the mass-ban power for their channel. Decision card = what a channel's mods see for a request: who, why, last messages, "Ban here too". Lockdown = room-wide chat tightening during an attack.

### 1. Conclusions

1. A ban across channels is a request, not a command.
2. Twitch gives the "silence first" tool: Helix Add/Remove Suspicious Status (`ITwitchModerationApi.cs:316`, `:340`); only the manual route calls it (`ModerationService.cs:1357`).
3. Twitch has no list of restricted users. Keep our own record from `channel.suspicious_user.*` events.
4. Twitch Shared Ban Info has no API. "Fill the list" can only mean real Twitch bans.
5. Twitch hides these from bots: verified chat, Block Hyperlinks, permitted terms, private blocked terms, ban-evasion level, Shield bundle, Lead Moderator role, raid filters, appeals, reports. The dashboard shows "set this on Twitch" with a link (S-MOD-TWITCH-ONLY-SETTINGS).
6. AutoMod API trap: an update overwrites every field; always send the full set (S-MOD-PASSTHROUGH-TESTS).
7. Twitch timeout cap is 1,209,600 s. Raider names are unknown until they talk.
8. Block Hyperlinks exempts mods and VIPs, so our own link filter must check VIPs.
9. Every automatic action needs a one-click "this was wrong" (S-MOD-WRONG-ACTION-REPORT).
10. Own output gaps: TTS censor (24 mild words, no normalization), alerts, command echoes, reward input, quotes, media titles and Discord text have no filter; lockdown stops Twitch chat only. TTS incidents (Alfie 2019, Neuro-sama 2023, Nothing Forever 2023) all ended in a streamer suspension, so the filter runs before speech.
11. Admin and security gaps (open): S-MOD-BAN-RATE-STEPUP, S-MOD-NUKE-CAPS-AUDIT, S-MOD-ATTACKED-PROOF, S-MOD-IMPERSONATION-LIMITS, S-MOD-NOTICE-ALL-PATHS, S-MOD-ACTOR-AUDIT, S-MOD-REVOKE-SESSIONS, S-MOD-APIKEY-LIMITS.
12. Token custody (threat model written: section 6; open, order: revoke-on-disconnect, kill switch, key custody, audit, least scope, federation): S-TOKEN-REVOKE-ON-DISCONNECT, S-TOKEN-KILL-SWITCH, S-TOKEN-KEY-CUSTODY, S-TOKEN-AUDIT, S-TOKEN-USE-AUDIT, S-TOKEN-LEAST-SCOPE, S-FEDERATION-SIGNED-REQUESTS.
13. Multi-platform: Kick and YouTube have no chat-mode API, X Live no chat-moderation API. Show "not available on this platform" with a reason. Open: S-MOD-LOCKDOWN-MULTI, S-SAFETY-ROOM-MODES, S-MOD-CAPABILITY-FLAGS, S-MOD-EVENTSUB-CONSUMERS (topics with no consumer: `automod.settings.update`, `automod.terms.update`, `channel.chat_settings.update`, `channel.chat.user_message_hold`, `channel.chat.user_message_update`), S-MOD-RATE-HEADERS, S-MOD-CROSS-PLATFORM-BAN, S-MOD-PROJECTION-PROVIDER (`ModerationProjectionService.cs:253`, `:296`).
14. Other harms (open): S-MOD-DOX-TERMS, S-SAFETY-DOXX, S-SAFETY-FAKE-NAME, S-MOD-OTHER-HARMS and S-MOD-PHRASE-ALERT (alerts only, never an automatic action), S-MOD-CLIP-WATCH, S-MOD-CLIP-TITLE-CHECK, S-MOD-TEXT-GATE, S-MOD-MOD-LOAD.
15. Direction: no mass-report automation (S-MOD-EVIDENCE-PACK); no central ban list (S-SPAM-NETWORK stays blocked, it shares signatures never bans; S-SHAREDBAN-FEDERATE-OUT delivers a published ban as a request, never a ban).

### 2. Design rules from other tools

Shared lists turn into vendetta tools. Do not announce an attack repeatedly (S-MOD-ANNOUNCE-RATELIMIT). Username similarity is not proof of evasion. Warn first; one meaning per word; bulk actions need a queue, progress and report; escalate on repeats. A filter is tested before it saves (S-MOD-FILTER-TEST). A removal log persists. Rules are visible and explainable (SD7); a won appeal undoes the action. We must never look like Twitch.

### 3. Settled decisions

Rule: the owner's newest words win by date; the 2026-10-10 words are the newest.

- Mass ban: one switch per moderated channel, off at the start, saved at the click; the broadcaster's refusal wins (S-MASSBAN-OPTIN-TOGGLES). Being a moderator is the trust; `!allow massban` stays lead moderator and up. Entrust names who holds the power (S-MASSBAN-ENTRUST).
- Mass-ban power is a named Critical grant (`moderation:nuke` for network nuke; mass ban has its own row, shipped). Two grants: origin and entrust per target.
- Request flow: a switched-on channel bans at once; an own, attacked or offline channel bans at once; a live switched-on channel waits for `!allow massban`; a switched-off channel gets a decision card, restricted while it waits. An accepted request ends as a real Twitch ban. Every request carries evidence. (This is superseded across channels by massban-research above: restrict only.)
- Mass-ban reasons: hate, insults, harm only. Local bans get a 10 s Undo; a request is undone by withdrawing it.
- System-owner VETO may skip the accept step for one batch, named and visible.
- Auto-ban (owner 2026-10-10: hate raids, follow bots and viewer spam may auto-ban; other cases flag only) only at high confidence for hate raids, "best viewers" spam and proven follow bots (S-SPAM-AUTOBAN, S-FOLLOWBOT-AUTOBAN); never for Trusted and up; established viewers only get a flag.
- A ban elsewhere may raise the watch level to Monitor, never cause a ban alone. Risk multiplies, never adds; trust weights are editable (S-MOD-RISK-WEIGHTS).
- Spam dry run is the default for 7 days; build the replay first (Q11, recommended).
- "Hold": mass ban = "waiting for a decision"; chat filters = "queue" (S-CHATFILTER-HOLD).
- One live protection card (S-SAFETY-MONITOR), one oldest-first queue (S-UF-M6a, S-MOD-QUEUE-ONE-LIST), one shared notes store (S-UF-M1a), one user hub (S-USER-HUB), live everywhere (S-LIVE-EVERYWHERE), decision card (S-MOD-DECISION-CARD), mass-ban history with deciding mod (S-MASSBAN-HISTORY, S-MASSBAN-REQUESTER-RECORD; nothing revokes the power on its own).
- Role name is LeadModerator, shown "Lead Moderator". Users see role names, never numbers.
- Lockdown: S-MOD-LOCKDOWN (shipped) owns the spike banner and automatic trigger; S-SPAM-LOCKDOWN-WIRE wires it; S-MOD-LOCKDOWN-OUTPUT extends it to alerts, TTS and overlay chat.
- Safe default for a channel with no mods (S-MOD-ZERO-MOD-PRESET). Community data is real platform data only; a failed load never shows an empty list.

### 4. Questions

Settled: hate raids, follow bots and viewer spam may auto-ban at high confidence, other cases flag only, chatters spared (Q1, owner 2026-10-10); mod's own judgment per channel (Q3); nothing revokes the power on its own (Q5).

Recommended, not yet confirmed by Stoney: Q2 "Ban here too" by LeadModerator and up plus the streamer; Q4 Shared Chat partner may accept a session's bans at once; Q6 nuke reversal has no time limit; Q7 an undecided request lifts its restriction after 7 days and tells the requester; Q9 a ban elsewhere may raise a viewer to Monitor, never a ban; Q10 the "this user is marked" message goes to mods only; Q11 replay first.

Tokens (Stoney's calls): hosted refuses large streamers' tokens by the streamer's own choice; each self-host registers its own Twitch app; a throwaway Twitch app and test account are needed for live revoke tests; a cloud KMS or HSM only if hosted ever runs for third parties; a provider-revoke failure still completes the local disconnect and retries; the incident mail to legal@twitch.tv comes from Stoney; a wrong root key stops the app on hosted and self-heals on self-contained.

### 5. Code still to change

`MassBanChannelPlanner.cs:216-224` still follows the 2026-10-05 live-only hold rule; the 2026-10-10 rule needs a code slice.

### 6. Token custody threat model (S-TOKEN-CUSTODY-THREAT)

Scope: every stored platform token (Twitch, Spotify, Discord, YouTube, bot tokens) and the keys that wrap them. Facts this model starts from, read in code:
- Each token is encrypted under a per-subject key (DEK). The DEK is wrapped in the database under the root key (KEK).
- KEK custody (`OsSecureStoreKeyVault.cs`, `LoadLocalKek`): `Encryption:Key` when set (HKDF-derived, not on the volume); else Windows DPAPI; else a generated file `root-kek.key` in the data folder (`DataFolderKekStore.cs`), which travels with a backup of that folder.
- `docker-compose.yml` passes `Encryption__Key=${ENCRYPTION_KEY}` from the host environment.
- Deployment modes: `SelfHostLite` (SQLite), `SelfHostFull` (Postgres), `Saas` (`DeploymentMode`). The same code runs in all three; only key custody and who can reach the host differ.

Impact scale used below: a stolen Twitch user token with moderation scopes can ban, timeout and delete in that channel; a bot token can speak as the bot in every channel that added it; a stolen KEK plus a DB copy exposes every token at once.

#### 6.1 Self-host lite (one streamer, SQLite, Windows or Linux)

T1. Copy of the data folder (backup, cloud sync, shared drive) carries the DB and `root-kek.key`. Mitigation: on Windows the KEK is DPAPI-bound to the user profile, so a copied folder alone is not enough; on Linux set `Encryption:Key` so the KEK is not on the volume; docs tell the owner to exclude `keys/` from synced backups.
T2. Another local account or malware running as the same user reads the files. Mitigation: out of scope for the bot (the OS boundary is the control); keep token scopes least (S-TOKEN-LEAST-SCOPE) so the loss is limited; the owner can revoke at Twitch (S-TOKEN-KILL-SWITCH).
T3. Key file lost. Mitigation: all wrapped secrets are unreadable; the app asks for sign-in again (never silently runs with a new key); documented as a re-auth, not data loss.
T4. Tokens leak through logs or support bundles. Mitigation: tokens are never logged; the support bundle drops secret fields; a test greps logs for token shapes.

#### 6.2 Self-host full (Postgres, Docker, a small community)

T5. Database dump (backup job, leaked volume snapshot) without the KEK. Mitigation: ciphertext only; with `Encryption:Key` in the environment the KEK is not in the dump. Without it the data-folder fallback applies (T1); the owner is warned in the inbox (S-XTR-11, never breaks a running install).
T6. `.env` or container environment exposed (CI log, shared compose file). Mitigation: `Encryption:Key` is read from the host environment only; never printed; rotation procedure is a re-wrap of the DEKs (`DekRotationService`), not a re-auth of every user.
T7. Other operators or friends on the same instance. Mitigation: a moderator never sees another channel's token; tokens decrypt only inside the service that needs them (the Helix token resolver and the vault), and every use is auditable (S-TOKEN-USE-AUDIT).
T8. Redis or Postgres reachable from the network. Mitigation: bind to the internal network only, password required; tokens in Redis are never stored (cache holds ids, not secrets).

#### 6.3 SaaS (hosted by NoMercy Labs, many channels)

T9. Database breach. Mitigation: per-subject DEKs under one KEK held outside the database (the host environment today); a stolen DB alone is ciphertext. Residual: the KEK sits on the same host class. Target: a cloud KMS or HSM if hosted ever runs for third parties (owner call, section 4).
T10. Host takeover (an attacker on the app server reads the KEK and the DB). Mitigation: least scope per token; large streamers choose not to give hosted their token (owner call, section 4); a kill switch that revokes all tokens of one channel at Twitch; Twitch incident contact is Stoney's.
T11. Insider access (a maintainer with database access). Mitigation: no plain token in any table or log; reading a token needs the service path, which writes a use record; impersonation records the real operator (S-MOD-ACTOR-AUDIT) and has limits (S-MOD-IMPERSONATION-LIMITS).
T12. One tenant's bug reads another tenant's token. Mitigation: token lookups are keyed by the tenant and run through one resolver; tests assert a channel never borrows another streamer's token (the resolver already refuses the self-host owner fallback on `Saas`).
T13. A disconnected or deleted channel keeps a live token. Mitigation: revoke at the provider on disconnect and on erasure (S-TOKEN-REVOKE-ON-DISCONNECT); a provider-revoke failure still completes the local disconnect and retries.
T14. Wrong root key at start. Mitigation: hosted stops the app instead of running with unreadable tokens; self-contained installs self-heal by asking for sign-in again (owner call, section 4).

#### 6.4 Federation (instance to instance, feature-gated, not built)

Design: authentication federates, authorization stays local (`identity-access.md#federation-oidc`). Each instance keeps its own tokens and its own KEK. No token, DEK or KEK ever crosses an instance boundary. What crosses is a signed envelope (`rsa-sha256`) carrying stable external ids and an event, never a credential.

T15. A peer forges an event (a fake shared ban). Mitigation: gate order is signature, peer binding, accept-set, replay, opt-in, journal; unknown types fail closed (`schema_invalid`); an applied federation event restricts only and never bans (section 3).
T16. A trusted peer is compromised. Mitigation: trust is per peer and revocable (`iam:manage`); opt-in is per channel; a revoked peer's key is refused at the next request; applying is default-deny.
T17. Replay of an old envelope. Mitigation: the journal `EventId` is the dedupe key (`replay` rejection).
T18. Peer asks for a token ("run this action as the streamer"). Mitigation: there is no such message type; every action runs on the receiving instance with its own local grant; a request that needs a streamer token is refused (`peer_untrusted` or `schema_invalid`).
T19. Signing key theft. Mitigation: the signing key is separate from the KEK and rotatable (peer keys have an active/retired state); asymmetric signing with a published JWKS is the prerequisite (decisions-resolved #4).

Open questions for Stoney (written as questions, not decisions):
- Q-T1. Where does a federation signing key live on SaaS: the same host environment as the KEK, or a separate KMS key?
- Q-T2. Should a peer outage or a revoked peer notify the channel owner in the inbox, or only the system owner?
- Q-T3. Is a cloud KMS wanted before the first third-party hosted deployment (it moves T9 and T10 from residual to mitigated)?
