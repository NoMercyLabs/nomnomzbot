# Pipelines and Commands

Command and pipeline engine, tree model and editor, custom events, automation API, template helpers. Each H2 is one former spec; its name is the old file name.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

## commands-pipelines

**Status:** as-built reference + design intent. Each section says what ships in `server/src` today; text marked **unbuilt** is design intent that no code implements, and its build-or-cut call belongs to the owner (§0 has the per-section status table). Data source of truth: locked DB schema
`.claude/docs/design/spec/data-schema.md` (G.2, G.2a, G.3, H.1–H.7, I.1, I.2, M.5), execution-model decision
`.claude/docs/design/spec/pipelines-commands.md`, stack `.claude/docs/design/spec/twitch-platform.md`,
defaults `.claude/docs/design/spec/identity-access.md`.

**Namespace:** `NomNomzBot.*`. **.NET 10 / C# 14 / EF Core 10.** File-scoped namespaces, `Nullable`
enabled, async all the way, `Result<T>` (`NomNomzBot.Application.Common.Models`) over exceptions/null. App JSON =
**Newtonsoft.Json** (per schema §1.4 + conventions). Surrogate PKs = `Guid` via `Guid.CreateVersion7()`. Tenant key
`BroadcasterId` is **`Guid`** (FK→`Channels.Id`). Soft-delete via `IsDeleted`+`DeletedAt` global filter.

> **Scope of this subsystem (owns):** authored `Commands` (T1 template / T2 pipeline / T3 code-trigger), built-in
> command enable/disable+override (`ChannelBuiltinCommands`), the normalized pipeline model
> (`Pipelines`/`PipelineSteps`/`PipelineStepConditions`) + execution engine + `ICommandAction` blocks + condition
> evaluators + template variables (`ITemplateResolver`), per-command cooldowns (`ICooldownManager`, in-memory),
> `Timers`, `EventResponses`, and the per-run telemetry (`PipelineExecutions`; `CommandUsage` is an entity with no writer today).
>
> **Out of scope (consumed via existing interfaces, NOT redefined here):** the T3 sandbox itself
> (`IScriptExecutor` / Wasmtime+Jint, owned by the sandbox-execution subsystem — this subsystem only references
> `CodeScripts.CurrentVersionId` from a `run_code` step and calls `IScriptExecutor`), chat send / moderation
> (`IChatProvider`), music (`IMusicService`), tenant resolution (`ICurrentTenantService`), event bus
> (`IEventBus`/`IDomainEventDispatcher`), HTTP egress vault (`HttpEgressAllowlist` rows are owned here as config but
> the `http_request` action's SSRF-hardened client is the sandbox subsystem's), token vault, crypto.

### 0. History note and implementation status

**History.** This spec began as the rebuild plan for two parallel pipeline stacks and `int`-keyed entities. That rebuild landed: one action/condition contract (`ICommandAction` / `ICommandCondition`, `Application/Abstractions/Pipeline`), `Guid` keys, the normalized `Pipeline` / `PipelineStep` / `PipelineStepCondition` model, and a fail-closed engine (an unknown action or condition aborts the run; an action exception stops it). The old per-row "existing → action" table is retired. Later work added the tree model (`pipeline-control-flow.md`, `pipeline-tree-and-editor.md`), deferred execution (§10) and the built-in reply catalogue (§11).

#### Implementation status (checked 2026-09-30)

| § | Subject | Status |
|---|---|---|
| 1 | Entities | Built. Column deltas and the extra entities are listed in §1. `CommandCooldownState` (G.3) and `CommandUsage` (M.5) exist but no code writes them. |
| 2 | Domain events | Partly built: `CommandExecutedEvent` (a failed run has `Succeeded = false`) (plus `VoiceTriggerFiredEvent`). Every other event is **unbuilt**. |
| 3.1 | `ICommandService` | Built; different signatures. |
| 3.2 | Command dispatch | Built as `ChatMessageHandler`; `ICommandDispatcher` does not exist. |
| 3.3 | `IPipelineEngine` | Built; different request/outcome shape plus the resume methods. |
| 3.4 | `IPipelineService` | Built; no `ValidateAsync` (validation is `POST pipelines/validate` → `ICommandConfigValidator`); adds `GetBlastRadiusAsync`. |
| 3.5 | `IPipelineCompiler` | **Unbuilt.** |
| 3.6 | `ICommandConfigValidator` | Built in a smaller shape; the tainted-payload guard and trigger validation are **unbuilt**. |
| 3.7 | Timers | Built as `ITimerManagementService` + the `TimerService` background worker. |
| 3.8 | `IEventResponseService` | Built; no `TriggerAsync` (runtime is `IEventResponseExecutor`). |
| 3.9 | `IBuiltinCommandService` | Built; different shape. |
| 3.10 | `IBuiltinCommandCatalog` / `IBuiltinCommand` | Built. |
| 3.11 | `ICooldownManager` | Built; synchronous and in-memory, string-keyed. |
| 3.12 | Registries | **Unbuilt**; actions and conditions are DI-scanned. |
| 3.13 | Action / condition contract | Built as `ICommandAction` / `ICommandCondition`. |
| 3.13a | Tier authoring caps | Wired for `custom_commands` through `LimitedResourceRegistry`; the other keys were not re-checked. |
| 4 | DTOs | Built; the shapes differ (§4). |
| 5 | Endpoints | Built; §5 lists the as-built routes. |
| 6.1 | Actions | Built except `random_response`, `http_request`, `send_whisper`. Catalogue: `GET channels/{channelId}/pipelines/actions`. |
| 6.2 | Conditions | `user_role`, `random`, `comparison` built; `var_compare`, `cooldown` **unbuilt**. |
| 6.3 | Template variables | Built as `ITemplateResolver`; the placeholder grammar is single-brace `{name}`. The `{{ }}` grammar, `if.*` helper and duration/instant formatter are **unbuilt** (the grammar decision is the owner's). |
| 6.4 | Regex matching | `IRegexMatcher` **unbuilt**; `MatchMode=Regex` uses a plain `Regex` with a 100 ms timeout. |
| 7 | DI | As-built listing in §7. |
| 10 | Deferred execution | Built. |
| 11 | Built-in reply catalogue | Built. |

### 1. Entities (locked schema — owned by this subsystem)

All defined in `.claude/docs/design/spec/data-schema.md`. **Do not redefine columns**; this lists ownership, the
EF entity class (`NomNomzBot.Domain/Commands/Entities/`), key fields, and the converter/enum flags. The as-built column deltas follow the table. Every row carries
`BroadcasterId : Guid` (FK→`Channels.Id`, `ITenantScoped`) unless noted. `[VC:JSON]` = `ValueConverter`+`ValueComparer`
over Newtonsoft.Json; `[VC:enum]` = enum↔text converter. `ConfigSchemaVersion : int` (default 1) on every
app-interpreted-JSON config table is the per-row upcast anchor.

| # | Entity (`Domain/Commands/Entities/*.cs`) | Base | PK | Key fields / types |
|---|---|---|---|---|
| **G.2** | `Command` | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId:Guid`; `Name:string(100)`; `NameNormalized:string(100)` (unique `(BroadcasterId,NameNormalized)`); `PrefixMode:string(20)`[VC:enum] `Default`\|`Custom`\|`None`; `CustomPrefix:string(8)?` (when `Custom`); `MatchMode:string(20)`[VC:enum] `StartsWith`\|`Exact`\|`Contains`\|`Regex` (default `StartsWith`); `MatchPattern:string(200)?` (required when `MatchMode=Regex`, else null); `Tier:string(20)`[VC:enum] `template`\|`pipeline`\|`code`; `Description:string(500)?`; `Aliases:List<string>`[VC:JSON]; `TemplateResponse:string(2000)?`; `TemplateResponses:List<string>?`[VC:JSON]; `ConfigSchemaVersion:int`; `PipelineId:Guid?` (FK→Pipelines); `MinPermissionLevel:int` (persisted ladder value; the DTOs expose the rung name, §4.1); `CooldownSeconds:int`; `UserCooldownSeconds:int` (0=off); `CooldownPerUser:bool`; `IsEnabled:bool`; `IsPlatform:bool`; `UseCount:long`; `LastUsedAt:DateTime?` |
| **G.2a** | `ChannelBuiltinCommand` | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId:Guid`; `BuiltinKey:string(100)` (unique `(BroadcasterId,BuiltinKey)`); `IsEnabled:bool`; `ConfigSchemaVersion:int`; `OverridesJson:BuiltinCommandOverrides?`[VC:JSON] (POCO shape in §4.5: `Enabled:bool` toggle + `CustomResponseTemplate`/`CooldownSeconds`/`MinRole`, each nullable=inherit) |
| **G.3** | `CommandCooldownState` | *(append-ish, no soft-delete)* | `Id : long` | `CommandId:Guid` (FK→Commands); `BroadcasterId:Guid`; `UserId:Guid?` (null=global per-command); `LastInvokedAt:DateTime`; `ExpiresAt:DateTime` (TTL sweep); unique `(CommandId,UserId)` |
| **G.4** | `NamedCounter` | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId:Guid`; `Key:string(50)` (unique `(BroadcasterId,Key)`); `Value:long` — persistent cross-command counter backing `{{count.<name>}}` + `set_counter`/`adjust_counter`. Owned by this subsystem. |
| **H.1** | `Pipeline` | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId:Guid`; `Name:string(200)`; `Description:string(500)?`; `TriggerKind:string(30)`[VC:enum] `command`\|`event`\|`timer`\|`manual`\|`webhook`; `IsEnabled:bool`; `MaxStepCount:int`; `TriggerCount:long`; `LastTriggeredAt:DateTime?`; `GraphJsonCache:string?`[VC:JSON, **cache only** — rows below are truth] |
| **H.2** | `PipelineStep` | `BaseEntity` | `Id : Guid` | `PipelineId:Guid`; `BroadcasterId:Guid`; `ParentStepId:Guid?` (branch nesting); `Branch:string(10)?`[VC:enum] `then`\|`else`; `Order:int` (unique `(PipelineId,Order)`); `ActionType:string(60)` (snake_case registry key; **unknown ⇒ save-fail**); `ConfigJson:Dictionary<string,object?>`[VC:JSON, **MUST NOT** carry tenant/credential/url — enforced by `ICommandConfigValidator`]; `ConfigSchemaVersion:int`; `CodeScriptId:Guid?` (FK→CodeScripts, **only** when `ActionType="run_code"`); `IsEnabled:bool` |
| **H.3** | `PipelineStepCondition` | `BaseEntity` | `Id : Guid` | `PipelineStepId:Guid`; `BroadcasterId:Guid`; `ConditionType:string(40)`[VC:enum] `user_role`\|`random`\|`var_compare`\|`cooldown` (**unknown ⇒ fail-closed**); `Operator:string(20)?`[VC:enum]; `LeftOperand:string(500)?`; `RightOperand:string(500)?`; `Negate:bool`; `Order:int` |
| **H.4** | `PipelineExecution` | **[APPEND-ONLY]** (`CreatedAt`/`StartedAt` only) | `Id : long` | `PipelineId:Guid`; `BroadcasterId:Guid`; `TriggeredByUserId:Guid?`; `TriggerKind:string(30)`; `Status:string(20)`[VC:enum] `success`\|`failed`\|`timeout`\|`denied`; `HostCallCount:int`; `DurationMs:int`; `ErrorMessage:string(1000)?`; `StepLogsJson:List<StepExecutionLog>?`[VC:JSON, bounded, PII-excluded, TTL-purged]; `StartedAt:DateTime`; `CompletedAt:DateTime?` |
| **H.5** | `CodeScript` *(referenced; T3 owns lifecycle)* | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId`; `Name:string(100)` (unique `(BroadcasterId,Name)`); `Language:string(20)` `typescript`; `CurrentVersionId:Guid?`; `IsEnabled:bool`; `AuthorUserId:Guid?`; `LastRuntimeError:string?`; `LastRanAt:DateTime?` — **this subsystem reads `CurrentVersionId` from a `run_code` step; it does not author scripts.** |
| **H.6** | `CodeScriptVersion` *(referenced)* | **[APPEND-ONLY]** | `Id : Guid` | `CodeScriptId`; `Version:int`; `SourceCode`; `CompiledJs:string?`; `CompiledHash:string(64)`; `ValidationStatus:string(20)` `valid`\|`rejected`\|`pending`; `DeclaredCapabilitiesJson`[VC:JSON]; `PublishedAt:DateTime?` — read-only here. |
| **H.7** | `HttpEgressAllowlist` *(config owned here, used by `http_request`)* | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId`; `Fqdn:string(253)` (unique `(BroadcasterId,Fqdn)`); `ApprovedByUserId:Guid?`; `IsEnabled:bool`; `MaxResponseBytes:int`; `MaxRequestBytes:int` (default 8192; outbound request-body cap — **reject, not truncate**, when exceeded); `AllowRequestBody:bool` (default false; GET/HEAD never carry a body); `AllowedMethods:string(100)` (CSV of permitted HTTP methods, default `GET`; request method must be in it); `PathPrefix:string(255)?` (optional path-prefix restriction; null = any path on the FQDN) |
| **I.1** | `Timer` | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId`; `Name:string(100)`; `Messages:List<string>`[VC:JSON]; `ConfigSchemaVersion:int`; `PipelineId:Guid?`; `IntervalMinutes:int`; `MinChatActivity:int`; `IsEnabled:bool`; `LastFiredAt:DateTime?`; `NextMessageIndex:int` |
| **I.2** | `EventResponse` | `SoftDeletableEntity` | `Id : Guid` | `BroadcasterId`; `EventType:string(100)` (index `(BroadcasterId,EventType)`); `ResponseType:string(50)`[VC:enum] `chat_message`\|`overlay`\|`pipeline`\|`none`; `Message:string(2000)?`; `PipelineId:Guid?`; `MetadataJson:Dictionary<string,string>`[VC:JSON]; `ConfigSchemaVersion:int`; `IsEnabled:bool` |
| **M.5** | `CommandUsage` | **[APPEND-ONLY]** | `Id : long` | `BroadcasterId`; `CommandId:Guid?`; `CommandNameSnapshot:string(100)`; `ViewerProfileId:Guid`; `ViewerUserId:Guid` [PII via id]; `ArgsSnapshot:string(500)?` **[PII-scrub]**; `WasSuccessful:bool`; `CreatedAt` (index `(BroadcasterId,ViewerUserId)`) |

**As-built column deltas and extra entities.** The key widening (`Guid` ids, `Guid` `BroadcasterId`) is done. Where the code differs from the table above:

- **`Command` (G.2)** adds `PresetKey string?` (the fun-command preset the row came from; `POST commands/{commandName}/reset-to-preset` restores it).
- **`ChannelBuiltinCommand` (G.2a)** adds the platform-source columns `PlatformSourceDefinitionId`, `PlatformSourceVersion`, `PlatformSourceHash`, `PlatformSourceSyncedAt`. `OverridesJson` is a plain `string?` blob, not a typed POCO — its shape is in §11.
- **`CommandCooldownState` (G.3)** has an entity, a configuration and a `DbSet`, but nothing reads or writes it: cooldowns live in the in-memory `CooldownManager` (§3.11).
- **`Pipeline` (H.1)** adds `ParameterNamesJson`, the `Triggers` collection (`PipelineTrigger`) and the platform-source columns; `TriggerKind` defaults to `manual` and `MaxStepCount` to 50.
- **`PipelineStep` (H.2)** adds `BlockKind`, `BlockConfigJson` and `ContinueOnError`; `ConfigJson` is a JSON `string`.
- **`PipelineStepCondition` (H.3)** adds `ParentConditionId` and `GroupOp` (the condition tree). The as-built `ConditionType` values are `user_role`, `random`, `comparison` (§6.2).
- **`PipelineExecution` (H.4)** has a nullable `PipelineId`; `StepLogsJson` is a `string`.
- **`Timer` (I.1)** adds `FireOnce` and the platform-source columns. **`EventResponse` (I.2)** adds `SpeakWithTts`, `FollowsPlatformDefault` and the platform-source columns.
- **`CommandUsage` (M.5)** has an entity and a `DbSet`, is read by the analytics services, and has **no writer**; the command's `UseCount` / `LastUsedAt` are folded by `CommandUseCountHandler` from `CommandExecutedEvent` instead.
- **Entities not in the table:** `ChatTrigger` (pattern triggers: `Pattern`, `MatchType` `contains|exact|starts_with|regex`, `CaseSensitive`, `Response` or `PipelineId`, `CooldownSeconds`, `MinPermissionLevel`); `VoiceTrigger` and `VoiceTranscriptSegment` (spoken-word triggers); `PipelineTrigger` and `PipelineRunState` (`pipeline-tree-and-editor.md`); `ScheduledPipelineTask` (§10); `PlatformBuiltinReplyDefault` (`BuiltinKey`, `Slot`, `Template`) and `PlatformEventResponseDefault` (`EventType`, `IsEnabled`, `Message`, `SpeakWithTts`) — the platform-admin defaults behind §11 and §3.8.

### 2. Domain events

**As-built:** only `CommandExecutedEvent` (`Succeeded = false` on a failed run) exists (in `Domain/Commands/Events/`, plus `VoiceTriggerFiredEvent`). `BeforeCommandExecutedEvent`, `AfterCommandExecutedEvent` and every net-new event below are **unbuilt**; the engine records runs in `PipelineExecution` rows instead. The rest of this section is the design intent.

In `NomNomzBot.Domain/Events/`, inheriting the canonical **`DomainEventBase`** (platform-conventions §2.0 — supplies
`Guid EventId`, `DateTimeOffset OccurredAt`, `Guid BroadcasterId`; events add only payload fields, never redeclaring the base members). **Existing events to KEEP** (already correct shape — reuse, do
not recreate): `BeforeCommandExecutedEvent`, `AfterCommandExecutedEvent`, `CommandExecutedEvent` (a failed run is the same event with `Succeeded = false`).

**Net-new events to add** (one responsibility each; all `sealed`, init-only):

| Event | Payload (fields : types) | Emitted when |
|---|---|---|
| `PipelineExecutionStartedEvent : DomainEventBase` | `ExecutionId:string`, `PipelineId:Guid`, `TriggerKind:string`, `TriggeredByUserId:Guid?` | engine accepts a run past admission/concurrency gates |
| `PipelineExecutionCompletedEvent : DomainEventBase` | `ExecutionId:string`, `PipelineId:Guid`, `Outcome:PipelineOutcome`, `Duration:TimeSpan`, `StepsExecuted:int`, `StepsSkipped:int`, `HostCallCount:int` | run reaches a terminal outcome (success/failed/timeout/denied/stopped) |
| `PipelineStepFailedEvent : DomainEventBase` | `ExecutionId:string`, `PipelineId:Guid`, `StepId:Guid`, `Order:int`, `ActionType:string`, `Reason:string` | a step throws or returns failure under fail-closed semantics |
| `PipelineExecutionDeniedEvent : DomainEventBase` | `PipelineId:Guid`, `TriggeredByUserId:Guid?`, `DenyReason:string` (`concurrency`\|`rate_limit`\|`host_call_budget`\|`step_cap`\|`disabled`\|`unknown_action`\|`unknown_condition`) | run rejected pre/at execution (fail-closed audit) |
| `CommandCooldownBlockedEvent : DomainEventBase` | `CommandId:Guid`, `CommandName:string`, `UserId:Guid`, `RemainingSeconds:int`, `Scope:string` (`global`\|`per_user`) | invocation suppressed by an active cooldown |
| `TimerFiredEvent : DomainEventBase` | `TimerId:Guid`, `Name:string`, `MessageIndex:int`, `FiredPipeline:bool` | a timer tick passes its activity gate and dispatches |
| `BuiltinCommandToggledEvent : DomainEventBase` | `BuiltinKey:string`, `IsEnabled:bool`, `ChangedByUserId:Guid?` | a built-in is enabled/disabled or overridden |
| `EventResponseTriggeredEvent : DomainEventBase` | `EventResponseId:Guid`, `EventType:string`, `ResponseType:string`, `DispatchedPipelineId:Guid?` | an inbound platform event matches an enabled `EventResponse` |

### 3. Service interfaces

All in `NomNomzBot.Application` (interfaces in `Services/` or `Common/Interfaces/`; impls in
`NomNomzBot.Infrastructure/Services/...` unless noted). **As-built:** the command/pipeline/timer/event-response services take `string broadcasterId` (parsed to a `Guid` inside; a bad id fails `VALIDATION_FAILED`), and each subsection gives the shipped signatures. `Guid broadcasterId` is the design intent. Repositories via
`IUnitOfWork` + `IApplicationDbContext`; never raw `DbContext` in controllers.

#### 3.1 `ICommandService` (as-built — `Application/Commands/Services/ICommandService.cs`)

Management CRUD for authored commands, keyed by command **name**. Runtime resolution is not on this interface: the chat handler resolves triggers from the in-memory `ChannelRegistry` cache (§3.2).

```csharp
Task<Result<CommandDto>> CreateAsync(string broadcasterId, CreateCommandDto request, CancellationToken ct = default);
Task<Result<CommandDto>> UpdateAsync(string broadcasterId, string commandName, UpdateCommandDto request, CancellationToken ct = default);
Task<Result>             DeleteAsync(string broadcasterId, string commandName, string? actorId = null, CancellationToken ct = default);
Task<Result<CommandDto>> GetAsync(string broadcasterId, string commandName, CancellationToken ct = default);
Task<Result<PagedList<CommandListItem>>> ListAsync(string broadcasterId, PaginationParams pagination, CancellationToken ct = default);
Task<Result<string>>     ExecuteAsync(string broadcasterId, string commandName, string userId, string? input = null, CancellationToken ct = default);
```
- `CreateAsync` — normalizes and validates the name and prefix, validates template responses and template helpers, enforces name uniqueness on `NameNormalized`, checks the `custom_commands` quota and the response-variation quota through the limit registry, and validates the pipeline binding, then persists the `Command` and invalidates the channel's registry cache.
- `UpdateAsync` — partial update; re-validates a rename, the templates and the quotas; invalidates the registry cache.
- `DeleteAsync` — writes an audit `Record` (`command_deleted`, actor = `actorId`, else the broadcaster) **before** the soft delete, then invalidates the registry cache and publishes a config-changed event. It does **not** touch cooldown state (cooldowns are in-memory, §3.11). No entity holds a foreign key to `Command.Id`, so nothing else needs clearing.
- `ExecuteAsync` — runs an enabled command by name as `userId` outside chat (a `pipeline` or `code` command dispatches through its bound pipeline). Fails `NOT_FOUND` for an unknown or disabled command.

**Design intent, unbuilt:** `ListAsync`/`GetAsync` etc. over `Guid broadcasterId`, and `ResolveAsync(Guid broadcasterId, string trigger)` returning a `CommandResolution` (§4.2).

#### 3.2 Command dispatch — as-built `ChatMessageHandler` (`Infrastructure/Chat/EventHandlers/ChatMessageHandler.cs`)

`ICommandDispatcher` and `CommandDispatchRequest` / `CommandDispatchResult` do **not** exist. The single runtime entry is `ChatMessageHandler`, an `IEventHandler<ChatMessageReceivedEvent>` on the hot path for every chat message. Its order of checks:

1. Read the channel prefix (`ChannelContext.CommandPrefix`, default `!`) from the in-memory `ChannelRegistry`; resolve an authored command from the registry cache (`ResolveAuthoredCommand`, §3.2.1), else a built-in from `IBuiltinCommandCatalog`. No database hit on this path.
2. Check the caller's effective rung against the command's `MinPermissionLevel`; a refusal sends a system notice (`system/permissiondenied`).
3. Check global and per-user cooldowns through `ICooldownManager` (§3.11); a hit sends a cooldown notice.
4. Execute: a `template` command renders through `ITemplateResolver` and sends the reply; a `pipeline` or `code` command builds a `PipelineRequest` and calls `IPipelineEngine.ExecuteAsync`; a built-in calls `IBuiltinCommand.ExecuteAsync` and sends the reply through `IBuiltinResponseComposer` (§11).
5. Set the cooldown and publish `CommandExecutedEvent` (with `Succeeded` true or false). `CommandUseCountHandler` folds a success into `Command.UseCount` / `LastUsedAt`.

The same handler also fires chat triggers (`ChatTrigger`), sound triggers, passive clip links and poll votes for a message. **Design intent, unbuilt:** the `ICommandDispatcher.DispatchAsync` contract with a typed result, the `CommandCooldownBlockedEvent`, and `CommandUsage` appends.

##### 3.2.1 Prefix + match resolution (how an inbound message becomes a command hit)

**As-built:** implemented in `ChatMessageHandler.ResolveAuthoredCommand` over the `ChannelRegistry` cache. `PrefixMode` (`Default`/`Custom`/`None`) and `MatchMode` (`StartsWith`/`Exact`/`Contains`/`Regex`) both work. The prefix comes from `Channel.CommandPrefix`. A `Regex` pattern is compiled once per cache load as a plain `Regex` (`IgnoreCase`, 100 ms match timeout) — not `NonBacktracking` (§6.4); an invalid pattern is skipped with a warning. The reserved data-rights precedence in step 3 is not re-verified here.

Both authored `Commands` and built-ins carry the per-command trigger model from the locked schema (`Commands.PrefixMode`,
`CustomPrefix`, `MatchMode`; built-ins default `PrefixMode=Default`, `MatchMode=StartsWith`). The dispatcher resolves a hit
per message as follows — the channel's `Channels.DefaultCommandPrefix` (default `!`) is loaded once per dispatch:

1. **Effective prefix** for a candidate command:
   - `PrefixMode=Default` → the channel `DefaultCommandPrefix`.
   - `PrefixMode=Custom` → `CustomPrefix` (the per-command override, e.g. `?`, `+`).
   - `PrefixMode=None` → no prefix (empty string).
2. **Match** the raw message against `<effective-prefix><Name>` per `MatchMode`:
   - `StartsWith` (default) — message **starts with** `<effective-prefix><trigger>` followed by end-of-string or whitespace (the rest is the args string); the classic `!command args` form.
   - `Exact` — the **whole message** equals `<effective-prefix><trigger>` (no args; e.g. a no-prefix `Exact` keyword command).
   - `Contains` — `<effective-prefix><trigger>` appears **anywhere** in the message as a whitespace-delimited keyword (keyword-trigger / auto-response style); first such match wins.
   - `Regex` — the **message** matches the command's `MatchPattern` via `IRegexMatcher.IsMatch` (§6.4) — `RegexOptions.NonBacktracking`, time-bounded, no prefix is prepended (the author's pattern is authoritative). First such match wins.
3. **Ordering / precedence** — **reserved data-subject-rights commands** (`!forgetme` / `!gdpr …`, `gdpr-crypto.md` §9) resolve **first of all**, ahead of authored `Commands` and built-ins, and are **un-shadowable / un-disable-able** (the GDPR rights floor is always-on, per opt-in/default-deny — a streamer cannot register a command that masks them). Then authored `Commands` resolve before built-ins (`ICommandService.ResolveAsync` then `IBuiltinCommandService`); `StartsWith`/`Exact` prefix-anchored matches take precedence over `Contains` keyword matches; among equal modes, the longest `<effective-prefix><trigger>` wins (so `!foo` beats `!f`). Name/alias matching stays case-insensitive (`NameNormalized`).
4. No match under any candidate ⇒ `Matched=false` (not an error).

`{{command.prefix}}` renders the firing command's effective prefix (step 1); `{{bot.prefix}}` always renders the channel
`DefaultCommandPrefix`. **`Regex` is a first-class `MatchMode`**, made ReDoS-safe by .NET's own `NonBacktracking` engine —
**no Wasmtime/Jint sandbox is involved** (see §6.4); `MatchMode`'s shipped enum is `StartsWith`\|`Exact`\|`Contains`\|`Regex`.

#### 3.3 `IPipelineEngine` (as-built — `Application/Abstractions/Pipeline/IPipelineEngine.cs`)

Executes a normalized pipeline. Implemented by `PipelineEngine` (`Infrastructure/Platform/Pipeline/PipelineEngine.cs`), registered scoped.

```csharp
Task<PipelineExecutionResult> ExecuteAsync(PipelineRequest request, CancellationToken ct = default);
Task                          CancelAllForChannelAsync(Guid broadcasterId);
int                           GetActiveCountForChannel(Guid broadcasterId);
Task<Result<string?>>         RunInlineSubPipelineAsync(PipelineExecutionContext callerCtx, Guid targetPipelineId,
                                  IReadOnlyList<string>? args, IReadOnlyDictionary<string, string>? namedArgs = null, CancellationToken ct = default);
Task<PipelineExecutionResult> ResumeAsync(Guid runStateId, CancellationToken ct = default);
Task<int>                     ResumeSuspendedRunsForEventAsync(Guid broadcasterId, string eventName,
                                  IReadOnlyDictionary<string, string> eventData, CancellationToken ct = default);
Task<int>                     ResumeTimedOutWaitsAsync(CancellationToken ct = default);
```
- `ExecuteAsync` — loads the pipeline, seeds variables and runs the step tree **fail-closed**: an unknown `ActionType` or `ConditionType` aborts the run; an action exception or a failed result stops it (`Failed`); a step that opted in with `ContinueOnError` survives a failed result, and a `try` block catches a failure inside its body. Enforces the global and per-channel concurrency gates, the total-action, iteration, recursion-depth and runtime caps, and persists one `PipelineExecution` row with bounded step logs. The tree walk (block kinds, `if`/`switch`/`loop`/`random_branch`/`try`/`detached_step`, suspend and resume) is owned by `pipeline-control-flow.md` and `pipeline-tree-and-editor.md`.
- The three resume methods back `wait_for_event` (`pipeline-tree-and-editor.md` §2.3): `ResumeAsync` continues one persisted run, `ResumeSuspendedRunsForEventAsync` wakes every run parked on an equal event name (`EventResponseExecutor` calls it), `ResumeTimedOutWaitsAsync` is driven by `WaitForEventTimeoutSweepWorker`.
- `CancelAllForChannelAsync` — cancels every active run for the tenant (stream-offline path), best-effort, and cancels suspended waits.

`PipelineRequest` (same file) — `BroadcasterId:Guid`; `PipelineId:Guid?`; `PipelineJson:string` (inline JSON, default `"{}"`; used when no `PipelineId`); `TriggeredByUserId:string`; `TriggeredByDisplayName:string`; `MessageId:string?`; `RedemptionId:string?`; `RewardId:string?`; `ChannelEventId:string?`; `RawMessage:string`; `InitialVariables:Dictionary<string,string>`. There is no `TriggerKind`, `Args`, `TaintedVariables`, `EventType` or `JournalEventId` field.

`PipelineExecutionResult` — `ExecutionId:string`; `Outcome:PipelineOutcome`; `Duration:TimeSpan`; `StepsExecuted:int`; `StepsSkipped:int`; `Total:int`; `ErrorMessage:string?`; `StepLogs:IReadOnlyList<StepExecutionLog>`; plus the suspend fields `SuspendedAtStepId`, `SuspendCursorJson`, `SuspendedRunStateId`, `SuspendWaitEventName`, `SuspendWaitTimeoutSeconds`. There is no `HostCallCount`.

`PipelineOutcome` — `Completed`, `Stopped`, `Failed`, `PartiallyFailed`, `TimedOut`, `Cancelled`, `AbortedBudget`, `Suspended`. (There is no `Denied`.)

**Design intent, unbuilt.** The non-user trigger contract below (a `WebhookSystemActor.UserId = Guid.Empty` sentinel) has no constant or engine branch in the tree.

> **Non-user (system-actor) triggers — binding contract.** Not every trigger has a Twitch user: a `TriggerKind=webhook`
> run (owner `webhooks.md` §3.2.2) and a `TriggerKind=manual`/system run (both shipped enum values, H.1) have **no**
> `Users` row, and the same contract binds every system-actor trigger kind. The reserved
> sentinel **`WebhookSystemActor.UserId = Guid.Empty`** is passed as `TriggeredByUserId` for these; `TriggeredByDisplayName`
> carries the wire-source label (e.g. the provider name). The engine treats `TriggeredByUserId == Guid.Empty` as a
> **system trigger**: it is **never** dereferenced as a `Users` FK and **skips per-user permission/cooldown gates**
> (there is no user to gate), while **global + per-channel concurrency admission still applies**. Define the constant
> once (`NomNomzBot.Domain.Constants.WebhookSystemActor`); both this engine and the webhook dispatcher use it.
#### 3.4 `IPipelineService` (as-built — `Application/Commands/Services/IPipelineService.cs`)

Management CRUD for the normalized pipeline model. `string broadcasterId`; `Guid id`.

```csharp
Task<Result<PagedList<PipelineListItemDto>>> ListAsync(string broadcasterId, PaginationParams pagination, CancellationToken ct = default);
Task<Result<PipelineDto>>                    GetAsync(string broadcasterId, Guid id, CancellationToken ct = default);
Task<Result<PipelineDto>>                    CreateAsync(string broadcasterId, CreatePipelineDto request, CancellationToken ct = default);
Task<Result<PipelineDto>>                    UpdateAsync(string broadcasterId, Guid id, UpdatePipelineDto request, CancellationToken ct = default);
Task<Result>                                 DeleteAsync(string broadcasterId, Guid id, CancellationToken ct = default);
Task<Result<PipelineBlastRadiusDto>>         GetBlastRadiusAsync(string broadcasterId, Guid id, CancellationToken ct = default);
```
- `Create/UpdateAsync` — accept the editor graph (`graph` JSON), validate through `ICommandConfigValidator`, normalize into `Pipeline` + `PipelineStep` + `PipelineStepCondition` rows, refresh `GraphJsonCache`, publish a config-changed event and invalidate the bound caches.
- `GetBlastRadiusAsync` — the **counted** dependents of a pipeline right now: the commands, chat triggers, timers and event responses whose `PipelineId` points at it (`PipelineBlastRadiusDto`: a count and the names for each, plus `TotalReferences`). The dashboard calls it and shows the result before a delete (`GET pipelines/{id}/blast-radius`).
- `DeleteAsync` — a **soft** delete that does **not** fail when the pipeline is in use. Because a soft delete never fires the database's `ON DELETE SET NULL`, it first clears `PipelineId` on every referencing `Command`, `ChatTrigger`, `Timer` and `EventResponse` explicitly, so the blast radius the preview promised is the blast radius that happens; then it removes the pipeline, publishes a config-changed event and invalidates the caches. (The design's `pipeline_in_use` rejection was not built.)
- There is no `ValidateAsync` on the service: the editor's dry validation is `POST pipelines/validate` → `ICommandConfigValidator.ValidatePipelineAsync` (§3.6), and a dry run of a saved pipeline is `POST pipelines/{id}/test-run` (`IPipelineTestRunService`).

#### 3.5 `IPipelineCompiler` — unbuilt

No `IPipelineCompiler`, `CompiledPipeline`, `CompiledStep` or `CompiledCondition` exist. `PipelineEngine` loads the persisted `PipelineStep` rows (or, for a flat command pipeline, the cached graph JSON that `ChannelRegistry` builds through `PipelineGraphBuilder`) and resolves each action and condition from the DI-scanned `IEnumerable<ICommandAction>` / `IEnumerable<ICommandCondition>` at run time. Hot reload comes from `IChannelRegistry` cache invalidation on save, not a compiler cache.

#### 3.6 `ICommandConfigValidator` (as-built — `Application/Abstractions/Pipeline/ICommandConfigValidator.cs`)

Save-time, fail-closed validator; the capability-broker invariant lives here. Implemented by `CommandConfigValidator` (`Infrastructure/Platform/Pipeline/`), registered scoped.

```csharp
Task<Result<PipelineValidationResult>> ValidatePipelineAsync(PipelineGraphInput graph, CancellationToken ct = default);
Result<PipelineValidationResult>       ValidateAction(ActionDefinition action);
ActionDefinition                       NormalizeResourceIdFields(ActionDefinition action);
```
`PipelineValidationResult` carries `IsValid`, `ErrorCode`, `ErrorMessage`. `PipelineGraphInput(IReadOnlyList<PipelineStepInput> Steps)`, `PipelineStepInput(ActionType, Config, ConditionType?, ConditionParams?, IsEnabled)`.

- Rejects with `MISSING_ACTION_TYPE`, `UNKNOWN_ACTION_TYPE` (checked against the DI-scanned actions), `STEP_COUNT_EXCEEDED` (more than 100 steps), `BANNED_CONFIG_KEY` (a config key named `url`, `secret`, `webhook_url`, `api_key`, `token`, `password`, `credential`, `authorization` or `bearer`), `URL_IN_CONFIG` (a value that looks like a URL or credential), `UNKNOWN_TEMPLATE_HELPER` (a field the action marks templated names a helper the pipeline registry does not know) and `INVALID_RESOURCE_ID` (a resource-picker field that is neither a ULID nor a Guid).
- `NormalizeResourceIdFields` rewrites a picker's ULID wire form to the owned `Guid` before persist.

**Unbuilt (design intent):** `ValidateCommand` (trigger validation: `PrefixMode`/`CustomPrefix` consistency, `MatchPattern` required and length-capped for `Regex`, `invalid_custom_prefix`, `invalid_match_pattern`, `unsupported_regex_construct`) — the trigger fields are stored as sent and an invalid regex is only skipped, with a warning, when the registry loads; and the **tainted-payload guard** for webhook-triggered pipelines (`tainted_payload_in_sensitive_param`) — no `TaintedVariables` bag exists. There is no architecture test for the no-tenant/credential/url-config invariant; the validator enforces it at save.

**Design-intent text (unbuilt parts only, kept for the build-or-cut call):**

- **Tainted-payload guard (webhook triggers — `webhooks.md` §7.1).** When validating a pipeline whose `TriggerKind=webhook`, `ValidatePipeline` fails closed (`tainted_payload_in_sensitive_param`) if any security-sensitive action parameter binds a `{{payload.*}}` token: `ban`/`timeout` `UserRef`, `shoutout` `TargetChannel`, `http_request` `Fqdn`/`Path`/`Method`, `send_webhook` `OutboundWebhookEndpointId`. `payload.*` is attacker-authored; it may feed display sinks but never the target of a moderation/egress action.
- **Command trigger validation.** `PrefixMode=Custom` requires a non-empty `CustomPrefix` (≤8 chars); `PrefixMode∈{Default,None}` requires `CustomPrefix` null/empty. `MatchMode` must be one of `StartsWith`/`Exact`/`Contains`/`Regex`; for `Regex`, `MatchPattern` is required (non-empty, ≤200 chars) and must compile; for any other mode it must be null/empty.

#### 3.7 `ITimerManagementService` + `TimerService` (as-built)

Timers are split in two. **CRUD** is `ITimerManagementService` (`Application/Commands/Services/ITimerManagementService.cs`, scoped, convention-registered); **scheduling** is `TimerService` (`Infrastructure/Commands/Jobs/TimerService.cs`), a `BackgroundService` — there is no `ITimerService` and no `FireDueAsync`.

```csharp
Task<Result<PagedList<TimerListItem>>> ListAsync(string broadcasterId, PaginationParams pagination, CancellationToken ct = default);
Task<Result<TimerDto>>                 GetAsync(string broadcasterId, Guid id, CancellationToken ct = default);
Task<Result<TimerDto>>                 CreateAsync(string broadcasterId, CreateTimerDto request, CancellationToken ct = default);
Task<Result<TimerDto>>                 UpdateAsync(string broadcasterId, Guid id, UpdateTimerDto request, CancellationToken ct = default);
Task<Result>                           DeleteAsync(string broadcasterId, Guid id, CancellationToken ct = default);
Task<Result<TimerDto>>                 ToggleAsync(string broadcasterId, Guid id, CancellationToken ct = default);
```
- `TimerService` ticks every 30 seconds under an `IRunOnceGuard` lease (so two instances do not double-fire). For each enabled due timer — `IntervalMinutes` elapsed **and** enough new chat messages since its last fire (`MinChatActivity`, tracked in memory per timer) — it sends `Messages[NextMessageIndex]` (rendered through `ITemplateResolver`) or, when `PipelineId` is set, dispatches that pipeline with the message as `{timer.message}`. It advances `NextMessageIndex` (rotating), sets `LastFiredAt`, and persists both. `FireOnce` timers disable after their first fire.
- `TimerFiredEvent` does not exist (§2).

#### 3.8 `IEventResponseService` (as-built — `Application/Commands/Services/IEventResponseService.cs`)

CRUD for per-event reactions (I.2). `string broadcasterId`.

```csharp
Task<Result<PagedList<EventResponseListItem>>> ListAsync(string broadcasterId, PaginationParams pagination, CancellationToken ct = default);
Task<Result<EventResponseDto>>                 GetByEventTypeAsync(string broadcasterId, string eventType, CancellationToken ct = default);
Task<Result<EventResponseDto>>                 UpsertAsync(string broadcasterId, string eventType, UpdateEventResponseDto request, CancellationToken ct = default);
Task<Result>                                   ResetToDefaultAsync(string broadcasterId, string eventType, CancellationToken ct = default);
```
- `UpsertAsync` — when `ResponseType="pipeline"` requires a valid `PipelineId` (else `Result.Failure`); validates `MetadataJson` shape. Creates-or-updates one row per `(BroadcasterId, EventType)`.
- `ResetToDefaultAsync` — resets one row's fields back to its seeded default (disabled, `chat_message`, no message/pipeline/metadata) **in place**. Never removes the row — see the settled model below. Backend route: `POST .../event-responses/{eventType}/reset` (204).
- **Runtime trigger is `IEventResponseExecutor`** (`Application/Commands/Services/IEventResponseExecutor.cs`), not a `TriggerAsync` on this service: `ExecuteAsync(broadcasterId, eventTypeKey, userId, userDisplayName, variables)` looks up the enabled response for the inbound event and runs it (chat message, overlay and/or bound pipeline, plus TTS when `SpeakWithTts`), and also wakes pipelines parked on `wait_for_event` (§3.3). `ReplayAsync(...)` re-runs the **full** response — chat, TTS and overlay, including gift-bomb chains — and returns an `EventResponseOutcome`. `EventResponseTriggeredEvent` does not exist.

**Settled model (S-EVENTRESPONSE-NO-CREATE, 2026-08-28) — a seeded catalogue, not a user-authored list.**
An `EventResponse` row is a **fixed, seeded catalogue entry**, one per known platform event type
(`EventResponsePresetCatalog`), never user-created and never user-deletable:
- `EventResponseDefaultsSeeder` seeds one disabled row per catalog event type for every channel (full-startup
  `ISeeder` pass + a scoped call on onboarding), so a channel's row count always equals the catalog size.
- The dashboard's only operations on a row are **toggle enabled/disabled**, **edit** (response type, message,
  pipeline binding, overlay/widget target), and **reset to default** — there is no create affordance and no
  destructive delete. "Reset" is an honest label: it resets the row's fields in place and the row remains
  present and enumerable; it is never a removal.
- `EventResponse` carries **no `[CountedResource]`** and `event_responses` has **no entry** in
  `LimitedResourceRegistry` — a per-channel cap on a resource the operator can never create more of than the
  catalog's fixed size would be decorative, unenforceable state (the truthful-data house rule).

**Tone-aware defaults (settled 2026-09-30).** A row that follows the platform default speaks in the channel's
personality tone (`Channel.Personality`, five tones, Informative the default). A row with its own text never
changes when the tone changes.
- **Precedence** for a row with `FollowsPlatformDefault = true`, the same order as built-in replies (§11): the
  platform admin's text (`PlatformEventResponseDefault.Message` when not null), then one random line from
  `EventResponseToneCatalog` for `(eventType, tone)` with an Informative fallback, then nothing.
- **`EventResponseToneCatalog`** (`Application/Commands/Services/`, beside `EventResponsePresetCatalog`) is
  code-defined content in the `ToneTemplateCatalog` shape: for each event type that ships ON (the nine
  `PlatformEventResponseDefaultsSeeder.EnabledMessages` keys), all five tones with 1–4 lines each. Every line
  of an event uses only the placeholders of that event's Informative lines — a test enforces it, so a tone
  never breaks `{user}`/`{count}`/`{also_said}`. Lines are English chat content, like the built-in catalogue.
- **`PlatformEventResponseDefault.Message` null means "no admin text — use the tone catalogue".** The seeder no
  longer writes `Message`, and on every start it nulls a row whose `Message` still equals the legacy seeded
  line, so untouched platform rows become tone-aware. An admin edit sets `Message` and then wins for every
  tone; the admin's restore sets it back to null.
- **Truthful dashboard.** `EventResponseDto` gains `IReadOnlyList<string> ToneLines`: for a following row, the
  lines the bot picks from (the admin text alone when set, else the catalogue lines for the channel's tone);
  empty for a row with its own text. A following row's `Message` is the first of those lines. The editor says
  the bot picks one of these lines in the channel's tone and lists them. The first edit of a following row
  (`AdoptPlatformDefaultAsync`) copies that first line into `Message`.
- **Consequence shown before saving.** Changing the personality tone names how many event responses follow the
  default (they change voice) and how many keep their own text (unchanged).
- Rejected: generating lines with an LLM at send time — bursts (raids, gift bombs) add latency and cost, the
  streamer cannot preview it, and a model's joke about a viewer's name is a moderation risk.

#### 3.9 `IBuiltinCommandService` (as-built — `Application/Commands/Services/IBuiltinCommandService.cs`)

Owns per-channel enable/disable and overrides of the code-defined built-ins (G.2a). Built-ins are catalogue-defined, never per-channel-seeded rows, so a fresh channel always lists them (this closed the "commands show 0 / seeding skipped" issue).

```csharp
Task<Result<IReadOnlyList<BuiltinCommandDto>>> ListAsync(string broadcasterId, CancellationToken ct = default);
Task<Result<BuiltinCommandDto>>                GetAsync(string broadcasterId, string builtinKey, CancellationToken ct = default);
Task<Result>                                   SetEnabledAsync(string broadcasterId, string builtinKey, bool enabled, CancellationToken ct = default);
Task<Result>                                   SetSpeakWithTtsAsync(string broadcasterId, string builtinKey, bool enabled, CancellationToken ct = default);
Task<Result<BuiltinCommandDto>>                UpdateSettingsAsync(string broadcasterId, string builtinKey, BuiltinSettingsUpdate update, CancellationToken ct = default);
Task<Result<BuiltinCommandDto>>                ResetAsync(string broadcasterId, string builtinKey, CancellationToken ct = default);

sealed record BuiltinSettingsUpdate(int? CooldownSeconds, string? MinPermissionLevel);   // MinPermissionLevel is a rung name
sealed record BuiltinCommandDto(string BuiltinKey, string Name, bool IsEnabled, int DefaultCooldownSeconds,
    string DefaultMinPermissionLevel, string ReplyGroup, bool SpeakWithTts, bool IsReserved,
    int? CooldownSecondsOverride, string? MinPermissionLevelOverride, int ReplyOverrideCount);
```
- `SetEnabledAsync` upserts the `ChannelBuiltinCommand` toggle row (an absent row means enabled with the catalogue defaults). `SetSpeakWithTtsAsync` and `UpdateSettingsAsync` write into the row's `OverridesJson` blob, merged so setting one field never drops another (§11). `ResetAsync` clears the cooldown and permission overrides back to the catalogue defaults.
- There is no `ResolveAsync`, no `BuiltinResolution` and no `BuiltinCommandToggledEvent`; the chat handler reads the merged state from the channel registry cache. Reply texts are edited through `IBuiltinReplyService` (§11).

#### 3.10 `IBuiltinCommandCatalog` + `IBuiltinCommand` (as-built — `Application/Commands/Builtin/`)

Static registry of code-defined built-ins (`followage`, `uptime`, `shoutout`, `stats`, …). One class per built-in
(`Infrastructure/Commands/Builtins/`); no DB seed rows.

**`stats` (alias `profile`) built-in** (`StatsBuiltin`, `BuiltinKey="stats"`, owned by `per-viewer-data.md`) — renders the
caller's (or `@target`'s) headline stats (messages, watch-time, points + rank, streak, first-seen) by composing
`IViewerAnalyticsService.GetProfileAsync` + `ICurrencyAccountService` + `IEconomyLeaderboardService` (no new projection —
parity with the legacy `Stats` command). Its output text is customizable per slot through the reply catalogue (§11), like
every other built-in.

```csharp
// Application/Commands/Builtin/IBuiltinCommand.cs
public interface IBuiltinCommand
{
    string BuiltinKey { get; }                       // e.g. "followage"
    int DefaultCooldownSeconds { get; }
    int DefaultMinPermissionLevel { get; }           // the catalogue default; DTOs expose the rung name
    bool IsReserved => false;                        // reserved data-rights built-ins cannot be overridden (§11)
    Task<Result<string>> ExecuteAsync(BuiltinCommandContext context, CancellationToken ct = default);
}

public interface IBuiltinCommandCatalog
{
    IReadOnlyCollection<IBuiltinCommand> GetAll();
    IBuiltinCommand? Get(string builtinKey);
}

// BuiltinCommandContext (class): BroadcasterId (Guid), TriggeringUserId (string), TriggeringUserDisplayName, TriggeringUserLogin,
// MessageId, RoleLevel (int), Args (string), ReplyParentMessageBody?, ReplyParentUserName?, Personality (tone), SpeakWithTts, CancellationToken.
```
Each built-in is a class registered scoped in `DependencyInjection` (one `AddScoped<IBuiltinCommand, …>` line each). The design's `ChannelSnapshot` / `StreamSnapshot` / `ITemplateEngine` context members were not built; a built-in reads what it needs from injected services and composes its reply through `IBuiltinResponseComposer` (§11).

#### 3.11 `ICooldownManager` (as-built — `Application/Abstractions/RateLimiting/ICooldownManager.cs`)

Synchronous and **in-memory**: the singleton `CooldownManager(TimeProvider)` keeps cooldown timestamps in process memory, keyed by channel id string and command name. Cooldowns therefore do not survive a restart and are not shared across instances.

```csharp
bool      IsOnCooldown(string channelId, string commandName, bool isExemptFromCooldown, string? userId = null);
TimeSpan? GetRemainingCooldown(string channelId, string commandName, string? userId = null);
void      SetCooldown(string channelId, string commandName, TimeSpan duration, string? userId = null);
void      ClearCooldown(string channelId, string commandName, string? userId = null);
void      ClearAllCooldowns(string channelId);
```
The `CommandCooldownState` table (G.3) is **unused** — nothing reads or writes it. **Design intent, unbuilt:** an async `Guid commandId` interface written through to that table, and a Redis-backed variant for multi-node.

#### 3.12 Registries — unbuilt

`ICommandActionRegistry` and `IConditionEvaluatorRegistry` do not exist. Actions and conditions are multi-bound in DI by an assembly scan (`AddImplementationsOf<ICommandAction>` and `AddImplementationsOf<ICommandCondition>`, transient) and consumed as `IEnumerable<ICommandAction>` / `IEnumerable<ICommandCondition>` by `PipelineEngine`, `CommandConfigValidator` and `PipelinesController`. Dropping a class in is enough to register it.

#### 3.13 `ICommandAction` / `ICommandCondition` (as-built — `Application/Abstractions/Pipeline/`)

The single consolidated contract. `ICommandAction` is self-describing for the editor.

```csharp
public interface ICommandAction
{
    string ActionType { get; }                       // snake_case registry key, matches PipelineStep.ActionType
    LocalizedText Category { get; }                  // editor grouping
    LocalizedText Description { get; }               // editor copy
    IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];   // typed fields the editor renders
    bool ResolvesOwnTemplates => false;
    Task<ActionResult> ExecuteAsync(PipelineExecutionContext ctx, ActionDefinition action);
}

public interface ICommandCondition
{
    string ConditionType { get; }                    // matches PipelineStepCondition.ConditionType
    Task<bool> EvaluateAsync(PipelineExecutionContext ctx, ConditionDefinition condition);
}
```
`IConditionEvaluator`, `CompiledCondition` and `ActionContext` (the design's names) do not exist; §4.4 has the as-built runtime types.

#### 3.13a Tier authoring-count enforcement (shared rule for §3.1 / §3.7; design intent — the tier wiring is not re-verified against the as-built services)

`ICommandService` and `ITimerManagementService` cap the **count** of author-created content per the
`TierLimit` mechanism (`monetization-billing.md` §8 — the authoritative owner; this is the consumer-side wiring). No new
infrastructure: each create/update path reads the tenant entitlement through **`IBillingTierService.GetEntitlementAsync`**
(the single tier-aware source — `IFeatureGateService` is **not** forked) and compares the relevant `LimitValue` to the
current count **before persisting**.

**`IEventResponseService` (§3.8) is deliberately NOT a participant here (S-EVENTRESPONSE-NO-CREATE):** its rows are a
fixed, seeded catalogue keyed by event type, never user-created, so an authoring-count cap on it would be decorative —
`event_responses` carries no `[CountedResource]` and no `LimitedResourceRegistry` entry.

- **Keys consumed here:** `custom_commands` (live `Command` count, §3.1 `CreateAsync`), `timers` (live `Timer` count,
  §3.7 `CreateAsync`), and `response_variations_per_trigger` (length of `Command.TemplateResponses` in §3.1, and of the
  `random_response` action's `Messages` on the reward pipeline). `LimitValue = -1` ⇒ unlimited.
- **Failure shape (never silently truncate):** when `limit != -1 && currentCount >= limit`, return
  `Result.Failure("tier_limit_reached", new { LimitKey, Limit = limit, CurrentTier = entitlement.TierKey, Current = currentCount })`
  — the upsell payload drives the dashboard's in-context upgrade prompt. `BaseController` maps `tier_limit_reached` onto the
  403 arm beside `BILLING_LIMIT`.
- **Self-host = unlimited:** for `DeploymentProfile.Mode = self_host_*`, `GetEntitlementAsync` resolves every key to `-1`,
  so this exact check runs and always passes. No self-host billing, no separate code path.
- **Grandfather on downgrade:** the cap gates **adding**, never **keeping**. Existing over-limit variations/triggers are
  not deleted and continue to fire after a tier drop; only new additions are blocked until back under the cap.
- **Meter quantity, never expressiveness:** the full template language (`{{if.*}}`, nesting, pronouns, `random_response`) is
  available to **all** tiers including free and self-host — only the *volume* of authored content is tiered.

### 4. DTOs / contracts

All `sealed record`, in `NomNomzBot.Application` (`DTOs/...` for transport, `Pipeline/`/`Contracts/` for engine).
**All `Id`/`PipelineId`/`CommandId` are `Guid`.** Request DTOs carry DataAnnotations (`.NET 10 AddValidation()`).

#### 4.1 Commands (as-built — `Application/Commands/Dtos/CommandDtos.cs`)

`MinPermissionLevel` is a rung **name** (`Everyone`, `Subscriber`, `Vip`, `Artist`, `Moderator`, `LeadModerator`, `Editor`, `Broadcaster`), never a number; the numeric `AllowedValues` ladder list of the original design is gone. `Tier`, `PrefixMode` and `MatchMode` are plain strings on the wire.
```csharp
sealed record CommandDto(Guid Id, string Name, string Tier, string MinPermissionLevel, bool IsEnabled,
    string PrefixMode, string? CustomPrefix, string MatchMode, string? MatchPattern,
    string? TemplateResponse, List<string>? TemplateResponses, Guid? PipelineId,
    int CooldownSeconds, int UserCooldownSeconds, bool CooldownPerUser, string? Description,
    List<string> Aliases, long UseCount, DateTime CreatedAt, DateTime UpdatedAt) { string? PresetKey { get; init; } }

sealed record CommandListItem(Guid Id, string Name, string Tier, string MinPermissionLevel, bool IsEnabled,
    string PrefixMode, string? CustomPrefix, string MatchMode, string? MatchPattern,
    int CooldownSeconds, int UserCooldownSeconds, bool CooldownPerUser, string? Description,
    List<string> Aliases, long UseCount, DateTime CreatedAt,
    string? TemplateResponse, List<string>? TemplateResponses, Guid? PipelineId) { string? PresetKey { get; init; } }

sealed record CreateCommandDto {
    [Required, MaxLength(100)] required string Name;
    string Tier = "template";                                   // template|pipeline|code
    [MaxLength(20)] string MinPermissionLevel = "Everyone";     // a rung name
    [MaxLength(20)] string PrefixMode = "Default";              // Default|Custom|None
    [MaxLength(8)] string? CustomPrefix;                        // meaningful when PrefixMode=Custom
    [MaxLength(20)] string MatchMode = "StartsWith";            // StartsWith|Exact|Contains|Regex
    [MaxLength(200)] string? MatchPattern;                      // meaningful when MatchMode=Regex; stored unvalidated (§3.6)
    [MaxLength(2000)] string? TemplateResponse;
    List<string>? TemplateResponses;
    Guid? PipelineId;
    [Range(0,86400)] int CooldownSeconds;
    [Range(0,86400)] int UserCooldownSeconds;
    bool CooldownPerUser;
    [MaxLength(500)] string? Description;
    List<string>? Aliases;
    bool IsEnabled = true; }
sealed record UpdateCommandDto { /* every CreateCommandDto field, nullable; adds Name and IsEnabled */ }
```

#### 4.2 Dispatch / resolution (design intent, unbuilt — no `ICommandDispatcher`, so none of these records exist; `UserPermissionLevel` here would be a rung, not a number)
```csharp
sealed record CommandDispatchRequest(Guid BroadcasterId, string Trigger, IReadOnlyList<string> Args,
    Guid UserId, string DisplayName, int UserPermissionLevel, string? MessageId, string RawMessage);
sealed record CommandDispatchResult(bool Matched, bool Executed, CommandTier? Tier, string? ResponseText,
    string? ExecutionId, string DenyReason);   // DenyReason = "" when not denied
enum CommandTier { Template, Pipeline, Code }
sealed record CommandResolution(Guid CommandId, string Name, CommandTier Tier, Guid? PipelineId,
    string? TemplateResponse, IReadOnlyList<string>? TemplateResponses, int MinPermissionLevel,
    int CooldownSeconds, int UserCooldownSeconds, bool CooldownPerUser, bool IsEnabled);
```

#### 4.3 Pipelines (as-built — `Application/Commands/Dtos/PipelineDtos.cs`)
```csharp
sealed record PipelineDto(Guid Id, string ChannelId, string Name, string? Description, bool IsEnabled, string TriggerKind,
    [property: JsonPropertyName("graph")] JsonElement? GraphJsonCache, long TriggerCount, DateTime? LastTriggeredAt,
    DateTime CreatedAt, DateTime UpdatedAt, IReadOnlyList<string>? ParameterNames);
sealed record PipelineListItemDto(Guid Id, string Name, string? Description, bool IsEnabled, long TriggerCount,
    DateTime? LastTriggeredAt, DateTime UpdatedAt, IReadOnlyList<string>? ParameterNames) { bool HasPlatformDefault { get; init; } }
sealed record CreatePipelineDto { [Required,MaxLength(200)] string Name; [MaxLength(500)] string? Description;
    bool IsEnabled = true; [MaxLength(30)] string TriggerKind = "manual"; [JsonPropertyName("graph")] object? GraphJsonCache; }
sealed record UpdatePipelineDto { [MaxLength(200)] string? Name; [MaxLength(500)] string? Description;
    bool? IsEnabled; [MaxLength(30)] string? TriggerKind; [JsonPropertyName("graph")] object? GraphJsonCache; }
sealed record PipelineBlastRadiusDto(int CommandCount, IReadOnlyList<string> CommandNames,
    int ChatTriggerCount, IReadOnlyList<string> ChatTriggerPatterns, int TimerCount, IReadOnlyList<string> TimerNames,
    int EventResponseCount, IReadOnlyList<string> EventResponseEventTypes) { int TotalReferences { get; } }

// GET pipelines/actions — the editor's palette source
sealed record PipelineCatalogueDto(IReadOnlyList<PipelineActionDescriptorDto> Actions, IReadOnlyList<PipelineConditionDescriptorDto> Conditions);
sealed record PipelineActionDescriptorDto(string Type, LocalizedText Category, LocalizedText Description, IReadOnlyList<PipelineActionFieldDto> Fields);
sealed record PipelineActionFieldDto(string Name, string Kind, bool Required, bool Repeatable, IReadOnlyList<string>? Options, LocalizedText? Description);
sealed record PipelineConditionDescriptorDto(string Type);
```
The graph is one JSON document (`graph`), not a typed `PipelineGraphDto`: its steps are `PipelineStepDefinition` (`condition`, `action`, `stop_on_match`, `continue_on_error`, plus the tree fields `id`, `parent_step_id`, `branch`, `block_kind`, `block_config`, `order`). The design's `PipelineGraphDto` / `PipelineStepDto` / `PipelineStepConditionDto` and `PipelineValidationResult(IsValid, Errors[])` were not built; the validation result is `PipelineValidationResult(IsValid, ErrorCode, ErrorMessage)` (§3.6).

#### 4.4 Engine runtime contracts (as-built — `Application/Abstractions/Pipeline/`)
```csharp
sealed class PipelineExecutionContext {                // replaces the design's ActionContext
    string ExecutionId; Guid BroadcasterId; string TriggeredByUserId; string TriggeredByDisplayName;
    string MessageId; string? RedemptionId; string? RewardId; string? ChannelEventId; string RawMessage;
    CancellationToken CancellationToken;
    Dictionary<string,string> Variables;               // the run's variable bag, case-insensitive
    int CurrentStepIndex; bool ShouldStop; bool ShouldBreakLoop; bool ShouldContinueLoop;
    int LoopDepth; int CallDepth; string? ReturnValue; List<StepExecutionLog> StepLogs; }
sealed class ActionDefinition { string Type; Dictionary<string,JsonElement>? Parameters; /* GetString / GetInt / GetBool */ }
sealed class ConditionDefinition { string Type; Dictionary<string,JsonElement>? Parameters; /* GetString */ }
sealed class ActionResult { bool Succeeded; string? Output; string? ErrorMessage; bool Suspended; string? WaitEventName; int? WaitTimeoutSeconds;
    static ActionResult Success(string? output = null); static ActionResult Failure(string error);
    static ActionResult Suspend(string? output = null); static ActionResult SuspendWaitingForEvent(string eventName, int timeoutSeconds); }
```
A deliberate stop is `ShouldStop` (set by the `stop` action), not a result flag; there is no `StopPipeline`, `VariablesSet`, `HostCallCount`, `TaintedVariables`, `EventType` or `JournalEventId`. `CompiledPipeline` / `CompiledStep` / `CompiledCondition` were not built (§3.5). Action `ConfigJson` keys are snake_case (`event_name`, `playlist_id`, `min_role`).

#### 4.5 Timers / Event responses (as-built)

```csharp
// Application/Commands/Dtos/TimerDtos.cs
sealed record TimerDto(Guid Id, string Name, List<string> Messages, int IntervalMinutes, int MinChatActivity,
    bool IsEnabled, bool FireOnce, Guid? PipelineId, DateTime? LastFiredAt, int NextMessageIndex, DateTime CreatedAt, DateTime UpdatedAt);
sealed record TimerListItem(Guid Id, string Name, int IntervalMinutes, bool IsEnabled, bool FireOnce,
    DateTime? LastFiredAt, int MessageCount, DateTime CreatedAt) { bool HasPlatformDefault { get; init; } }
sealed record CreateTimerDto { [Required,MaxLength(100)] required string Name; required List<string> Messages;
    Guid? PipelineId; [Range(1,1440)] int IntervalMinutes = 30; [Range(0,10000)] int MinChatActivity; bool IsEnabled = true; bool FireOnce; }
sealed record UpdateTimerDto { /* every field nullable */ }

// Application/Commands/Dtos/EventResponseDtos.cs
sealed record EventResponseDto(Guid Id, string EventType, bool IsEnabled, string ResponseType, string? Message, Guid? PipelineId,
    Dictionary<string,string> Metadata, DateTime CreatedAt, DateTime UpdatedAt, bool FollowsPlatformDefault, bool SpeakWithTts);
sealed record EventResponseListItem(Guid Id, string EventType, bool IsEnabled, string ResponseType, DateTime UpdatedAt, bool FollowsPlatformDefault);
sealed record EventResponsePresetDto(string EventType, LocalizedText DefaultTemplate, IReadOnlyList<string> Variables);   // GET event-responses/catalog
sealed record UpdateEventResponseDto { bool? IsEnabled; [RegularExpression("^(chat_message|overlay|pipeline|none)$")] string? ResponseType;
    [MaxLength(2000)] string? Message; Guid? PipelineId; Dictionary<string,string>? Metadata; bool? SpeakWithTts; }
```
The built-in command DTOs are `BuiltinCommandDto` / `BuiltinSettingsUpdate` (§3.9) and `BuiltinReplyGroupDto` / `BuiltinReplyDto` / `BuiltinReplyVariableDto` (§11). The design's typed `BuiltinCommandOverrides` POCO, `BuiltinCommandOverridesDto`, `BuiltinResolution`, `ChannelSnapshot`, `StreamSnapshot` and the dispatcher-seeded `BuiltinCommandContext` were never built and are removed from this spec; the persisted blob shape is in §11.

### 5. Controller endpoints

All controllers extend `BaseController`, `[ApiVersion("1.0")]`, `[Authorize]`, return `StatusResponseDto<T>` /
`PaginatedResponse<T>` via `ResultResponse(...)`/`GetPaginatedResponse(...)`. Tenant `{channelId}` is `Guid` and **must be
verified owned by the authenticated principal** (IDOR must-fix #1 — `ICurrentTenantService`/`IChannelAccessService`);
mismatch ⇒ 403.

**Role gate.** Gate-1 = `[Authorize]` + tenant resolution (pure entry — any authenticated caller, channel must exist; entry ≠ permission, floors are Gate-2's). Gate-2 =
the `[RequireAction("<key>")]` attribute on the action, which runs `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)`
and enforces the per-route floor named in the action-key column before the service call (403 FORBIDDEN when below). The keys are seeded global
`ActionDefinitions` (`ActionDefinitionSeeder`, schema B.3); a broadcaster may raise a floor via `ChannelActionOverride` but not below the seeded
`FloorLevel`. Floors are rung names, never numbers. As seeded:

- **`*:read` keys** (`commands:read`, `pipelines:read`, `pipelines:validate`, `eventresponses:read`, `timers:read`) default to **Moderator** and the broadcaster may lower them to **Vip**.
- **`*:write` keys** (`commands:write`, `pipelines:write`, `eventresponses:write`, `timers:write`) default to **Moderator** and cannot be lowered (the write bundles delete). The broadcaster may still raise them.
- `commands:builtin:read` / `commands:builtin:write` are seeded but no route uses them; `BuiltinsController` gates on `commands:read` / `commands:write`.

All controllers below are per channel, under `api/v{version:apiVersion}/channels/{channelId}/...`. The `{commandName}` segment is the command's name; `{id}`, `{eventType}` and `{builtinKey}` are as named.

| Controller | Verb + Route | Request DTO | Response DTO | Gate-2 action key |
|---|---|---|---|---|
| `CommandsController` | `GET commands` | `PageRequestDto` | `PaginatedResponse<CommandListItem>` | `commands:read` |
| | `GET commands/{commandName}` | — | `StatusResponseDto<CommandDto>` | `commands:read` |
| | `POST commands` | `CreateCommandDto` | `StatusResponseDto<CommandDto>` (201) | `commands:write` |
| | `PUT commands/{commandName}` | `UpdateCommandDto` | `StatusResponseDto<CommandDto>` | `commands:write` |
| | `DELETE commands/{commandName}` | — | 204 | `commands:write` |
| | `GET command-presets` | — | `StatusResponseDto<IReadOnlyList<CommandPresetDto>>` | `commands:read` |
| | `POST commands/{commandName}/reset-to-preset` | — | `StatusResponseDto<CommandDto>` | `commands:write` |
| `BuiltinsController` (route base `builtins`) | `GET builtins` | — | `StatusResponseDto<IReadOnlyList<BuiltinCommandDto>>` | `commands:read` |
| | `GET builtins/{builtinKey}` | — | `StatusResponseDto<BuiltinCommandDto>` | `commands:read` |
| | `PATCH builtins/{builtinKey}` | `{ bool Enabled }` | `StatusResponseDto<object>` | `commands:write` |
| | `PUT builtins/{builtinKey}/settings` | `UpdateBuiltinSettingsRequest` (`CooldownSeconds`, `MinPermissionLevel` rung name) | `StatusResponseDto<BuiltinCommandDto>` | `commands:write` |
| | `DELETE builtins/{builtinKey}/settings` | — | `StatusResponseDto<BuiltinCommandDto>` (reset to defaults) | `commands:write` |
| | `PUT builtins/{builtinKey}/tts` | `{ bool Enabled }` | `StatusResponseDto<object>` | `commands:write` |
| | `GET builtins/replies` · `PUT builtins/{builtinKey}/replies/{slot}` · `DELETE builtins/{builtinKey}/replies/{slot}` | see §11 | see §11 | `commands:read` / `commands:write` |
| `PipelinesController` | `GET pipelines` | `PageRequestDto` | `PaginatedResponse<PipelineListItemDto>` | `pipelines:read` |
| | `GET pipelines/{id:guid}` | — | `StatusResponseDto<PipelineDto>` | `pipelines:read` |
| | `GET pipelines/actions` | — | `StatusResponseDto<PipelineCatalogueDto>` (the editor palette, §6.1) | `pipelines:read` |
| | `POST pipelines` | `CreatePipelineDto` | `StatusResponseDto<PipelineDto>` (201) | `pipelines:write` |
| | `PUT pipelines/{id:guid}` | `UpdatePipelineDto` | `StatusResponseDto<PipelineDto>` | `pipelines:write` |
| | `GET pipelines/{id:guid}/blast-radius` | — | `StatusResponseDto<PipelineBlastRadiusDto>` | `pipelines:write` |
| | `DELETE pipelines/{id:guid}` | — | 204 | `pipelines:write` |
| | `POST pipelines/{id:guid}/test-run` | `PipelineTestRunRequest` (sample variables) | `StatusResponseDto<TestRunResultDto>` | `pipelines:write` |
| | `POST pipelines/validate` | `PipelineGraphInput` | `StatusResponseDto<PipelineValidationResult>` | `pipelines:validate` |
| | `GET pipelines/{id:guid}/platform-default` · `POST pipelines/{id:guid}/platform-default/restore` | — | see "Per-channel edit and reset" | `pipelines:read` / `pipelines:write` |
| `PipelineExecutionsController` | `GET pipeline-executions` · `GET pipeline-executions/{id:long}` | paging | run history (H.4) | `pipelines:read` |
| `TimersController` | `GET timers` | `PageRequestDto` | `PaginatedResponse<TimerListItem>` | `timers:read` |
| | `GET timers/{id:guid}` | — | `StatusResponseDto<TimerDto>` | `timers:read` |
| | `POST timers` | `CreateTimerDto` | `StatusResponseDto<TimerDto>` (201) | `timers:write` |
| | `PUT timers/{id:guid}` | `UpdateTimerDto` | `StatusResponseDto<TimerDto>` | `timers:write` |
| | `POST timers/{id:guid}/toggle` | — | `StatusResponseDto<TimerDto>` | `timers:write` |
| | `DELETE timers/{id:guid}` | — | 204 | `timers:write` |
| | `GET timers/{id:guid}/platform-default` · `POST timers/{id:guid}/platform-default/restore` | — | see "Per-channel edit and reset" | `timers:read` / `timers:write` |
| `EventResponsesController` | `GET event-responses` | `PageRequestDto` | `PaginatedResponse<EventResponseListItem>` | `eventresponses:read` |
| | `GET event-responses/catalog` | — | `StatusResponseDto<IReadOnlyList<EventResponsePresetDto>>` | `eventresponses:read` |
| | `GET event-responses/{eventType}` | — | `StatusResponseDto<EventResponseDto>` | `eventresponses:read` |
| | `PUT event-responses/{eventType}` | `UpdateEventResponseDto` | `StatusResponseDto<EventResponseDto>` | `eventresponses:write` |
| | `POST event-responses/{eventType}/reset` | — | 204 (row reset in place, never deleted) | `eventresponses:write` |
| | `GET event-responses/overlay` · `GET event-responses/alert-queue` | — | alert-overlay state | `eventresponses:read` |

There is no `DELETE event-responses/{eventType}` (S-EVENTRESPONSE-NO-CREATE) and no `PUT .../commands/builtin/{key}/enabled` or `/overrides` route; the design's `BuiltinCommandsController` and `BuiltinCommandOverridesDto` were never built.

#### 5.1 Per-channel edit and reset-to-default

The rule: **every system-provided thing is editable per channel and can be put back on the platform default.** Editing never touches the platform copy; a channel's own row carries the change and the reset undoes it for that channel only.

| Thing | Edit (per channel) | Reset to default |
|---|---|---|
| Built-in command | `PUT builtins/{builtinKey}/settings`, `PATCH builtins/{builtinKey}`, `PUT builtins/{builtinKey}/tts` | `DELETE builtins/{builtinKey}/settings` |
| Built-in reply text | `PUT builtins/{builtinKey}/replies/{slot}` | `DELETE builtins/{builtinKey}/replies/{slot}` |
| Fun-command preset (`!8ball`, `!hug`, …) | `PUT commands/{commandName}` | `POST commands/{commandName}/reset-to-preset` (keeps the name and the on/off state; `GET command-presets` previews what a reset writes) |
| Timer installed from a platform template | `PUT timers/{id}` | `POST timers/{id}/platform-default/restore` (`GET .../platform-default` previews it; `TimerListItem.HasPlatformDefault`) |
| Pipeline installed from a platform template | `PUT pipelines/{id}` | `POST pipelines/{id}/platform-default/restore` (`PipelineListItemDto.HasPlatformDefault`) |
| Event response | `PUT event-responses/{eventType}` | `POST event-responses/{eventType}/reset` (`FollowsPlatformDefault` says whether the channel still tracks the default) |
| Economy game | `PUT economy/games` | `POST economy/games/{gameType}/reset` (keeps on/off; `economy:games:write`) |
| TTS config | `PUT tts/config` | `POST tts/config/reset` (`GET tts/config/defaults` shows the defaults; `tts:config:write`) |
| System widget | per-channel widget edit (`WidgetsController`, `widget:write`) | see the widgets spec — no reset route was re-verified here |

Platform-wide defaults are edited by platform admins through the `*DefaultsAdminController` family (`BuiltinReplyDefaultsAdminController`, `EventResponseDefaultsAdminController`, `ActionDefaultsAdminController`, `TtsVoiceDefaultsAdminController`); a channel that has not overridden a field follows the new default.

> No public controller for `IPipelineEngine` / `ICooldownManager` — those are runtime-internal (driven by chat/EventSub
> ingestion + the timer `BackgroundService`), not HTTP-exposed. (`ICommandDispatcher` and `IPipelineCompiler` do not exist.)

### 6. Pipeline actions + conditions + template variables

#### 6.1 Built-in `ICommandAction` blocks (`Type` = snake_case registry key)

**The source of truth is the registry, not this table.** `GET pipelines/actions` (§5) returns every registered
`ICommandAction` with its category, description and typed field descriptors — over 100 action types as of 2026-09-30, grouped by
domain. The editor palette renders from it, so a new action never needs a spec edit to show up. Types in the tree today
(snake_case `ActionType`): chat and flow (`send_message`, `send_reply`, `announce`, `set_variable`, `wait`, `wait_for_event`,
`wait_until_raid_fires`, `stop`, `break`, `continue`, `run_pipeline`, `return_value`, `schedule_pipeline`, `pick_from_list`),
counters and viewer data (`set_counter`, `adjust_counter`, `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data`), moderation
(`timeout`, `ban`, `delete_message`, `shoutout`, `start_raid`, `permit`, `unpermit`), music (`song_*`, `music_*`, `play_track_once`,
`playlist_add`), sound and speech (`play_sound`, `stop_sound`, `play_tts`, `tts_synthesize`), rewards and economy
(`redemption_fulfill`, `redemption_refund`, `grant_currency`, `deduct_currency`, `check_balance`, `play_game`, giveaways, `jar_contribute`,
`require_tier`), integrations (`obs_*`, `vts_*`, `send_discord_notification`, `send_webhook`, `widget_event`, `post_quote`, `submit_media`,
`set_pronoun`, `start_live_game` / `cancel_live_game`), and `run_code`.

**Specced here, unbuilt:** `random_response`, `http_request` and `send_whisper` have no `ICommandAction`, and `delay` is not a
type (the shipped type is `wait`). Their tables below stay as the design for when they are built; the `send_whisper` row names the
shipped `ITwitchWhispersApi` it would call. Everything else in the table is built under the type name shown, with the config
key names in snake_case (`event_name`, `min_role`, `delay_seconds`) rather than the PascalCase shown in the design column.

**Design table (config keys shown PascalCase as designed; read each `Type` against the registry):**

| `Type` | Config DTO (the step's `ConfigJson` shape) | Behavior (state change / side effect) |
|---|---|---|
| `send_message` | `{ string Message }` | renders `Message` via `ITemplateResolver`, sends via `IChatProvider.SendMessageAsync` |
| `send_reply` | `{ string Message }` | reply to `MessageId` via `IChatProvider.SendReplyAsync` |
| `set_variable` | `{ string Name, string Value }` | sets `Variables[Name]` (rendered) |
| `set_counter` | `{ string Name, long Value }` | sets the persistent counter `(ctx.BroadcasterId, Name)` to `Value` — upserts `NamedCounters` (G.4); tenant-scoped via `ctx.BroadcasterId` |
| `adjust_counter` | `{ string Name, long Delta }` | increments/decrements counter `(ctx.BroadcasterId, Name)` by `Delta` (atomic upsert; absent ⇒ starts at 0); returns the **new value** as `Output` and sets it into `Variables[Name]`; tenant-scoped via `ctx.BroadcasterId` |
| `set_viewer_data` | `{ string Key, string Value, string? Target }` | upserts the per-viewer `ViewerDatum` (G.14) for the target viewer (default = triggering viewer; `Target` resolves a `@name`/id) — string set; tenant+viewer-scoped via `ctx.BroadcasterId`. (owned by `per-viewer-data.md`) |
| `adjust_viewer_data` | `{ string Key, long Delta, string? Target }` | atomic numeric increment of the per-viewer `ViewerDatum` (G.14) for the target viewer (default = triggering viewer; absent ⇒ starts at `Delta`); returns the **new value** as `Output` and sets it into `Variables[Key]`; tenant+viewer-scoped via `ctx.BroadcasterId`. (owned by `per-viewer-data.md`) |
| `wait` | `{ int? Seconds, int? Milliseconds }` | delays (capped per-step; counts against cumulative `Wait` cap) |
| `random_response` *(unbuilt)* | `{ List<string> Messages }` | picks one at random, sends to chat |
| `stop` | `{}` | sets `ctx.ShouldStop` — terminates the run cleanly |
| `timeout` | `{ string UserRef, int DurationSeconds, string? Reason }` | `IChatProvider.TimeoutUserAsync` |
| `ban` | `{ string UserRef, string? Reason }` | `IChatProvider.BanUserAsync` |
| `delete_message` | `{ string MessageId }` | `IChatProvider.DeleteMessageAsync` |
| `shoutout` | `{ string TargetChannel }` | shoutout via chat provider |
| `song_request`/`song_skip`/`song_current`/`song_queue`/`song_volume` | as today | broker-pattern music ops bound to `ctx.BroadcasterId` (token injected host-side; **no token/url in config**) |
| `run_code` | `{ Guid CodeScriptId }` *(only this guid — no inline source in config)* | resolves `CurrentVersionId`, calls `IScriptExecutor.ExecuteAsync` (Jint self-host; the Wasmtime SaaS adapter is a separate profile binding); capability-brokered |
| `http_request` *(unbuilt)* | `{ string Fqdn, string Method, string? Path, string? BodyTemplate, string? ResultVariable }` | egress **only** to an enabled `HttpEgressAllowlist` row for the tenant; FQDN-pinned, no redirects, response-size capped (`MaxResponseBytes`). **Method enforcement:** `Method` must be in the row's `AllowedMethods` CSV (else reject). **Request-body cap:** a body is permitted only when `AllowRequestBody=true` (and never for GET/HEAD); the rendered `BodyTemplate` is **rejected, not truncated**, when it exceeds `MaxRequestBytes`. **Path enforcement:** when `PathPrefix` is set, the request `Path` must start with it (null `PathPrefix` = any path on the FQDN). Result into `ResultVariable` |
| `send_webhook` | `{ Guid OutboundWebhookEndpointId }` *(only this guid — **no** url/secret/headers/body in config; broker pattern)* | resolves the `OutboundWebhookEndpoints` (H.8) row for `ctx.BroadcasterId` and enqueues a delivery through `IOutboundWebhookDispatcher` (`webhooks.md` §3.6). The target url, `whsec_` signing secret, body/header templates, and SSRF boundary all live on the endpoint + its `HttpEgressAllowlist` (H.7) row — Standard-Webhooks signed, FQDN-pinned, retried/dead-lettered async. Fast-ack: returns `ActionResult.Success` on enqueue; delivery is the background worker's job. The sole config key is an opaque endpoint `Guid` (carries no url/secret) so the `ICommandConfigValidator` (§3.6) invariant holds by construction. |
| `send_whisper` *(unbuilt)* | `{ string TargetUserRef, string Message }` | renders `Message` via `ITemplateResolver` and sends the whisper through the shipped `ITwitchWhispersApi.SendWhisperAsync(Guid fromUserId, string toTwitchUserId, string message)`: the sender is whichever identity Guid the action passes as `fromUserId` — the action would pass the channel's bot account's User Guid for `ctx.BroadcasterId` — resolved internally to `from_user_id` and sent on that identity's **own** user token (`user:manage:whispers` pre-checked per call by the sub-client; no bot-token brokering happens inside the whispers API; no token in config). Gated by `chat:whisper:send`; **rate-limited** per-tenant via the distributed limiter (whisper spam is a ban risk — the limits-baseline applies). `user:manage:whispers` requested progressively. |
| `play_sound` | `{ string Clip, int? Volume, bool WaitForFinish, string? Handle }` *(no url/token in config; broker pattern)* | resolves the library clip (`Clip` = id or name) for `ctx.BroadcasterId` via `ISoundClipService.ResolveForPlaybackAsync` and pushes exactly one `IOverlayClient.PlaySound` to the always-loaded overlay (effective volume = clip default unless `Volume` overrides). When `WaitForFinish`, the action awaits the clip's (capped) `DurationMs` before completing so a following action runs after playback. Unknown/disabled clip ⇒ typed action failure (no throw, **no overlay push**). (owned by `sound-system.md`) |
| `stop_sound` | `{ string? Handle, bool All }` | pushes a stop to the overlay for the named `Handle`, or stops all overlay playback when `All` (bound to `ctx.BroadcasterId`). (owned by `sound-system.md`) |
| `run_pipeline` | `{ string Pipeline, string Mode (inline\|detached), IReadOnlyList<string>? Args, bool Wait }` | invokes another of the channel's pipelines — `inline` shares the current run's variable bag (merged on return), `detached` is an independent run (optional `Wait`); recursion-depth-capped (fail-closed at `MaxRecursionDepth`). (owned by `pipeline-control-flow.md`) |
| `break` | — | exits the enclosing `loop` block (no-op outside a loop). (owned by `pipeline-control-flow.md`) |
| `continue` | — | skips to the enclosing loop's next iteration (no-op outside a loop). (owned by `pipeline-control-flow.md`) |

All actions: **fail-closed** (unknown `Type` rejected at save and at run), **no tenant/credential/url config keys**
(`ICommandConfigValidator` invariant), `Guid`-typed `BroadcasterId` from `PipelineExecutionContext`.

#### 6.2 Condition evaluators (`Type` matches `PipelineStepCondition.ConditionType`)

Built (`ICommandCondition`, `Infrastructure/Platform/Pipeline/`): `user_role`, `random` and `comparison`. `var_compare` and `cooldown` below are **unbuilt**; `comparison` is the shipped variable comparator.

| `Type` | Operands | Behavior |
|---|---|---|
| `user_role` | param `min_role` (or `role`) = a rung name | true when the triggering user's rung ≥ the required rung (ascending ladder: Everyone, Subscriber, Vip, Artist, Moderator, LeadModerator, Editor, Broadcaster); fail-closed on an unknown rung name |
| `random` | param `chance` (or `percent`) | true with the given probability |
| `comparison` | left / operator / right params | compares a (rendered) value to another value |
| `var_compare` *(unbuilt)* | `LeftOperand`, `Operator` (`contains`\|`equals`\|`iequals`\|`startswith`\|`endswith`\|`matches`\|`gt`\|`lt`\|`gte`\|`lte`), `RightOperand` | compares a (rendered) variable to a value via the **shared comparator** (below) |
| `cooldown` *(unbuilt)* | `LeftOperand` = scope key | true when not on the named cooldown (checks `ICooldownManager`) |

`Negate` inverts the result. **Unknown `ConditionType` ⇒ fail-closed (run abort), never treat-as-true** (reverses the
current live defect).

**Shared comparator (`IValuePredicate` — design intent, unbuilt; `comparison` is the as-built condition).** The operator set above is defined
**once** and reused by **two surfaces**: this pipeline-gating `var_compare` condition (author-driven branching) **and** the
render-time `{{if.<path>.<op>:…}}` template predicate (§6.3.2). One operator table, one evaluator — no second comparator.
Semantics: `gt`/`lt`/`gte`/`lte` are **numeric** (both sides parsed as numbers; if either side is non-numeric ⇒ false);
`contains`/`equals`/`startswith`/`endswith` are **ordinal** string ops; `iequals` is case-insensitive; `matches` is a regex
test via the **shared `IRegexMatcher`** (§6.4 — NonBacktracking, time-bounded, same ReDoS policy as `MatchMode=Regex`).

#### 6.3 Template variables (design intent — as-built is `ITemplateResolver` + `TemplateHelperRegistry`)

> **As-built note (checked 2026-09-30).** The shipped grammar is **single-brace**: `{namespace.key}`, resolved by the singleton
> `TemplateResolver : ITemplateResolver` (`Infrastructure/Platform/Templating/TemplateResolver.cs`); the validator is
> `ITemplateHelperValidator`, and the catalogue of valid helpers is `TemplateHelperRegistry`
> (`Application/Abstractions/Templating/`). The pattern is a flat `\{([^{}]+)\}` walk plus dedicated patterns for `{list.pick.<name>}`,
> `{custom.<a>.<b>}` and `{transform.<fn>:<text>}`; there is no `VariableResolver` class and no balanced-brace recursion. In this
> section every `{{ … }}` is the **design** spelling of a `{ … }` token, and a helper that is not in `TemplateHelperRegistry` is unbuilt.
> Unbuilt in the tree: the `{{if.*}}` conditional helper and its value predicates, the recursion / 4 KB output / cycle bounds, taint
> tracking, and the `{{user.level}}` numeric variable (dropped — users see rung names, never numbers; use `{user.role}`). Unknown
> tokens render empty.

Supports namespaced + parameterized tokens `{{namespace.key}}` and
`{{namespace.key:arg1:arg2}}` (one `:` splits key from the arg list; further `:` split args; the **pronoun `verb:` pair**
and the **`if.*` conditional helper** (§6.3.2) use `|` internally to split their two branches — the `if.*` value-predicate
form additionally carries an operator suffix + an operand colon-arg before the branch run — see those blocks). Resolution is **pure** (no side effects, no I/O) over the `ActionContext.Variables`
bag seeded by the dispatcher/engine **before** the render.

**Balanced-brace recursive resolver (replaces the single-pass `[GeneratedRegex]` replace).** A token's branch text (an
`if` then/else) may itself contain `{{ … }}`, which a flat single-pass regex cannot match. The resolver is therefore a
**balanced-brace recursive walker**: it scans left-to-right, finds each top-level `{{ … }}` by counting brace depth (so
nested `{{ … }}` inside a branch are paired correctly), resolves the token, and — for a token whose value is itself
template text (an `if` branch) — recurses into the **selected** branch text. The `VariableResolver` keeps its
`static partial` shape, but the brace-pairing/recursion is hand-written (a `[GeneratedRegex]` is still used for the
leaf-token *key:args* shape inside one matched `{{ … }}`, not for locating nested braces). Properties of the walk:

- **Lazy branch evaluation.** For an `if`, only the **SELECTED** branch is resolved; the unchosen branch text is never
  walked — cheaper and side-effect-free (no token in a dead branch ever resolves).
- **Bounds (DoS — bounded and allowed, fail-closed).** Concrete limits, enforced per render:
  - **Max recursion depth 8.** Exceeding depth 8 emits the **raw, unresolved token text verbatim** and stops descending
    that subtree (fail-closed; the rest of the template still renders) and logs once.
  - **Total expanded-output cap ≈ 4 KB** (chat-bound). Once cumulative rendered output reaches the cap, expansion stops
    and the truncated result is returned (logged).
  - **Cycle detection for `set_variable` self/mutual references.** A per-render **visited set** tracks variable keys
    currently being expanded; if resolving `{{a}}` re-enters `{{a}}` (directly or via `{{b}}`→`{{a}}`), the cyclic token
    resolves to **empty string** and the cycle is logged — never an infinite loop.
- **Pronoun smart-alternation preserved.** The §6.3.1/Pronoun-helpers left-to-right ordering and the
  `nameIntroduced` / `lastSubjectSingular` state are **maintained across the recursive walk in document order** — nested
  tokens resolve at their textual position, so a pronoun/verb inside an `if` branch sees the same alternation state it
  would at that point in flat text, keeping subject/verb agreement correct.
- **Taint context threaded through nesting.** The recursion carries the `TaintedVariables` context down every level: a
  nested token that resolves a tainted `payload.*` value still hits the §7 taint boundary — **tested-but-not-emitted is
  fine** (a predicate may read it for a comparison), but a tainted value **emitted into a security-sensitive sink fails
  closed** exactly as at the top level. Nesting does not launder taint.
- **Unknown token ⇒ empty string** (render-time, non-fatal) is preserved at every depth.

Illustrative nested example (owner's): `{{if.user.name.contains:Duka:Hey Duka {{if.user.ismod:🤠|}}|}}` — the outer
predicate selects the `then` branch only when the name contains `Duka`; that branch text itself contains a nested `if`
(the 🤠 shown only for mods), resolved lazily one level down.

**`ITemplateEngine` contract** (`Application/Pipeline/ITemplateEngine.cs`; impl `TemplateEngine` is `VariableResolver`-backed, registered `AddSingleton<ITemplateEngine, TemplateEngine>()`). It is the single render entry point — `ICommandDispatcher` (T1 responses), the pipeline actions (`send_message`/`send_reply`/…), and the webhook subsystem (outbound `BodyTemplate`/`CustomHeaders`, inbound display sinks) all call it; no caller pokes `VariableResolver` directly:

```csharp
public interface ITemplateEngine
{
    // Balanced-brace recursive render of `template` against a flat variable bag (namespaced keys, §6.3). Pure,
    // synchronous, I/O-free (the bag is pre-seeded by the caller). Unknown token -> empty string. Nested {{ }} inside an
    // `if` branch ARE resolved (only the SELECTED branch; lazy), bounded by depth 8 / ~4 KB output / cycle detection
    // (§6.3). A substituted VARIABLE VALUE is never re-scanned as a template (no second-order injection) — only an
    // author-written `if` branch (template text the author typed) recurses. Used for chat responses, action messages,
    // and outbound webhook bodies.
    string Render(string template, IReadOnlyDictionary<string,string> variables);

    // Convenience overload that renders against an ActionContext: merges the trusted `Variables` bag and (read-only,
    // display-sink only) the `TaintedVariables` bag (webhooks.md §7.1) into the resolution scope; the tainted context is
    // threaded through the recursive walk, so a nested token resolving a tainted payload.* value still hits the §7
    // boundary at any depth. Security-sensitive action params do NOT use this overload — they bind via the engine's
    // fail-closed tainted-token check, not by rendering.
    string Render(string template, ActionContext context);
}
``` 

Any token whose backing namespace needs a Helix call, an economy
read, or a music read is **pre-resolved into the bag by the dispatcher** (column **Needs-context** below states what to seed)
so the resolver itself stays I/O-free and order-independent (the pronoun pass is the one documented exception).

**Conventions for every table:** *Data source* = the schema `Table.Column` or service that backs the value (per
`2026-06-16-database-schema.md`, `twitch-helix.md`, `economy.md`, `music-sr.md`, `roles-permissions.md`). *Needs-context* =
what the dispatcher must seed/resolve into `Variables` for the token to render (`—` = already on the chat/command context,
no extra work). Capitalization-of-key, the `:arg` form, and "unknown token ⇒ empty string" apply uniformly. Tokens are
grouped one table per namespace.

> **Inbound-webhook namespace (`webhook.*` / `payload.*`).** When a pipeline/event-response is triggered by a verified
> inbound webhook (`TriggerKind=webhook`; owner `webhooks.md`), the **webhook dispatcher pre-seeds** the parsed body into
> the `ActionContext.Variables` bag **before** the render — `{{webhook.provider}}`/`{{webhook.event}}`/`{{webhook.id}}`
> plus every flattened body field as `{{payload.<field>}}` (e.g. `{{payload.from_name}}`, `{{payload.amount}}`). The
> `VariableResolver` stays **pure / I-O-free** — this is exactly the documented "dispatcher seeds, resolver renders"
> pattern used for the Helix/economy/music tokens; **no resolver/engine change**, only a new pre-seeded namespace.
> (Outbound webhook body/header templates are the *author's* templates rendered by the same `ITemplateEngine` over the
> triggering event's standard bag — no outbound-specific namespace.)

##### 6.3.1 Date/time formatter layer (applies to every duration- and instant-typed token)

The resolver applies **one uniform formatter** to any token whose backing value type is a **duration**
(`TimeSpan`) or an **instant** (`DateTime`/`DateTimeOffset`). It is applied **centrally by the resolver based on the
token's value type** — *not* re-implemented per token — so the same `:arg` forms work identically on every date helper,
present and future. New duration/instant tokens get the formatter for free the moment they declare their value type; the
catalog tables tag the affected tokens with **[duration — accepts the §6.3.1 formatter]** / **[instant — accepts the
§6.3.1 formatter]**.

**Duration tokens** (e.g. `{{user.accountage}}`, `{{user.followage}}`, `{{user.subtenure}}`,
`{{user.watchtime}}`, `{{user.lastseen}}`, `{{stream.uptime}}`):

- **no arg** → humanized, the **2 most-significant** non-zero units (`"3 years, 2 months"`).
- **`:N`** (integer) → the **N** most-significant non-zero units (`:3` → `"3 years, 2 months, 5 days"`).
- **`:unit:unit…`** → **exactly** the listed units, in descending order, regardless of which are zero. Unit codes:
  `y`=years, `mo`=months, `w`=weeks, `d`=days, `h`=hours, `m`=minutes, `s`=seconds.
  - **Explicit collision call-out: `m` = minutes and `mo` = months.** So `:y:m` = years + **minutes**; years + **months**
    is `:y:mo`. The resolver never infers; the code is literal.
- **`:short`** → compact form (`"3y 2mo"`, `"2h 14m 03s"`).

**Instant tokens** (e.g. `{{user.createdat}}`, `{{user.followsince}}`, `{{user.subsince}}`, `{{channel.createdat}}`,
`{{stream.startedat}}`, `{{date.now}}`, `{{time.now}}`):

- **no arg** → an **unambiguous, locale-independent** human format — month-name + 24h time rendered in the **channel
  timezone** (the broadcaster's `Users.Timezone` via `Channels.OwnerUserId`, **UTC fallback**) with an explicit tz label,
  e.g. `16 Jun 2026 14:30 CEST`. Deliberately **not** locale-numeric (`06/07/2026` is ambiguous MM/DD-vs-DD/MM — the exact
  failure ISO 8601 exists to prevent).
- **presets:** `:iso` (**ISO 8601 / RFC 3339, UTC** — `2026-06-16T14:30:00Z`, the machine-exact standard) · `:date` ·
  `:time` · `:datetime` · `:shortdate` · `:longdate` · `:relative` (`"3 years ago"` — timezone-independent).
- **Data layer is always ISO 8601 / UTC `DateTimeOffset`** — every persisted column and v1-API datetime is RFC 3339 UTC;
  this formatter affects **chat rendering only**, never the stored or transported value.
- **Raw `strftime`/.NET format patterns ride the `:raw=` sentinel arg.** The `:` inside a pattern such as `HH:mm`
  collides with the `:` arg delimiter, so a raw format pattern is introduced by the literal `:raw=` prefix and the
  **entire remainder of the token (up to the closing `}}`) is the verbatim .NET custom format string** — no further `:`
  splitting is applied past `raw=`. Example: `{{date.now:raw=dd-MM-yyyy HH:mm}}` renders `16-06-2026 14:30`. A literal
  `}}` inside a pattern is escaped `\}\}`. This is the one escaping rule; the named instant presets cover every common
  case so `:raw=` is the explicit escape hatch for bespoke patterns.

##### 6.3.1a Date and time expressions `{date:…}` (as-built, 2026-10-26)

Stoney, 2026-10-26: "i think i have asked for date options in templates before but there is only time and date and the
formatting options are very lacking. i like ALL possible combinations possible and also have calculations possible with
many combinations"

The as-built form of the §6.3.1 instant formatter is one expression helper in the style of
`{transform.<name>:<payload>}`. `{time}`, `{time.utc}` and `{date}` stay as they are.

**Syntax:** `{date:<source>|<step>|<step>|…|<output>}`

- Steps are split on `|` and run left to right. The output step is optional and must be last.
- Keywords are not case-sensitive. Spaces around a step are ignored.
- Code: `Infrastructure/Platform/Templating/Dates/` (parser, source reader, calculator, output and span formatters,
  renderer). NodaTime does the zones and calendar math. Humanizer does relative text, ordinals and unit words.

**Sources**

| Source | Meaning |
|---|---|
| `now` | the current moment in the channel time zone (`Users.Timezone`; UTC when unset or unknown) |
| `utc` | the current moment in UTC |
| `2026-12-25`, `2026-12-25T20:15`, `2026-12-25 20:15:00` | a date or date-time without an offset, read as channel local time |
| `2026-12-25T20:15:00Z`, `…+02:00` | an instant, converted to the channel zone |
| `{variable}` | any variable that holds such a value. The variable is substituted first, then the expression runs. Variables that hold a timestamp today: `{stream.startedAt}` (ISO 8601 with offset), `{followed_at}` (follow event, ISO 8601 UTC), `{viewer.firstseen}` / `{target.firstseen}` (a date). |

**Calculation steps**

| Step | Meaning |
|---|---|
| `+1y` `-2mo` `+3w` `-4d` `+5h` `-6m` `+7s` | add or subtract. `y` years, `mo` months, `w` weeks, `d` days, `h` hours, `m` minutes, `s` seconds (`m` is minutes, `mo` is months). Several in one step chain: `+1y-2mo+3d`. |
| `start:day` `start:week` `start:month` `start:year` | the start of the unit, 00:00. A week starts on Monday (ISO 8601). |
| `end:day` `end:week` `end:month` `end:year` | the last moment of the unit (shows as 23:59:59). |
| `next:<weekday>` `prev:<weekday>` | the next or previous weekday, strictly after or before; the time of day stays. English names, 3 letters or more (`fri`, `friday`). |
| `tz:<IANA zone>` | the same instant in another zone, e.g. `tz:America/New_York`. Windows zone ids are accepted too. |
| `lang:<language>` | month and day names in another language, e.g. `lang:en`. The default is the channel language (`Channel.Language`), else English. |

Years, months, weeks and days move the wall clock: a day across a clock change keeps the time of day, and Jan 31 + 1 month
is the last day of February (Feb 29 in a leap year). Hours, minutes and seconds move real elapsed time.

**Output steps**

| Step | Output |
|---|---|
| (none) | `yyyy-MM-dd HH:mm` |
| `format:<pattern>` | any .NET custom pattern (`dddd d MMMM yyyy`, `HH:mm zzz`) or a standard letter (`d` `D` `f` `F` `g` `G` `s` `t` `T` …). `[o]` inside the pattern is the ordinal day. The pattern may hold `:` but not `|`. |
| `relative` | relative text: `3 days ago`, `2 hours from now` (Dutch: `3 dagen geleden`, `over 2 uur`) |
| `ordinal` | the ordinal day of the month: `26th` (Dutch: `26e`) |
| `until[:<unit>]` | the distance from now until the date (a countdown) |
| `since[:<unit>]` | the distance from the date until now |
| `diff:<date>[:<unit>]` | the distance to another date; `<date>` takes any source form (also a `{variable}`) |

`<unit>` is `years`, `months`, `weeks`, `days`, `hours`, `minutes`, `seconds` (a whole total: `411 days`), `breakdown`
(calendar parts: `1 year, 1 month, 16 days`) or `human` (the default: the 2 largest parts, `2 hours, 15 minutes`). The
order of the two dates does not matter. Calendar totals count on the wall clock; hours, minutes and seconds count real
time, so the night of a clock change is 23 or 25 hours.

**Invalid expressions:** an unknown step, a bad source, a bad zone or language, a step after the output step, or a bad
format pattern renders the token exactly as written and logs one warning. It never throws into chat.

**Worked examples** (clock 2026-10-26T14:30:00Z, a Monday; channel zone Europe/Amsterdam; channel language English
unless noted)

| Template | Renders |
|---|---|
| `{date:now\|format:dddd 'the' [o] 'of' MMMM}` | `Monday the 26th of October` |
| `{date:now\|+1y-2mo\|+3w\|+4d\|+5h-6m+7s\|format:yyyy-MM-dd HH:mm:ss}` | `2027-09-20 20:24:07` |
| `{date:2026-12-25\|until:days}` / `{date:2026-12-25\|until:breakdown}` | `59 days` / `1 month, 28 days, 8 hours, 30 minutes` |
| `{date:{followed_at}\|since:breakdown}` with `followed_at` = `2025-09-10T18:00:00Z` | `1 year, 1 month, 15 days, 19 hours, 30 minutes` |
| `{date:now\|next:friday\|start:day\|tz:America/New_York\|format:ddd HH:mm}` | `Thu 19:00` |
| Dutch channel: `{date:now\|format:dddd d MMMM yyyy}` · `{date:now\|-3d\|relative}` | `maandag 26 oktober 2026` · `3 dagen geleden` |

Every form is registered in `TemplateHelperRegistry` (prefix `date:`) with help text in `server/i18n/strings`
(`template_helper_date_expr_*`). The API runs with real culture data (`InvariantGlobalization` false) and ships the
`en` and `nl` satellite resources, so Dutch names render in production; a host without ICU can set
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` and gets English names.

##### 6.3.2 Conditional helper (`if.*`) — replaces raw boolean render tokens

Raw booleans rendering the literal strings `"true"`/`"false"` into chat are useless, so **no boolean is a printable
catalog token.** Each boolean STATE survives in two non-render roles only:

1. a pipeline **condition operand** — booleans belong in the §6.2 condition layer (`user_role`, `var_compare`, …), not
   in rendered text; and
2. an **`if.*` boolpath** — the input to the conditional helper below.

Where a fixed word reads naturally, a **humanized word token** is provided instead of a boolean — e.g.
`{{stream.status}}` → `"live"`/`"offline"` (and the existing pronoun-block `{{user.status}}`).

**`if` namespace — one conditional helper, two forms.** It reuses the **exact `:A|B` two-branch shape** already used by the
pronoun `{{user.verb:wins|win}}` token (the single `:` separates key from the arg run; `|` splits the two branches). It
takes either a **boolean path** or a **value predicate**:

**Form A — boolean path** (unchanged):

- `{{if.<boolpath>:<then>|<else>}}` → renders `<then>` when `<boolpath>` is true, else `<else>`.

**Form B — value predicate** (new — any value token path + an operator):

- `{{if.<path>.<op>:<operand>:<then>|<else>}}` → renders `<then>` when `<path> <op> <operand>` holds, else `<else>`.
- `<path>` = **any value token path** (`user.name`, `channel.title`, `args.1`, `payload.*`, …) — its resolved value is the
  left side of the test.
- `<op>` ∈ `contains` \| `equals` \| `iequals` \| `startswith` \| `endswith` \| `matches` \| `gt` \| `lt` \| `gte` \| `lte`
  — the **same operator set + same comparator** as the §6.2 `var_compare` condition (`IValuePredicate`; `matches` = regex
  via the shared `IRegexMatcher` §6.4; `gt`/`lt`/`gte`/`lte` numeric; string ops ordinal; `iequals` case-insensitive).
- `<operand>` = the **single colon-arg after the op**; `<then>|<else>` = the **next colon-arg, pipe-split** — so branch
  text may freely contain colons (only the operand's colon and the colon before the branch run are structural).
- Example: `{{if.user.name.contains:Duka:Hey Duka! 🎉|}}` → greets when the triggering user's name contains `Duka`, else
  nothing.

**Resolution — which form.** The resolver inspects the key (everything before the first structural `:`): if it **ends in a
known `.<op>` suffix** it is Form B (value predicate); otherwise it is Form A (boolean path). The two forms never collide
because the boolpath catalog contains no name ending in a known operator.

**Both forms:**

- **Empty `<else>` is allowed:** `{{if.user.ismod:🛡️|}}` renders the shield for mods and nothing otherwise.
- `<then>`/`<else>` are **rendered text** — inner tokens inside a branch are resolved (e.g.
  `{{if.user.issub:thanks {{user.name}}|}}`).
- **Branches may nest `{{ … }}`, including a nested `if`** — the selected branch is resolved by the balanced-brace
  recursive resolver (§6.3, lazy: only the chosen branch walks), bounded by **depth 8 / ~4 KB output / cycle detection**.
  Example: `{{if.user.name.contains:Duka:Hey Duka {{if.user.ismod:🤠|}}|}}`.

> **Security (taint boundary — consistent with §7).** The rendered output is **always the author's `<then>`/`<else>`
> literal, never the tested value.** A predicate may *read* a tainted `{{payload.*}}` value to evaluate the test, but that
> value is **never emitted** — only the author-fixed branch text is. So `{{if.payload.from_name.equals:VIP:welcome VIP|}}`
> is safe: the untrusted `payload.from_name` is read for the comparison and discarded; the emitted string is the author's
> own literal. This is exactly the §7 ITemplateEngine "tested-but-not-emitted is fine" rule — a tainted value driving a
> *display* branch is not a sink. (An author who *does* want to echo the value writes `{{payload.from_name}}` directly,
> which the existing display-sink rules already cover; nothing about `if.*` changes that boundary.)

**Available boolpaths** (only states backed by real seeded context — cross-checked against the catalog; none invented):

| Boolpath | True when | Backed by |
|---|---|---|
| `stream.live` | stream is live | `Streams.EndedAt IS NULL` (seed live flag) |
| `user.ismod` | rung ≥ `Moderator` | derived from the resolved role rung (seed) |
| `user.issub` | active subscription | `TwitchSubscribers.EndedAt IS NULL` (seed sub row) |
| `user.isvip` | `Vip` standing | `ChannelCommunityStandings.Standing` (seed resolved standing) |
| `user.isfollower` | following the channel | `TwitchFollowers` row exists (Helix/cached) |
| `user.isbroadcaster` | rung = `Broadcaster` | derived from the resolved role rung (seed) |

These same boolpaths are equally valid under a user-bearing namespace the dispatcher resolves (e.g. `if.target.issub`)
wherever that namespace's state is seeded.

**Form C — composite conditions (`all` / `any` / `!`).** Combine conditions without a full expression grammar:

- `{{if.all(<cond>, <cond>, …):<then>|<else>}}` — true iff **all** conditions hold (AND).
- `{{if.any(<cond>, <cond>, …):<then>|<else>}}` — true iff **any** condition holds (OR).
- **Negation:** a `!` prefix on any condition (`!user.ismod`, `!user.name.contains:bot`) — the only negation form.
- Each `<cond>` is a **Form A boolpath** or a **Form B predicate** (`<path>.<op>:<operand>`), evaluated by the same
  `IValuePredicate`. Parens `()` bound the list; **top-level `,`** separates conditions (operands are single values and
  carry no top-level comma). `<then>`/`<else>` pipe-split as in A/B, and either branch may nest `{{ … }}` (lazy, via the
  §6.3 recursive resolver).
- **Bound:** at most **8 conditions** per `all`/`any` → save fails `too_many_conditions`. A condition list does **not**
  nest another `all`/`any` inside it (the parser stays flat) — compose deeper logic by nesting an `if` in a branch, or use
  `run_code`.
- Examples: `{{if.all(user.ismod, user.name.contains:Duka):Hey Duka mod!|}}` ·
  `{{if.any(user.issub, user.isvip):thanks for the support!|}}` · `{{if.all(user.ismod, !user.name.contains:bot):…|…}}`.

**Bounded by design — the ceiling (decided).** The condition language is exactly **{Form A boolpath, Form B single
predicate, Form C `all`/`any`/`!`}** over the fixed §6.2 operator set (shared `IValuePredicate`), plus branch **nesting**
via the §6.3 recursive resolver. There is **no parenthesized AND/OR-precedence algebra**, no arithmetic, and no
user-defined functions in the template parser — that is deliberately the **`run_code`** action's job (the escape hatch for
arbitrary logic). The template surface and the pipeline `var_compare` condition speak the same small comparator; anything
beyond `all`/`any`/`!` + nesting drops to `run_code`.

**Validation.** Condition syntax is checked at save by `ICommandConfigValidator` → fail-closed `invalid_condition` for an
unknown op/path/combinator or unbalanced `{{}}`/`()`; `too_many_conditions` past the 8-cap; a `matches` operand runs
through `IRegexMatcher.ValidateAndCompile` (§6.4). At render time an unknown token is still empty-string (non-fatal), and a
malformed-but-persisted condition fails closed to the `<else>` branch.

##### `user.*` — the triggering user (grammar/pronoun keys live in the **Pronoun helpers** block below, not repeated here)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{user.name}}` / `{{user.username}}` | login name | `Users.Username` | — |
| `{{user.displayname}}` | display name | `Users.DisplayName` | — |
| `{{user.id}}` | internal user id (guid) | `Users.Id` | — |
| `{{user.twitchid}}` | Twitch numeric user id | Helix `GET /users` `id` | seed from chat tags (already present) |
| `{{user.mention}}` | `@displayname` | `Users.DisplayName` (prefixed) | — |
| `{{user.link}}` | `https://www.twitch.tv/{login}` | `Users.Username` | — |
| `{{user.color}}` | chat name color (`#RRGGBB`) | `Users.Color` | — |
| `{{user.role}}` | effective role name, friendly-cased: `Viewer · Subscriber · VIP · Artist · Moderator · Lead Moderator · Editor · Broadcaster`. The `Everyone` ladder floor (absence of an elevated role) renders **`Viewer`**, never the literal `Everyone` sentinel — `Everyone` stays a gating-only value (the §6.2 `user_role` condition floor). | `IRoleResolver.ResolveEffectiveLevelAsync` → `roles-permissions.md` ladder, mapped to a display label | seed resolved level |
| `{{user.subtier}}` | `1`/`2`/`3` (mapped from `1000/2000/3000`) | `TwitchSubscribers.Tier` | seed sub row |
| `{{user.submonths}}` | cumulative sub months | `TwitchSubscribers.CumulativeMonths` | seed sub row |
| `{{user.substreak}}` | current sub streak months | `TwitchSubscribers.StreakMonths` | seed sub row |
| `{{user.subsince}}` | sub start date **[instant — accepts the §6.3.1 formatter]** | `TwitchSubscribers.StartedAt` | seed sub row |
| `{{user.followage}}` | follow duration **[duration — accepts the §6.3.1 formatter]** | `now − TwitchFollowers.FollowedAt` | **Helix** follow lookup (or cached row) |
| `{{user.followsince}}` | follow date **[instant — accepts the §6.3.1 formatter]** | `TwitchFollowers.FollowedAt` | **Helix** follow lookup (or cached row) |
| `{{user.accountage}}` | account age **[duration — accepts the §6.3.1 formatter]** | `now − Users.CreatedAt` | — |
| `{{user.createdat}}` | account creation date **[instant — accepts the §6.3.1 formatter]** | `Users.CreatedAt` | — |
| `{{user.lastseen}}` | time since last seen **[duration — accepts the §6.3.1 formatter]** | `Users.LastSeenAt` | — |
| `{{user.watchtime}}` | total watch time **[duration — accepts the §6.3.1 formatter]** | `Σ WatchSessions.DurationSeconds` | seed aggregate (watch-session read) |
| `{{user.watchstreak}}` | consecutive-stream streak | `WatchStreaks.CurrentStreak` | seed watch-streak read |
| `{{user.timezone}}` | IANA timezone | `Users.Timezone` | — |
| `{{user.balance}}` | currency balance | `CurrencyAccountDto.Balance` (`ICurrencyAccountService`) | seed economy read |
| `{{user.rank}}` | leaderboard position (1-indexed) | `LeaderboardEntryDto.Rank` (`IEconomyLeaderboardService`) | seed economy read |

##### `target.*` — a resolved target (first user-arg / shoutout / timeout subject)

Mirrors **every** `user.*` key (same data sources, same Needs-context) but for the resolved target user instead of the
triggering user — e.g. `{{target.name}}`, `{{target.followage}}`, `{{target.lastgame}}`, `{{target.balance}}`. Pronoun
grammar keys also apply (see Pronoun helpers). The dispatcher resolves the target from `{{args.1}}` (strip a leading `@`),
looks up / lazily creates the `Users` row, and seeds the same per-user reads under the `target` namespace. Unresolved target
⇒ all `target.*` ⇒ empty string.

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{target.lastgame}}` | last game the target streamed (shoutout) | Helix `GET /channels` `GameName` for target | **Helix** channel lookup for target |
| `{{target.link}}` | `https://www.twitch.tv/{target login}` | resolved target `Username` | seed target resolution |

##### `channel.*` — the broadcaster channel (tenant root)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{channel.name}}` | channel login name | `Channels.Name` | — |
| `{{channel.id}}` | channel id (guid) | `Channels.Id` | — |
| `{{channel.title}}` | current stream title | `Channels.Title` | — |
| `{{channel.game}}` / `{{channel.category}}` | game/category name | `Channels.GameName` | — |
| `{{channel.gameid}}` | game/category id | `Channels.GameId` | — |
| `{{channel.tags}}` | comma-joined tags | `Channels.Tags` `[VC:JSON]` | — |
| `{{channel.contentlabels}}` | comma-joined content labels | `Channels.ContentLabels` `[VC:JSON]` | — |
| `{{channel.language}}` | broadcaster language | `Channels.Language` | — |
| `{{channel.url}}` | `https://www.twitch.tv/{name}` | `Channels.Name` | — |
| `{{channel.createdat}}` | channel creation date **[instant — accepts the §6.3.1 formatter]** | `Channels.CreatedAt` | — |
| `{{channel.followers}}` | follower total count | Helix `GET /channels/followers` `total` | **Helix** count call |
| `{{channel.subs}}` | subscriber total count | Helix `GET /subscriptions` `total` | **Helix** count call |

##### `stream.*` — live stream state

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{stream.status}}` | `live`/`offline` (humanized word token) | `Streams.EndedAt IS NULL` (or Helix `GET /streams` non-empty) | seed live flag |
| `{{stream.startedat}}` | stream start time **[instant — accepts the §6.3.1 formatter]** | `Streams.StartedAt` | — |
| `{{stream.uptime}}` | `now − StartedAt` **[duration — accepts the §6.3.1 formatter]** | `Streams.StartedAt` | — |
| `{{stream.viewers}}` | current viewer count | Helix `GET /streams` `viewer_count` | **Helix** stream read |
| `{{stream.peakviewers}}` | peak viewers this stream | `Streams.ViewerCountPeak` | — |
| `{{stream.title}}` | current stream title | `Streams.Title` | — |
| `{{stream.game}}` / `{{stream.category}}` | current category | `Streams.GameName` | — |

##### `args.*` — command argument access

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{args.1}}` … `{{args.N}}` | nth whitespace-split arg (1-indexed) | command invocation text | — |
| `{{args.all}}` | full argument string after the command | invocation text | — |
| `{{args.count}}` | number of args | invocation text | — |
| `{{args.after:N}}` | all args from position N onward (joined) | invocation text | — |
| `{{args.1.user}}` | parse arg 1 as a user → resolve into `target.*` | arg + `Users` lookup | dispatcher resolves arg→target |

##### `random.*` — randomness (deterministic-pure given the seeded RNG/chatter set)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{random.number:min:max}}` | inclusive integer in range | seeded RNG | — |
| `{{random.pick:a,b,c}}` | one comma item at random | literal args | — |
| `{{random.percent}}` | `0`–`100` integer | seeded RNG | — |
| `{{random.coin}}` | `heads`/`tails` | seeded RNG | — |
| `{{random.chatter}}` | a random present viewer's display name | Helix Get Chatters (`GET /chat/chatters`, cached) — see `twitch-helix.md` §3.2 | dispatcher pre-loads the chatter list before render (resolution stays pure) |

##### `date.*` / `time.*` — clock (rendered in `Users.Timezone` when present, else channel/UTC)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{date.now}}` | current date, channel tz (unambiguous default) **[instant — accepts the §6.3.1 formatter]** | dispatcher clock | seed render time |
| `{{date.format:raw=fmt}}` | custom-formatted date — the verbatim .NET pattern follows the `:raw=` sentinel (§6.3.1; `}}` escaped `\}\}`), e.g. `{{date.format:raw=dd-MM-yyyy}}`; the instant presets on `{{date.now}}` cover the common cases | dispatcher clock | seed render time |
| `{{date.dayofweek}}` | weekday name | dispatcher clock | seed render time |
| `{{time.now}}` | current time, channel tz (unambiguous default) **[instant — accepts the §6.3.1 formatter]** | dispatcher clock | seed render time |
| `{{time.format:raw=fmt}}` | custom-formatted time — the verbatim .NET pattern follows the `:raw=` sentinel (§6.3.1; `}}` escaped `\}\}`), e.g. `{{time.format:raw=HH:mm}}`; the instant presets on `{{time.now}}` cover the common cases | dispatcher clock | seed render time |

##### `economy.*` — currency & leaderboard (gate: economy enabled for tenant)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{economy.name}}` | currency name (singular) | `CurrencyConfigDto.CurrencyName` (`ICurrencyConfigService`) | seed config read |
| `{{economy.nameplural}}` | currency name (plural) | `CurrencyConfigDto.CurrencyNamePlural` | seed config read |
| `{{economy.balance:user}}` | a named user's balance | `CurrencyAccountDto.Balance` (`ICurrencyAccountService`) | resolve user + seed economy read |
| `{{economy.rank:user}}` | a named user's leaderboard rank | `LeaderboardEntryDto.Rank` (`IEconomyLeaderboardService`) | resolve user + seed economy read |
| `{{economy.top:N}}` | top-N leaderboard (name + value list) | `IEconomyLeaderboardService.GetRankingAsync` | seed leaderboard read |
| `{{economy.earned:user}}` | lifetime earned | `CurrencyAccountDto.LifetimeEarned` | resolve user + seed economy read |
| `{{economy.spent:user}}` | lifetime spent | `CurrencyAccountDto.LifetimeSpent` | resolve user + seed economy read |

##### `song.*` / `music.*` — now-playing & queue (gate: a music provider connected — Spotify/YouTube)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{song.title}}` | now-playing title | `NowPlayingDto.TrackName` (`IMusicService`) | seed now-playing read; provider gate |
| `{{song.artist}}` | now-playing artist | `NowPlayingDto.Artist` | seed now-playing read; provider gate |
| `{{song.album}}` | album name | `NowPlayingDto.Album` | seed now-playing read; provider gate |
| `{{song.art}}` | cover-art URL | `NowPlayingDto.ImageUrl` | seed now-playing read; provider gate |
| `{{song.duration}}` | track length | `NowPlayingDto.DurationSeconds` | seed now-playing read; provider gate |
| `{{song.position}}` | playback progress | `NowPlayingDto.ProgressSeconds` | seed now-playing read; provider gate |
| `{{song.requester}}` | who requested the current song | `NowPlayingDto.RequestedBy` | seed now-playing read; provider gate |
| `{{music.queuelength}}` | queued track count | `SongRequestQueueDto.CurrentLength` (`ISongRequestQueueStateService`) | seed queue-state read |
| `{{music.next}}` | next queued track (title — artist) | `MusicQueueDto.Queue[0]` (`IMusicService.GetQueueAsync`) | seed queue read |

##### `command.*` — the running command

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{command.name}}` | command name | `Commands.Name` (current) / `CommandUsage.CommandNameSnapshot` | — |
| `{{command.prefix}}` | the effective prefix of the firing command (`Default`→channel `DefaultCommandPrefix`, `Custom`→`CustomPrefix`, `None`→empty) | `Commands.PrefixMode`/`CustomPrefix` + `Channels.DefaultCommandPrefix` | — (resolved by the dispatcher at match time) |
| `{{command.usagecount}}` | total successful invocations | `COUNT(CommandUsage WHERE WasSuccessful)` | seed usage aggregate |
| `{{command.cooldown}}` | remaining cooldown (humanized) | `CommandCooldownStates` (`ICooldownManager`) | seed cooldown read |

##### `count.*` — persistent named counters

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{count.<name>}}` | current value of the persistent counter `<name>` (e.g. `{{count.deaths}}`); renders `0` if the counter does not exist | `NamedCounters.Value` (G.4) | counter lookup by `(BroadcasterId, <name>)` (dispatcher pre-loads referenced counters into the bag) |

##### `loop.*` / `switch.*` — control-flow block scope (owned by `pipeline-control-flow.md`)

Block-scoped — bound by the enclosing `loop`/`switch` block during the tree walk; resolved from the run bag, pure (no I/O). Empty string outside the block.

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{loop.item}}` | current item of the enclosing `foreach` loop | run bag (engine-bound per iteration) | — (engine seeds inside the loop block) |
| `{{loop.index}}` | current iteration index, **0-based** | run bag (engine-bound per iteration) | — (engine seeds inside the loop block) |
| `{{loop.count}}` | total iteration count of the enclosing loop | run bag (engine-bound) | — (engine seeds inside the loop block) |
| `{{switch.value}}` | the evaluated value of the enclosing `switch` block | run bag (engine-bound) | — (engine seeds inside the switch block) |

##### `viewer.*` — per-viewer custom data + headline stats (owned by `per-viewer-data.md`)

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{viewer.data.<key>}}` / `{{target.data.<key>}}` | the stored per-viewer value for `<key>` (e.g. `{{viewer.data.deaths}}`); empty if unset | `ViewerData.Value` (G.14) | dispatcher pre-seeds referenced keys for the triggering viewer (+ target) via `IViewerDataService.LoadKeysAsync` (the `{{count.*}}` rule — resolver stays I/O-free) |
| `{{viewer.messages}}` | total messages sent in this channel | `ViewerProfileDto.TotalMessages` (analytics M.1) | seed viewer-profile read |
| `{{viewer.watchtime}}` | accumulated watch time (humanized) | `ViewerProfileDto.TotalWatchSeconds` (analytics M.1) | seed viewer-profile read |
| `{{viewer.firstseen}}` | when first seen in this channel | `ViewerProfileDto.FirstSeenAt` (analytics M.1) | seed viewer-profile read |
| `{{viewer.redemptions}}` | total channel-point redemptions | `ViewerProfileDto.TotalRedemptions` (analytics M.1) | seed viewer-profile read |
| `{{viewer.songrequests}}` | total song requests | `ViewerProfileDto.TotalSongRequests` (analytics M.1) | seed viewer-profile read |

Each `viewer.*` token has a `{{target.*}}` mirror under the existing `target.*` mirror convention (above) — for the
resolved target instead of the triggering viewer.

##### `bot.*` — the bot identity

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{bot.name}}` | bot account login | `BotAccounts.BotUsername` | — |
| `{{bot.prefix}}` | channel default command prefix (default `!`) | `Channels.DefaultCommandPrefix` | — (on the channel context) |

##### custom — author-defined and HTTP results

| Token | Description | Data source | Needs-context |
|---|---|---|---|
| `{{<key>}}` (any `set_variable` key) | a value written earlier in the run | `set_variable` action wrote it to `Variables` | prior `set_variable` step |
| `{{<ResultVariable>}}` | `http_request` response captured into a var | `http_request` `ResultVariable` (allowlisted egress) | prior `http_request` step |

**Pronoun helpers — grammatically-correct sentences (ports the current bot's `TemplateHelper`).** The triggering user's
`Users.PronounId` → `Pronouns` row (schema R.1) drives a **single stateful left-to-right pass**: the resolver tracks
`nameIntroduced` + `lastSubjectSingular`, **maintained across the recursive walk in document order** — nested tokens
inside an `if` branch resolve at their textual position, so the alternation state advances exactly as it would in flat
text and subject/verb agreement stays correct through nesting (pure w.r.t. the outside world, but **order-dependent
within one template** — these tokens are the documented exception to "resolution is pure per-token"). Two modes,
selected by whether the user has a grammatical pronoun:

- **Explicit-pronoun mode** — `Subject` set and `Key` ∉ {`any`,`other`}: every reference renders the **same** pronoun,
  consistently, from the R.1 columns. `{{user.subject}}`→`Subject`, `{{user.object}}`→`Object`,
  `{{user.possessive}}`→`PossessiveDeterminer`, `{{user.possessivepronoun}}`→`PossessivePronoun`,
  `{{user.reflexive}}`→`Reflexive`. Agreement from `IsSingular` (or `Subject` ∈ {he,she}).
- **Smart-alternation mode** — no pronoun set, or non-grammatical `any`/`other`: natural prose instead of robotic
  repetition. The **first** subject/possessive reference renders the user's **name** (singular agreement —
  "StoneyEagle **is** awesome"); **every subsequent** reference falls back to neutral they/them/their (plural agreement —
  "**They** play great games"). `{{user.possessive}}` before the name is introduced renders `Name's`.

**Shared tokens (both modes):**
- `{{user.verb:SING|PLUR}}` → picks `SING` vs `PLUR` by current agreement state; author supplies both forms so any
  irregular verb works (`{{user.verb:wins|win}}` → "wins"/"win"). Pipe splits the pair (the one colon separates key from arg).
- `{{user.presenttense}}` → "is"/"are" · `{{user.pasttense}}` → "was"/"were" · `{{user.tense}}` → live-aware copula
  (is/are live, was/were offline; requires `isLive` in context, else token left intact) · `{{user.status}}` → "live"/"offline".
- `{{user.genderedterm}}` → "dude"/"dudette"/"friend" derived from the pronoun (neutral default "friend").
- `{{user.pronouns}}` → the **display badge** combining `PronounId` (+ `AltPronounId`): `subject(primary)/subject(alt)` when an alt is set (`sheher`+`theythem` → "She/They"), `subject` when the primary is singular, `subject/object` otherwise (e.g. "He/Him"), neutral default "they/them" when unset (`PronounId=null`). The badge is **display-only** — it reads both pronoun slots and does **not** advance the alternation state; the grammar helpers above remain primary-only (the alt never affects sentence rendering, per `pronouns.md` D4). `{{target.pronouns}}` mirrors it for the command target.
- `{{user.link}}` → `https://www.twitch.tv/{username}`.
- **Capitalization is the case of the token key:** `{{user.subject}}` → "they", `{{user.Subject}}` → "They" (sentence-start).
- **TTS:** a `usernamePronunciation` override (phonetic spelling) replaces the name in
  `{{user.name}}`/`{{user.username}}`/`{{user.displayname}}` and seeds the smart-alternation name, so spoken output says it right.

**Fallback / GDPR:** unset or scrubbed (`PronounId=null`) ⇒ smart-alternation neutral default (name-then-they). Rendering
never requires having stored a pronoun, so it stays `[PII-S9]`-clean. The same tokens are available under any other
user-bearing namespace the dispatcher resolves (e.g. `target.*` for a shoutout/timeout target).

*Migration:* current single-brace flat tags (`{subject}`, `{verb:a|b}`) → namespaced double-brace (`{{user.subject}}`,
`{{user.verb:a|b}}`); the `he→his`/`he→dude` hardcoded switches are replaced by the R.1 columns + a small neutral-default map.

##### Tokens decided out / dependency-gated (catalog scope boundary)

These are tokens the StreamElements/Nightbot/Fossabot/Wizebot sets popularize. Each has a binding decision below — they
are **not** in the catalog above, and that is final for this subsystem:

- **`{{channel.views}}` stays catalogued pending re-verification.** The claim that Twitch deprecated `view_count` on the
  users endpoint is **re-verified against the current Helix docs before any exclusion** (full-coverage rule: never act
  on a "deprecated/skip" claim about an external API without re-checking the live docs). Until verified, the token stays
  in the catalog and resolves from the Helix field `twitch-helix.md` maps for it; if the field is confirmed gone, the
  replacement metric is a data-source concern owned by `twitch-helix.md`, and this catalog keeps the token name bound to it.
- **`{{economy.ranktier}}` / `{{economy.tiername}}` and daily/streak economy tokens depend on the economy subsystem.**
  `economy.md` today models balance, lifetime earned/spent, and numeric leaderboard rank — not a named rank-tier, daily
  bonus, or earn-streak. These tokens are owned by `economy.md`: when it adds tier/streak modeling, the corresponding
  tokens join the `economy.*` table via the same dispatcher-seeds/resolver-renders pattern (no resolver change). This is
  a **dependency on `economy.md`**, not an open question for this spec — the `economy.*` tokens already catalogued
  (`{{economy.balance:user}}`, `{{economy.rank:user}}`, `{{economy.top:N}}`, …) are the complete set this subsystem ships
  against the current economy model.

> **Already backed (in the catalog above):** `{{count.*}}` named counters → `NamedCounters` (schema G.4) + `set_counter`/`adjust_counter` actions (§6.1). `{{random.chatter}}` → Helix Get Chatters (`twitch-helix.md` §3.2, `moderator:read:chatters` progressive scope). `{{bot.prefix}}` storage → `Channels.DefaultCommandPrefix` (schema A.2). Raw date/time format patterns → the `:raw=` sentinel arg (§6.3.1).

Unknown token ⇒ empty string (render-time, non-fatal — only **execution** of unknown action/condition is fail-closed).

#### 6.4 `IRegexMatcher` (design intent — unbuilt)

> **As-built note (checked 2026-09-30).** No `IRegexMatcher` or `RegexMatcher` exists. `ChannelRegistry` compiles a command's or chat trigger's
> `MatchPattern` itself (`RegexOptions.IgnoreCase` unless case-sensitive, a **100 ms match timeout**), caches the `Regex` on the registry
> candidate (`CompiledRegex`), and `ChatMessageHandler` calls `CompiledRegex.IsMatch`, treating a `RegexMatchTimeoutException` as no match.
> It is a backtracking engine with a timeout, not `NonBacktracking`, and the pattern is not validated at save (§3.6). The policy below
> — one shared matcher, linear-time engine, save-time rejection of unsupported constructs, a 200-char cap — is the design for when it is
> built. There is no `matches` operator to share with, since `{{if.*}}` and `var_compare` are unbuilt.

The single, shared regex surface for this subsystem: it backs both the `MatchMode=Regex` command trigger (§3.2.1) **and**
the `matches` operator on the §6.3.2 `{{if.*}}` value predicate and the §6.2 `var_compare` condition. **No Wasmtime/Jint
sandbox is involved** — a user-supplied pattern is made ReDoS-safe by **.NET's own regex engine**, not by an external
resource sandbox.

```csharp
public interface IRegexMatcher
{
    // Match `input` against `pattern`. Compiles-and-caches the Regex keyed by pattern. Fail-closed:
    // a RegexMatchTimeoutException returns Result.Success(false) (no-match) and is logged — never hangs.
    Result<bool> IsMatch(string pattern, string input);

    // Save-time validation: rejects an over-length pattern and any construct NonBacktracking cannot compile.
    // Returns Result.Failure("invalid_match_pattern") / Result.Failure("unsupported_regex_construct").
    Result ValidateAndCompile(string pattern);
}
```

**Policy (the impl `RegexMatcher` enforces all of it):**

- **Engine = `RegexOptions.NonBacktracking | RegexOptions.Compiled`.** NonBacktracking is a **linear-time** automaton —
  catastrophic backtracking (ReDoS) is **impossible by construction**, not merely time-limited.
- **Unsupported constructs rejected at save.** NonBacktracking cannot compile backreferences, lookahead, lookbehind, or
  atomic groups — the `Regex` ctor throws for them. `ValidateAndCompile` catches that and returns
  `Result.Failure("unsupported_regex_construct")` (the pattern never reaches the hot path).
- **Pattern length cap ≤ 200 chars**, validated at save (`invalid_match_pattern`) — matches the `MatchPattern string(200)`
  column.
- **Defense-in-depth `matchTimeout`** (`RegexOptions`-independent `Regex.MatchTimeout`, default ~50ms, configurable). On
  `RegexMatchTimeoutException` the matcher returns **no-match + logs** (fail-closed — never hang, never throw to the
  caller). With NonBacktracking this should never fire; it is a belt-and-braces guard only.
- **Compile-and-cache** the `Regex` keyed by pattern (bounded LRU); match only against the **already length-bounded**
  inbound message (the chat message length is capped upstream), so input size is bounded too.

`ValidateAndCompile` is called by `ICommandConfigValidator.ValidateCommand` (§3.6) at save; `IsMatch` is called on the hot
path by the dispatcher (`MatchMode=Regex`), by the `{{if.*}}` `matches` operator (§6.3.2), and by the `var_compare`
`matches` operator (§6.2). One matcher, three surfaces — no duplicate regex policy anywhere.

### 7. DI registration

As-built, in `NomNomzBot.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`). Most services register by the `I<X>Service`
convention scan; the rest are explicit lines. There are no registries and no compiler.

```csharp
// Explicit singletons
services.AddSingleton<ICooldownManager, CooldownManager>();          // in-memory (§3.11)
services.AddSingleton<ITemplateResolver, TemplateResolver>();
services.AddSingleton<ITemplateHelperValidator, TemplateHelperValidator>();
services.AddSingleton<IChannelBuiltinReplyOverrides, Commands.Builtins.ChannelBuiltinReplyOverridesReader>();

// Explicit scoped
services.AddScoped<IPipelineEngine, PipelineEngine>();
services.AddScoped<IEventResponseExecutor, EventResponseExecutor>();
services.AddScoped<ICommandConfigValidator, CommandConfigValidator>();
services.AddScoped<IPipelineStepReferenceScanner, PipelineStepReferenceScanner>();
services.AddScoped<IBuiltinCommandCatalog, BuiltinCommandCatalog>();
services.AddScoped<IBuiltinCommand, Commands.Builtins.UptimeBuiltin>();   // one line per built-in: lurk, followage, stats, …

// By convention (I<X>Service → <X>Service, scoped)
//   ICommandService, IPipelineService, ITimerManagementService, IEventResponseService, IBuiltinCommandService,
//   IBuiltinReplyService, IScheduledPipelineService, IPipelineTestRunService, IChatTriggerService, ICommandPresetService, …

// Assembly scans — every implementation of the interface, no per-class line
services.AddImplementationsOf<ICommandAction>(infrastructure, ServiceLifetime.Transient);
services.AddImplementationsOf<ICommandCondition>(infrastructure, ServiceLifetime.Transient);
services.AddImplementationsOf<IEventResponsePresenter>(infrastructure, ServiceLifetime.Scoped);

// Background workers (auto-registered by the hosted-worker scan)
//   TimerService (30 s tick), ScheduledPipelineExpiryService (5 s tick), WaitForEventTimeoutSweepWorker
```

`ICommandActionRegistry`, `IConditionEvaluatorRegistry`, `IPipelineCompiler`, `ICommandDispatcher`, `ITemplateEngine`,
`IRegexMatcher`, `ITimerService` and `TimerSchedulerService` are **not registered because they do not exist** (the timer scheduler
is `TimerService`).

**Deployment-profile adapters** (selected by the deployment profile):

| Abstraction | as-built | design intent, unbuilt |
|---|---|---|
| `ICooldownManager` | one in-memory `CooldownManager` in every profile | Redis-backed variant + `CommandCooldownStates` write-through for multi-node |
| `IPipelineCompiler` cache | does not exist | `HybridCache` L1 / L1 + Redis L2 |
| `run_code` executor (`IScriptExecutor`, **owned by sandbox subsystem**) | Jint (self-host); the Wasmtime SaaS adapter is a separate profile binding | — |
| Run-once guard (`IRunOnceGuard`) | `NoOpRunOnceGuard` (single node) / `PostgresRunOnceGuard` (Postgres profile) — `TimerService` and the sweepers use it | — |

### 8. Dependencies (from the stack doc)

- **Newtonsoft.Json** — all `[VC:JSON]` columns (`Aliases`, `TemplateResponses`, `ConfigJson`, `Messages`, `MetadataJson`, `StepLogsJson`, `GraphJsonCache`, `OverridesJson`) and pipeline graph (de)serialization (schema §1.4 + conventions). *(Note: the live code uses `System.Text.Json` for pipeline JSON; this subsystem standardizes on Newtonsoft per the binding convention.)*
- **Microsoft.EntityFrameworkCore 10** (+ Npgsql / Sqlite providers, DI-selected) — persistence via `IApplicationDbContext`/`IUnitOfWork`; EF10 named query filters for soft-delete + tenant.
- **Microsoft.Extensions.Caching.Hybrid** — `IPipelineCompiler` + resolution caches (L1 lite, L1+Redis SaaS).
- **StackExchange.Redis 2.13.17** (transitive, SaaS only) — distributed cooldown + compiler-cache invalidation.
- **System.Threading (`PeriodicTimer`, `Channels`, `RateLimiter`)** — in-box; timer scheduler tick, fire-and-forget dispatch, per-tenant side-effecting-import rate limits.
- **Cronos** (MIT) — only if scheduled timers ever need cron expressions (current model is interval-based; not required for I.1).
- **`IScriptExecutor`** (Wasmtime 44.0.0 SaaS / Jint 4.9.2 lite) — **consumed**, not owned; `run_code` calls it.
- In-box `ILogger` + `[LoggerMessage]` + OpenTelemetry — no Serilog. `Result<T>`, `IEventBus` — existing app primitives.

No new 3rd-party dependency is introduced by this subsystem beyond what the stack doc already accepts.

### 9. Decisions (resolved)

The three cross-cutting decisions this subsystem locks:

1. **`run_code` boundary.** `IScriptExecutor` and the sandbox (`Wasmtime`/`Jint`) are owned by the sandbox-execution subsystem; this spec defines only the `run_code` action surface and the `CodeScript`/`CodeScriptVersion` reads. Capability-broker enforcement (`ICommandConfigValidator` forbidding tenant/credential/url config) is shared and specified here. This is a **dependency on the sandbox-execution subsystem**, not a deferral — the action surface and broker invariant are fully specified above.
2. **JSON library is Newtonsoft.Json.** The binding convention mandates Newtonsoft.Json, so every `[VC:JSON]` converter uses it, overriding the stack doc's serialization preference for System.Text.Json. The live code's `System.Text.Json` pipeline JSON is migrated to Newtonsoft as part of this rebuild (§8).
3. **Built-in catalog identity is code-defined.** `BuiltinKey` strings (`followage`, `uptime`, `shoutout`, …) are defined by `IBuiltinCommand` implementations, never seeded DB rows. Catalog membership is the concrete set of `IBuiltinCommand` classes registered in DI (§7, one `AddScoped` line each), authored alongside the implementation — it is not a schema decision and carries no migration.

### 10. As-built — deferred one-shot pipeline execution

A generic **deferred-execution** primitive: "run pipeline P **once**, T seconds from now, with these variables", durable across a process restart. It is the missing tooling behind timed follow-ups (a Voice-Swap auto-revert, a feather auto-hide, a timed reward). It is deliberately **not** any of the near-neighbours: the `wait` action holds the running pipeline for the delay (occupies a concurrency slot, and the 5-min execution timeout would kill a minutes-long hold); a `Timer` is a recurring interval; a `RedemptionTimer` is a reward-scoped countdown.

**Entity `ScheduledPipelineTask` (H — pipelines, tenant-scoped, no soft-delete).** Columns: `Id`, `BroadcasterId`, `PipelineId` (Guid, the target resolved at schedule time for determinism), `PipelineName string(200)?` (bundle-portable fallback for display; `PipelineId` stays authoritative), `DueAt DateTimeOffset`, `VariablesJson text` (the initial variables, string→string), `TriggeredByUserId string(100)` / `TriggeredByDisplayName string(255)` (carried through so the deferred run keeps its actor), `Status string(20)` (`pending`\|`fired`\|`cancelled`\|`expired`), `DedupeKey string(200)?`, `CreatedAt`, `FiredAt DateTimeOffset?`. Indexes: `(Status, DueAt)` for the sweep; a **partial unique** index on `(BroadcasterId, DedupeKey) WHERE Status = 'pending'` so re-scheduling with a key replaces the one live run and terminal rows may reuse the key. **Lifecycle is a status machine, not a delete** — terminal rows are kept so the sweep's status filter is the natural idempotency guard (a fired row can never fire twice) and a short audit trail survives.

**Service `IScheduledPipelineService`** (Application `Commands.Services`, Infrastructure `Commands`, convention-registered scoped): `ScheduleAsync(broadcasterId, pipelineId, delaySeconds, variables, triggeredBy…, dedupeKey?)` and the name-first `ScheduleByNameAsync(…, pipelineName, …)` (case-insensitive, enabled pipelines only; `NOT_FOUND` when unknown) — both clamp the delay to **[1s, 24h]** and, with a dedupe key, **update the live pending row in place** rather than stacking. `CancelAsync` / `CancelByDedupeKeyAsync` mark `cancelled`; `ListPendingAsync` lists soonest-due first. `FireDueAsync` (the sweeper entry point) marks each due pending task terminal **before** dispatch (crash-safe: a fired row can't re-fire), then dispatches through the pipeline engine with the saved `PipelineId` + variables + actor; a task overdue beyond the **10-minute stale-grace window** is `expired` instead of run (a long-late revert is wrong to fire).

**Sweeper `ScheduledPipelineExpiryService`** (Infrastructure `Commands.Jobs`, `BackgroundService`, auto-registered by the hosted-worker scan): a **5-second** clock-driven tick calling `FireDueAsync` on a fresh DI scope (cross-tenant, mirroring `RedemptionTimerExpiryService`). The first tick after boot **is** the startup sweep — tasks that came due during downtime fire now (or expire if stale).

**Surfaces.** Pipeline action **`schedule_pipeline`** (`ICommandAction`, category `flow`): params `pipeline` (name → tenant id; typed failure if unknown), `delay_seconds` (required, clamped), optional template-resolved `dedupe_key`; it captures the current context variables so the deferred run keeps its context. Script SDK capability **`schedule.pipeline`** (low tier, side-effecting, `custom_code` feature-gated): `NomNomz.api.schedule.pipeline(pipelineName, delaySeconds, variables?, dedupeKey?) → boolean`, routed through the host bridge to `ScheduleByNameAsync` for the caller's tenant — this is what a Voice-Swap script calls to schedule its own revert.

**REST management.** There are **no** `pipelines/scheduled` routes on `PipelinesController`. The only HTTP surface for scheduled tasks is the platform-admin job queue on `AdminController` (`api/v{version:apiVersion}/admin`, policy `IamPermissionKeys.IamManage`):

| Method | Route | Purpose |
|--------|-------|---------|
| GET | `admin/jobs` | every `ScheduledPipelineTask` row across every tenant, newest first, paged (the real queue the sweeper works, never a fabricated one) |
| POST | `admin/jobs/{taskId:guid}/retry` | retries one failed (expired) job: schedules a brand-new due-now row for the same pipeline (the failed row is never mutated); refused when the job succeeded, is still queued, was cancelled, or its pipeline is gone; audited with the acting operator; rate-limited as security-sensitive |

Channel-scoped scheduling is reached through the `schedule_pipeline` action and the `schedule.pipeline` script capability above, and cancellation by dedupe key through `IScheduledPipelineService.CancelByDedupeKeyAsync`; the design's channel-level `GET`/`DELETE …/pipelines/scheduled` routes were not built. The DTO the service returns is `ScheduledPipelineTaskDto` (`Application/Commands/Dtos/ScheduledPipelineTaskDtos.cs`).

### 11. Built-in reply catalogue — every reply editable per channel

Owner directive (2026-09-29): the streamer edits **every** reply of **every** built-in from the dashboard, with the
same control as the system overlay editor — see the default, edit, preview, reset to default. No built-in reply
stays hardcoded. This section **supersedes** the single `CustomResponseTemplate` / `responseTemplate` field of the original
design (one override per built-in, applied to one reply only).

**Slot model.** A *reply slot* is one reply case of one built-in, keyed `(builtinKey, slot)` — e.g. `(sr, added)`,
`(sr, duplicate)`, `(sr, providerunavailable)`, `(sr, notconfigured)` (YouTube has no operator API key; error code `PROVIDER_NOT_CONFIGURED`). Every sentence a built-in (or the chat handler on its behalf) can
send is a slot: success lines, usage lines, refusals, and service errors alike. Each slot is declared once in
`ToneTemplateCatalog` with:
- all five tones (`informative` first — its first line is the shipped default wording);
- its **declared variables** (the values the built-in seeds at runtime, e.g. `user`, `track.name`, `requested.by`).

Constants live in `BuiltinResponseSlots` (one nested class per built-in). Services never return reply text: they
return a typed error code plus data (`Result.ErrorCode` + `ErrorDetail`/typed value); the built-in maps the code to
its slot and composes the reply. Replies not owned by one command use a group key: `system` (the chat handler's own
lines, e.g. `system/permissiondenied`) and `botstatus`.

**Precedence (the only rule — `IBuiltinResponseComposer`).**
1. the channel's override for exactly this `(builtinKey, slot)`;
2. the platform admin's reply for this slot (`PlatformBuiltinReplyDefault`, already per slot — no migration);
3. a random variation of the channel's personality tone for this slot (Informative when the tone has none);
4. the built-in's neutral fallback (a safety net only — every slot ships an Informative line).

The composer looks the channel override up itself (`IChannelBuiltinReplyOverrides`, read from the channel
registry cache). Built-ins no longer thread an override through `BuiltinCommandContext`, so no slot can be
forgotten and no override leaks into a second slot (the old `!lurk` bug).

**Storage.** `ChannelBuiltinCommand.OverridesJson` is
`{ "responses": { "<slot>": "<template>" }, "speakWithTts": true, "cooldownSeconds": 30, "minPermissionLevel": 2 }` on the row for `builtinKey`
(one codec, `BuiltinOverridesJson`; the blob keeps the permission floor as the ladder's numeric value, and `BuiltinCommandDto` converts it to a rung name at the edge; a field is absent when it inherits the default) (group keys
`system`/`botstatus` get a row too; such rows are ignored by the enable/disable list, which walks the code catalogue).
The legacy `{ "responseTemplate": "..." }` is still read: it applies to the built-in's **legacy slots** (the slot
the old field fed — `uptime/live`, `song/playing`, `queue/list`, `sr/added`, `commands/list`, `lurk/lurking` +
`lurk/notlurking`, `accountage/age`, and the other built-ins that passed it) unless that slot has its own entry. The
next write to the row rewrites the legacy value into `responses` and drops `responseTemplate` — the owner's existing
override survives unchanged. No schema migration: the column already exists and the platform table is already per
slot.

**Locked slots.** A reserved data-rights built-in (`IsReserved`, gdpr-crypto.md §9) cannot be overridden by a
channel — its rows show in the catalogue as `isLocked: true`, read-only. The one exception is `forgetme/done`, the
streamer-stylable "clean slate" sentence §9 part 1 names; the mandatory re-entry clause is appended in code and is
never part of any template.

**Validation.** A write runs `ITemplateHelperValidator.Validate(template, TemplateHelperContext.Command,
declaredVariables)`: every `{placeholder}` must be a declared slot variable or a registered template helper valid in
the Command context. Unknown → `VALIDATION_FAILED` naming the placeholder (with a did-you-mean). Max 500 chars (the
platform column's limit). Blank = reset.

**API** (`BuiltinsController`, route base `api/v1/channels/{channelId}/builtins`; replaces `PUT {builtinKey}/response`,
and `BuiltinCommandDto.responseOverride` is removed):

| Method | Route suffix | Body | Response | Gate-2 action |
|---|---|---|---|---|
| GET | `/replies` | — | `StatusResponseDto<IReadOnlyList<BuiltinReplyGroupDto>>` | `commands:read` |
| PUT | `/{builtinKey}/replies/{slot}` | `{ template: string }` | `StatusResponseDto<BuiltinReplyDto>` | `commands:write` |
| DELETE | `/{builtinKey}/replies/{slot}` | — | `StatusResponseDto<BuiltinReplyDto>` (the reset row) | `commands:write` |

```csharp
sealed record BuiltinReplyGroupDto(string BuiltinKey, IReadOnlyList<string> CommandKeys, IReadOnlyList<BuiltinReplyDto> Replies);
sealed record BuiltinReplyDto(string BuiltinKey, string Slot, LocalizedText Label, LocalizedText Description,
    string EffectiveTemplate, string Source /* channel|platform|tone */, string DefaultTemplate,
    IReadOnlyList<string> ToneVariations, IReadOnlyList<BuiltinReplyVariableDto> Variables,
    bool IsOverridden, bool IsLocked);
sealed record BuiltinReplyVariableDto(string Name, LocalizedText Description, string SampleValue);
```
- `DefaultTemplate` = what the slot says with no channel override (platform reply, else the tone's first line).
- `ToneVariations` = the lines the channel's personality picks from (empty when a platform reply replaces them).
- `EffectiveTemplate` = the channel override when set, else `DefaultTemplate`. `Source` names the winning layer.
- Label/description keys: `builtin.reply.<builtinKey>.<slot>.label|.description`; variable keys
  `builtin.reply.var.<name>`. All in `server/i18n/schema-i18n-keys.manifest.json`, en + nl in the dashboard's
  `strings_builtin_replies*.xml`. `SampleValue` is a fixed English-neutral example (a name, a number, a track) the
  preview substitutes; it is data, not UI copy.

**Dashboard.** Commands page → each built-in row gets **Edit replies** (outline). It opens the built-in's reply
editor: one card per slot showing the label, description, the effective text, and an *Overridden* badge when the
channel has its own text. **Edit** (ghost) expands the slot inline: a textarea, the variable chips (click inserts
`{name}` at the end), a live preview that fills the variables with their sample values, then **Save** (the one
primary action of that slot) and **Cancel** (ghost). **Reset to default** is a destructive-ghost action shown only
when overridden; it asks for confirmation, then DELETEs and shows the default again. Locked slots render read-only
with a lock note. Reply groups that are not commands (`system`, `botstatus`) are reachable from a **Bot replies**
row at the end of the built-in list.

### 12. Binding targets — a command or a pipeline (proposal, 2026-10-19)

Owner words, Stoney 2026-10-19, verbatim: "Oh and why can't I select a command directly instead of a pipeline that calls a single command? Quite useless cpu cycles"

Related owner rule (`action-reach.md`, Stoney 2026-10-13), verbatim: "every action must be reachable form any place if the user desires this, that is why we have an SDK, it must all be exposed everywhere a user can create actions and reactions".

#### 12.1 Decision (proposed)

Every place that says "what runs" holds ONE target: `{ kind: "command" | "pipeline", id }`. It is one shared type on the server and one shared picker in the dashboard, not a second column per surface. A `command` target runs the command directly, with no wrapper pipeline. A `pipeline` target behaves exactly as today. Every action stays reachable everywhere (`action-reach.md`): a surface that can run a pipeline can run a command.

#### 12.2 Ledger — what each surface can target today (read 2026-10-19)

| Surface | Targets today | Server | Dashboard |
|---|---|---|---|
| Chat command (`!name`) | the command row itself: tier `template` (reply text), `pipeline` or `code` (one bound pipeline), or a code-defined built-in | `ChatMessageHandler.cs:270` (built-in), `:466-530` (pipeline-bound), `Command.PipelineId` `Command.cs:74` | `CommandEditor.vue:226` |
| Reward redemption | pipeline only (`Reward.PipelineId`), then inline `Response`, then the generic event response | `Reward.cs:109`, `RewardRedeemedHandler.cs:140-175` | `RewardEditDialog.vue:346` |
| Timer | pipeline only, else a chat message | `Timer.cs:42`, `TimerService.cs:186` | `TimerEditor.vue` (picker line not checked) |
| Event response | `pipeline` mode only (modes: `none`, chat, widget, `pipeline`) | `EventResponse.cs:49`, `EventResponseExecutor.cs:31-32` | `EventResponseEditor.vue:171` |
| Chat trigger (phrase match) | pipeline only | `ChatTrigger.cs:46`, `ChatMessageHandler.cs:1274-1305` | `ChatTriggerEditor.vue:135` |
| Scheduled one-shot | pipeline only | `ScheduledPipelineTask.cs:40`, `ScheduledPipelineDispatcher.cs:144` | not checked |
| Giveaway prize | pipeline only | `GiveawayFulfillment.cs:154` | `GiveawayDialog.vue:339` |
| Catalog item (economy) | pipeline only | `CatalogItem.PipelineId` | `CatalogDialog.vue:236` |
| Automation API invoke (tokens) | pipeline only; a token may pin `AllowedPipelineIds`. `GET /automation/v1/commands` lists commands but `POST /invoke` cannot run one | `AutomationCommandService.cs:120-152`, `AutomationApiToken.cs:49` | `CreateTokenDialog.vue:100` |
| Stream Deck keys | one auto-made single-action pipeline per action type, named by the action type | `AutomationPairingService.cs:447-509` | n/a |
| Voice trigger | runs nothing itself: it publishes `VoiceTriggerFiredEvent` to widgets | `VoiceTriggerService.cs:281`, `VoiceTriggerWidgetEventHandler.cs:28` | `voice-triggers/` |
| Widget actions | any registered action directly (`NomNomz.actions.invoke`) | `WidgetActionService.cs` (per `action-reach.md`) | n/a |
| Code scripts (SDK) | any registered action directly (`NomNomz.api.actions.invoke`) | `JintScriptExecutor.cs:172-181` (per `action-reach.md`) | n/a |
| Pipeline step "run command" | does not exist: no `run_command` action in the live `PipelineSteps` table or the action list | §6.1 | n/a |
| Hotkeys | no hotkey binding in the domain or application layer (grep, 0 hits) | n/a | n/a |

Shared dashboard control: `components/layout/ReplyModeField.vue` (`v-model:pipeline-id`, create-in-place) serves four surfaces (command, reward, event response, chat trigger). `CatalogDialog.vue`, `GiveawayDialog.vue` and `CreateTokenDialog.vue` hand-roll their own pipeline `Select`. Both forms move to the one target picker, with a guard test against the hand-written form.

#### 12.3 How a command runs today

- Chat path: the dispatcher resolves the command, checks permission and cooldown, builds variables from the chat event (`BuildInitialVariables`, `ChatMessageHandler.cs:486`), sets `user.role` to the effective role (`:487`), then calls `IPipelineEngine.ExecuteAsync` with the command's `PipelineGraphJson` (`:490-515`). A `template` command picks a reply instead. A built-in runs through `IBuiltinCommand.ExecuteAsync` with a `BuiltinCommandContext` (`:345`).
- A command owns its own pipeline (`Command.PipelineId`). A direct command target does not remove the engine call. It removes the wrapper pipeline and its extra row.
- `ICommandService.ExecuteAsync(broadcasterId, commandName, userId, input)` (`CommandService.cs:442`) is a partial non-chat path. It runs only the pipeline tiers, returns template text without sending it, ignores built-ins, sets no `user.role`, and has no caller in `server/src` (grep, 2026-10-19). It is the seed of the direct runner; the gaps need closing.

#### 12.4 Live counts (Postgres, SELECT only, 2026-10-19)

"One step" = the cached graph (`Pipelines.GraphJsonCache`, shape `{"steps":[...]}`) has exactly one top-level step. 174 live pipelines have a graph but no `PipelineSteps` rows, so the graph is the correct source.

| Binding | Rows in table | Bound to a pipeline | One-step | Empty graph | Multi-step |
|---|---|---|---|---|---|
| `Commands.PipelineId` | 214 | 123 | 51 | 28 | 44 |
| `EventResponses.PipelineId` | 1462 | 90 | 2 | 0 | 88 |
| `Rewards.PipelineId` | 107 | 19 | 2 | 2 | 15 |
| `Timers` / `ChatTriggers` / `CatalogItems` / `ScheduledPipelineTasks` / `PipelineTriggers` | 6 / 4 / 1 / 0 / 0 | 0 | 0 | 0 | 0 |

One-step pipelines by action: commands `run_code` 40, `play_sound` 5, `playlist_add` 3, `song_wrong` 2, `song_ban` 1; event responses `clear_viewer_data` 2; rewards `play_sound` 1, `run_code` 1. Commands by tier: `template` 88, `pipeline` 107, `code` 19. Pipelines by `TriggerKind`: `manual` 122 (116 one-step), `command` 99 (26 one-step), `event` 103 (2 one-step).

Reading: no live step "calls a command" (no such action exists). The real wrappers are one-action pipelines: 51 behind commands, and 116 manual pipelines (what binds them is not checked). Rewards and event responses mostly bind multi-step pipelines today.

#### 12.5 Direct command run — the synthetic invocation context

A command run outside chat takes an `InvocationContext` built by the caller:

| Field | Source for a non-chat trigger |
|---|---|
| `who` | the user the trigger names (reward redeemer, event actor, chat-trigger sender); else the channel's bot identity as a system invoker; the Automation API uses the token as invoker (`TriggeredByUserId = TokenId`, as today in `AutomationCommandService.cs`) |
| `args` | the surface's text (reward user input, trigger message, API `Args`); else empty |
| `trigger.source` | `reward`, `timer`, `event`, `chat_trigger`, `automation`, `schedule` (the Automation path already sets this variable) |
| `user.role` | the invoker's effective role, resolved as chat does; for a system invoker, the broadcaster role |
| permission and cooldown | skipped on a direct run (12.7) |
| reply routing | `send_reply` has no message to reply to outside chat; it falls back to `send_message` |

One runner (`ICommandInvoker`, replacing the unused `CommandService.ExecuteAsync`) builds the context and calls the engine, the template reply or the built-in. Every surface calls this runner. None re-implements the chat path.

#### 12.6 Migration of existing wrapper pipelines

1. Select candidates by script: a pipeline is a wrapper when a surface binds it, it has exactly one top-level step, it is not customized (its `PlatformSourceHash` equals the seeded hash, or for auto-made Stream Deck pipelines the name equals the action type), and nothing else references it (`PipelineStepReferenceScanner`).
2. Add the `kind` column first with default `pipeline`, in both migration sets (Postgres and SQLite), so old clients keep working.
3. A wrapper in the safe set is rebound to `{ kind: "command", id }` when its one step is the logic of a command. The command keeps its own pipeline.
4. A customized wrapper (edited name, edited step config, description, extra triggers, hash mismatch) is kept as it is. Its binding stays `{ kind: "pipeline" }`. The dashboard offers "Run the command directly" as an explicit per-binding action with a preview.
5. The job writes a report (N of M rebound, N kept, reason per kept row, old pipeline id per rebound row) and never deletes a pipeline row.

#### 12.7 Decisions (built: `ICommandInvoker`, `BindingTarget`, `TargetPicker`, automation `AllowedTargets`, the wrapper migration)

Decided by Stoney (2026-10-19): a direct run skips cooldown and permission; three target kinds (command, pipeline, action), so single-action wrappers also go; a reply-text command sends its reply in the bot voice and honors its TTS flag; one allowed-targets list on automation tokens, existing tokens migrated in place so they keep working.
Decided by Arc (taken overnight so the build does not stop; Stoney has not overruled): a trigger with no human runs as the channel's bot identity with the broadcaster role; built-in commands are selectable targets; deleting or disabling a bound command is blocked with a blast-radius list.

- `AutomationTargetDto` stays a thin adapter over `BindingTarget` (it carries `Kind` as a string; `BindingTarget.Kind` serializes as an integer on every other surface). A string-enum converter on all surfaces would be a cross-surface wire migration; not done.
- Scheduled tasks gain their direct target through the `schedule_pipeline` pipeline action (no REST route exists); the Timer DTO carries `target`.

## pipeline-control-flow

> **Why.** Pipelines today are linear-with-per-step-conditions: there's `If/Else` (condition + `{{if.*}}`), a `stop`, and an *unweighted* `random`. The four power-user constructs every serious bot has are missing: **multi-case `switch`**, **loops**, **calling another pipeline** (reuse), and **weighted random** selection. This spec adds them by making `PipelineStep` a **tree** (block steps own child steps) and adding the constructs as block-kinds + actions — **bounded** (iteration / recursion / total-action / runtime caps) so any combination always terminates. This is the foundation that turns pipelines into real automation and makes the Automation API's "run any pipeline" far more useful.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **`PipelineStep` becomes a tree.** Add `BlockKind` + `BlockConfigJson` (`ParentStepId` already exists). A null `BlockKind` = a leaf **action** step (today's behavior). A non-null `BlockKind` (`if`/`switch`/`switch_case`/`loop`/`random_branch`/`random_case`) is a **block** that owns ordered child steps. The engine walks the tree depth-first; leaf actions execute via the existing `ICommandAction` path. **One nesting model:** the pre-existing `PipelineStep.Branch` (`then`/`else`) is **folded in** — it is now simply the slot a child occupies under an `if` block; the legacy if/else nesting is not a second model. (no-backwards-compat: clean structural extension.) |
| D2 | **`if` / `switch`** — binary branching is an **`if`** block (condition in `BlockConfigJson`) whose children carry the existing `Branch` (`then`/`else`) slot. Multi-case is a **`switch`** block: it evaluates a value (template) against ordered `switch_case` children (each a match value + comparison reusing the §6.2 condition operators) plus an optional default; the **first** matching case's children run, then control leaves the switch. |
| D3 | **`loop`** — a `loop` block runs its children repeatedly per `Mode`: **`foreach`** (iterate a list var — CSV or JSON array — binding `{{loop.item}}`/`{{loop.index}}`), **`repeat`** (a fixed count), **`while`** (a condition, re-evaluated each pass). Bounded by **`MaxIterations`** (tier-scaled hard ceiling). **`break`** exits the enclosing loop; **`continue`** skips to the next iteration. |
| D4 | **`run_pipeline`** — an action that invokes another of the channel's pipelines: **`inline`** (runs within the current run — shares the variable bag, merged on return) or **`detached`** (an independent run with its own context; optional `Wait`). Args via a template list. Bounded by **`MaxRecursionDepth`** (`PipelineEngine.MaxRecursionDepth`, 8): a pipeline that calls itself (directly or in a cycle) is stopped **at run time** by this depth cap — the call fails `max_recursion_depth_exceeded`. There is **no static cycle detection**; nothing rejects a self-calling pipeline at save time. |
| D5 | **`random_branch`** — a block whose `random_case` children each carry a `Weight` (decimal, auto-normalized); exactly **one** case's children run, chosen by weighted random using `Random.Shared` (not a CSPRNG; the engine takes an injectable random source so tests can seed it). Generalizes the unweighted `random` condition / `random_response`. |
| D6 | **Global termination budget — every run is bounded.** Each execution carries `MaxTotalActions`, `MaxRecursionDepth`, `MaxIterations` (per loop), and `MaxRuntime` (tier-scaled, safe baseline + headroom). Exceeding any cap **aborts the run cleanly** (typed result, journaled) — so no loop/recursion/switch combination can hang or run away. Per the bounded-and-allow rule. |
| D7 | **Schema:** extend **H.2 `PipelineStep`** (`ParentStepId`/`BlockKind`/`BlockConfigJson`) — no new table. New actions `run_pipeline`, `break`, `continue`; new block-kinds. No new role keys (editing the tree is `pipelines:write`). |

### 1. Entities (schema delta)

Extend **`PipelineStep` (H.2)** — the only schema change:

| Table | Schema ref | Change | Fields (type) |
|---|---|---|---|
| **`PipelineStep`** | **H.2 (columns add)** | add | `BlockKind string(20)?` **[VC:enum]** (`if`\|`switch`\|`switch_case`\|`loop`\|`random_branch`\|`random_case`; null = leaf action step). `BlockConfigJson text?` **[VC:JSON]** (block params: `if`/`while` condition; switch value/case-match + comparison; loop mode/list-var/count; case weight). The existing `Order` becomes **order within the parent**. |

`ParentStepId` (self-FK) and `Branch` (`then`\|`else`) **already exist** (the legacy if/else nesting); they are reused — `ParentStepId` is the tree edge and `Branch` is the slot a child takes under an `if` block. A leaf action step keeps its existing columns (`ActionType`, `ConfigJson`, the per-step `condition` via H.3). No new table; no per-run state table (loop/recursion counters are in-memory per run).

### 2. Domain events

None. Control flow is internal to a pipeline run; the run is already recorded (`PipelineExecution` / `CommandLogEntry`). A budget-abort sets the execution's outcome to `aborted_budget` with the cap that tripped.

### 3. Engine & service deltas (`commands-pipelines.md`)

No new top-level interface — the existing `IPipelineEngine.ExecuteAsync(PipelineRequest)` gains **tree execution** with the §0 caps.

```csharp
// Engine behavior (extends IPipelineEngine — commands-pipelines §3.3):
//  • Walk PipelineStep depth-first by (ParentStepId, Order). Leaf (BlockKind=null) → ICommandAction.ExecuteAsync.
//  • switch       → evaluate value, run the first matching switch_case's children (else default), then continue.
//  • loop         → run children per Mode; bind {{loop.item}}/{{loop.index}}/{{loop.count}}; honor break/continue;
//                   hard-stop at MaxIterations.
//  • random_branch→ pick one random_case by normalized Weight (Random.Shared), run its children.
//  • run_pipeline → inline (same ExecutionContext, depth+1) or detached (new run); reject when depth > MaxRecursionDepth.
//  • Every executed leaf decrements the run's action budget; budget/runtime/depth breach → ExecutionOutcome.AbortedBudget.

public sealed record PipelineExecutionLimits(int MaxTotalActions, int MaxRecursionDepth, int MaxIterations, TimeSpan MaxRuntime); // tier-scaled
```

**No static tree validation exists.** Saving a pipeline runs only the generic graph validation (`ICommandConfigValidator.ValidatePipelineAsync`); nothing checks that block steps carry legal child kinds (`switch`→`switch_case`, `random_branch`→`random_case` with weights, `loop` with a valid `Mode`), that `run_pipeline` targets resolve, or that the call graph has no cycle. Runaway shapes are caught only at run time by the §0 caps (D4 depth cap, D3 iteration cap, D6 budget).

### 4. Pipeline actions, block-kinds, template vars

**New actions** (`ICommandAction`, §3.13):

| Action `Type` | Parameters | Behavior |
|---|---|---|
| **`run_pipeline`** | `{ string Pipeline (id/name), string Mode (inline\|detached), IReadOnlyList<string>? Args, bool Wait }` | invoke another pipeline; depth-capped (D4). |
| **`break`** | — | exit the enclosing `loop` (no-op outside a loop). |
| **`continue`** | — | skip to the enclosing loop's next iteration. |

**New block-kinds** (`PipelineStep.BlockKind`, configured via the editor, not standalone actions): `if` (then/else via the existing `Branch` slot), `switch` + `switch_case`, `loop`, `random_branch` + `random_case` (D2/D3/D5).

**New template vars:** `{{loop.item}}`, `{{loop.index}}` (0-based), `{{loop.count}}` — scoped to the enclosing loop block, resolved from the run bag (no I/O). There is **no** `{{switch.value}}`: the engine evaluates the switch value internally and does not seed it into the run bag.

### 5. REST surface

**None.** The step tree is part of the pipeline definition — created/edited through the existing `commands-pipelines.md` pipeline CRUD (`pipelines:write`); No new endpoints, no new Gate-2 keys.

### 6. DI & testing

The new actions (`run_pipeline`/`break`/`continue`) auto-discover into the pipeline action registry (`commands-pipelines.md`); the engine tree-walk + caps live in the existing engine; `PipelineExecutionLimits` resolves tier-scaled from config. No new module DI beyond registering the three actions.

**Tests (prove behavior):** a `switch` runs only the first matching case (and the default when none match), never two; a `foreach` over a 3-item list runs its body 3× with `{{loop.index}}` = 0/1/2 and `{{loop.item}}` bound, and `break` stops it early while `continue` skips an iteration; a `while` that never falsifies is **hard-stopped at `MaxIterations`** with outcome `aborted_budget` (not a hang); `repeat N` runs exactly N times; `random_branch` over cases weighted 1/1/2 selects case C ~50% across many seeded runs (distribution within tolerance, via the seedable random source); `run_pipeline inline` shares and merges variables into the caller while `detached` does not; a pipeline that calls itself is **not** rejected at save time (no static cycle check) and aborts at run time at `MaxRecursionDepth`; a tree whose total executed actions would exceed `MaxTotalActions` aborts cleanly mid-run and journals the cap that tripped.

### 7. Decisions (resolved)

`PipelineStep` tree via `ParentStepId`/`BlockKind`/`BlockConfigJson` (D1); `switch`/`switch_case` + default = multi-case incl. if/else (D2); `loop` foreach/repeat/while with `break`/`continue`, iteration-capped (D3); `run_pipeline` inline/detached, recursion-depth-capped (D4); weighted `random_branch`/`random_case` via `Random.Shared` (D5); global per-run termination budget aborts runaways cleanly (D6); schema delta = H.2 `PipelineStep` columns + three actions + block-kinds, no new table/endpoints/roles (D7).

## pipeline-tree-and-editor

**Status:** Design spec with the as-built status marked per primitive (§3.0) and per editor feature (§4.0). Code written from a part marked **unbuilt** should compile first-try; the built parts are already in the tree.
**Extends:** `pipeline-control-flow.md` (D1–D7: `PipelineStep` tree, `if`/`switch`/`loop`/`random_branch`/`run_pipeline`,
termination budget) and `commands-pipelines.md` (engine, actions §6.1, conditions §6.2, templates §6.3, §10 deferred
one-shot scheduling). **This spec does not redefine anything already decided there** — it adds condition TREES, N
triggers per pipeline, wait-for-event/resume-later persisted runs, sub-pipeline args+return, execution caps for the
new constructs, the primitive set that closes the old-bot gap list, and the block-list editor.
cases — all mapped below), `PRODUCT-ALIGNMENT.md` D1–D12, `SHORTCOMINGS-EXECUTION-PLAN.md` binding rule 4 (the consequence-visibility rule quoted in §4.6).
enable`; explicit types — never `var`; async all the way; `Result<T>`; Repository + `IUnitOfWork`; UUIDv7 `Guid` PKs;
`BroadcasterId Guid` tenant scope; Newtonsoft.Json.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| E1 | **N triggers per pipeline.** `Pipeline` gains a child table `PipelineTrigger` (was: one `TriggerKind` enum column on `Pipeline`). A pipeline has 1..N trigger rows, each independently a `command`\|`event`\|`timer`\|`manual`\|`webhook` binding. Fixes gap #17 (Fight/Hug alias hack). |
| E2 | **Boolean condition TREE.** `PipelineStepCondition` (H.3, flat list ANDed today) becomes a **tree** via a new self-FK `ParentConditionId` + `GroupOp` (`and`\|`or`) on group nodes and `Negate` on leaves (already exists). A branch's gate is the root condition-tree node. Fixes gap #1. |
| E3 | **Wait-for-event / resume-later.** New action **`wait_for_event`** suspends the *current run* until a matching event arrives or a timeout elapses; the run's full state (variable bag, tree position, loop/switch cursors) persists to a new table `PipelineRunState` so a run survives process restart. Fixes gap #2 and can't-be-generic #3 (Lucky Feather two-hop chain becomes one long-lived run). |
| E4 | **Sub-pipeline arguments + return value.** `run_pipeline` (control-flow D4) gains typed **named** args (already `IReadOnlyList<string> Args`, positional — this spec adds name binding) and a **return value**: the callee's `return_value` action sets a value the caller receives into `{{call.result}}`. |
| E5 | **Recursion depth limit** already capped by `MaxRecursionDepth` (control-flow D4/D6) — this spec sets the concrete default (**8**) and the **static-cycle validation rule** for the new call graph incl. `wait_for_event`-suspended calls. |
| E6 | **Loop execution caps** already capped by `MaxIterations`/`MaxRuntime` (control-flow D6) — this spec adds the **per-iteration wait duration from loop state** (template arithmetic, gap #6) and **loop timeout guard** distinct from the whole-run `MaxRuntime` (a loop can be capped tighter than the run). |
| E7 | **Primitive set closes all 22 gap-list items** (§3) — no bespoke block anywhere; every old-bot behaviour (§2) is expressed by composing E1–E6 + the existing control-flow/action/condition/template surface. |
| E8 | **Editor = nested block list**, drag reorder + drag into/out of branches, condition-tree sub-editor, consequence/blast-radius panel wired in from day one (§4) — not a node graph. |
| E9 | **Migration.** Flat legacy pipelines (`Branch` then/else only, `PipelineStepCondition` flat-AND list, `Pipeline.TriggerKind` single column) upcast losslessly into the tree model at read time via a **compatibility view**, and are rewritten to native tree rows on first save by the new editor (§6). Older-client saves (pre-tree client) are rejected at the API boundary once the tree columns are non-null-defaulted (§6.3) — never silently downgraded. |

### 1. Data model — the tree

#### 1.1 `PipelineStep` (H.2) — unchanged shape, reused as designed in `pipeline-control-flow.md` D1/D7

No new columns beyond control-flow's `BlockKind`/`BlockConfigJson`. This spec adds two **new block-kinds** to the
enum already declared open-ended there (`if`\|`switch`\|`switch_case`\|`loop`\|`random_branch`\|`random_case`):

| New `BlockKind` | `BlockConfigJson` shape | Semantics |
|---|---|---|
| `try` | `{}` | owns two child slots via `Branch`: `body` (`then` slot, reused) and `catch` (`else` slot, reused) — see §5.1 |
| `detached_step` | `{}` | wraps exactly one leaf action child; the engine dispatches that one action fire-and-forget instead of the whole block (§3, gap #14) |

`if`'s `BlockConfigJson` condition field (today: a single `PipelineStepCondition` id) becomes **a pointer to a
condition-tree root** (§1.2) — same column, richer payload. No breaking rename.

#### 1.2 `PipelineStepCondition` (H.3) — becomes a tree (E2)

| Table | Schema ref | Change | Fields (type) |
|---|---|---|---|
| **`PipelineStepCondition`** | H.3 (columns add) | add | `ParentConditionId Guid?` (self-FK; null = root of this step's condition tree). `GroupOp string(3)?` **[VC:enum]** (`and`\|`or`; set only on a **group node** — a row with children and no `ConditionType`). `Order int` (already exists — order within parent). |

A condition-tree **node** is either:
- **Leaf** — `ConditionType` set (`user_role`\|`random`\|`var_compare`\|`cooldown`, unchanged from §6.2 of
  `commands-pipelines.md`), `GroupOp` null, no children. `Negate` (existing column) inverts it.
- **Group** — `ConditionType` null, `GroupOp` set, 1..N children (leaves or nested groups) ordered by `Order`.
  `Negate` on a group inverts the group's combined result (gives `NOT (...)` without a third `GroupOp` value).

Evaluation: post-order — evaluate every child, combine by `GroupOp` (`and`=all true, `or`=any true), apply `Negate`.
**`(A and B) or (C and not D)`** = root `or` group → child 1: `and` group {leaf A, leaf B} → child 2: `and` group
{leaf C, leaf D with `Negate=true`}. Arbitrary depth, no cap beyond the existing tree-depth validation
(`ValidateAsync` in control-flow D2/§3, reused here — a condition tree depth > 6 is rejected, `condition_tree_too_deep`,
matching the §6.3 template recursion-depth-8 convention minus 2 for headroom).

A **leaf-only step keeps working unmodified** — a step with one `ConditionType` row and no `ParentConditionId` is a
1-node tree; this is exactly today's flat-AND-list shape when several leaves share `ParentConditionId=null` with an
implicit `GroupOp=and` root synthesized at read time for legacy rows (§6.1).

#### 1.3 `PipelineTrigger` (NET-NEW, E1)

| Table | Schema ref | Change | Fields (type) |
|---|---|---|---|
| **`PipelineTrigger`** | H — new child of H.1 | add table | `Id Guid` PK; `PipelineId Guid` FK→Pipelines; `BroadcasterId Guid`; `Kind string(20)` **[VC:enum]** `command`\|`event`\|`timer`\|`manual`\|`webhook`; `Order int` (display order, unique `(PipelineId,Order)`); `ConfigJson Dictionary<string,object?>` **[VC:JSON]** — kind-specific: `command` → `{ string Name, List<string>? Aliases, string PrefixMode, string? CustomPrefix, string MatchMode, string? MatchPattern }` (mirrors `Command`'s own trigger columns — a pipeline-tier command's `N` trigger phrases live here, not on `Commands`, closing gap #17 without a code-level alias hack); `event` → `{ string EventType }`; `timer` → `{ Guid TimerId }`; `webhook` → `{ Guid EndpointId }`; `manual` → `{}`; `IsEnabled bool`. |

`Pipeline.TriggerKind` (H.1) is **deprecated in place, not dropped** — kept as a **denormalized summary** column
(`"command"` when all triggers are `command`, `"mixed"` when triggers span kinds) for list-view display only; the
`PipelineTrigger` rows are truth. Migration §6.1.

A **T2/T3 `Command`** (per `commands-pipelines.md` §1 `Command.PipelineId`) still owns its **own** single trigger
phrase row directly on `Command` (`Name`/`Aliases`/`PrefixMode`/`MatchMode`) — that path is unchanged. `PipelineTrigger`
is for pipelines that are **not** wrapped by exactly one `Command` row: a pipeline fired by several independent chat
phrases (Fight+Hit), or by a mix of a command **and** an event **and** a timer, registers each as its own
`PipelineTrigger`. **Rule (avoids double-registration):** when a `Command.PipelineId` points at a pipeline, the
dispatcher's chat-trigger resolution goes through `ICommandService.ResolveAsync` (`commands-pipelines.md` §3.2.1) as
today; `PipelineTrigger` rows of `Kind=command` are a **second, independent** registration path used only when a
pipeline has no wrapping `Command` (a bare multi-trigger pipeline, e.g. authored straight from the pipeline editor
without a Commands-list entry). The editor enforces this at save: a pipeline cannot carry both a wrapping `Command`
and its own `Kind=command` `PipelineTrigger` rows (`ambiguous_trigger_ownership`).

#### 1.4 `PipelineRunState` (NET-NEW, E3 — persisted long-lived runs)

| Table | Schema ref | Change | Fields (type) |
|---|---|---|---|
| **`PipelineRunState`** | H — new, tenant-scoped, no soft-delete | add table | `Id Guid` PK (= the run's `ExecutionId`, matches `PipelineExecution.Id`-adjacent — see below); `BroadcasterId Guid`; `PipelineId Guid`; `Status string(20)` **[VC:enum]** `running`\|`suspended`\|`completed`\|`failed`\|`cancelled`\|`expired`; `SuspendedAtStepId Guid?` (the `wait_for_event` step currently blocking); `WaitingForEventType string(100)?`; `WaitingForMatchJson Dictionary<string,object?>?` **[VC:JSON]** (correlation predicate, e.g. `{ "payload.RewardId": "{{trigger.RewardId}}" }` resolved at suspend time into literal values — never re-templated at resume, so a later unrelated event with the same shape can't accidentally resolve a stale token); `ResumeDeadline DateTimeOffset?` (suspend timeout); `VariablesJson Dictionary<string,string>` **[VC:JSON]** (the run's full variable bag at suspend time); `LoopCursorsJson List<LoopCursor>?` **[VC:JSON]** (`{ StepId, Mode, Index, ListSnapshot? }` per currently-open loop, innermost last — lets a resumed run re-enter the right loop iteration); `CallStackJson List<CallFrame>?` **[VC:JSON]** (`{ PipelineId, ReturnStepId, CallerRunStateId }` per open `run_pipeline inline` frame — supports suspending **inside** a called sub-pipeline); `TriggeredByUserId Guid`; `TriggeredByDisplayName string(255)`; `CreatedAt`; `SuspendedAt DateTimeOffset?`; `ResumedAt DateTimeOffset?`; `CompletedAt DateTimeOffset?`. Indexes: `(Status, ResumeDeadline)` for the timeout sweep; `(BroadcasterId, WaitingForEventType, Status)` for event-match lookup. |

A run that never hits `wait_for_event` **never gets a `PipelineRunState` row** — it executes exactly as today
(in-memory, fire-and-forget, `PipelineExecution` append-only log at the end). `PipelineRunState` is created **only**
the first time a run suspends, and is the durable resume point; `PipelineExecution` (H.4) remains the append-only
audit log and gets one terminal row per run **regardless** of how many suspend/resume cycles it went through
(`StepLogsJson` accumulates across resumes, capped as today).

#### 1.5 Migration losslessness (E9) — see full detail in §6

The three additive changes (E1 trigger table, E2 condition-tree columns, E3 run-state table) are **all additive
columns/tables** — no column is removed or retyped, so every existing `Pipeline`/`PipelineStep`/`PipelineStepCondition`/
`Command` row keeps working unmodified until touched by the new editor. §6 gives the exact upcast.

### 2. Execution semantics

#### 2.1 Evaluation order

Unchanged from `pipeline-control-flow.md` §3: depth-first walk of `PipelineStep` by `(ParentStepId, Order)`. This
spec's additions plug into the same walk:
- An `if` step's condition-tree root (§1.2) is evaluated **before** descending into `then`/`else` children — same
  point in the walk where the old single-`PipelineStepCondition` check happened, just richer.
- `try` (§1.1) walks its `body` (`then` slot) children; on any child's `ActionResult.Success=false` or an unhandled
  exception, it **stops the body** and walks `catch` (`else` slot) children instead, then continues past the `try`
  block. A `try` with no `catch` children behaves as "swallow the failure, continue past the block" (still logs
  `PipelineStepFailedEvent`).
- `detached_step` dispatches its single child action via `Task.Run` scoped to a background-tracked handle (not
  awaited), immediately continues to the next sibling. The detached action's own failures are logged
  (`PipelineStepFailedEvent`) but never fail the parent run and are never awaited by it.
- `wait_for_event` (§2.3) is a **leaf action** that, when reached, either resolves immediately (a matching event is
  already queued — see §2.3.2) or suspends the run.

#### 2.2 Variable scopes

Four scopes, each backed by an existing or newly-named store — **no new storage mechanism**, this section just names
the ladder so pipeline authors and the engine agree on lookup order and lifetime:

| Scope | Backing | Lifetime | Template namespace |
|---|---|---|---|
| **Run** | `ActionContext.Variables` (in-memory bag; persisted into `PipelineRunState.VariablesJson` only across a suspend) | one execution (incl. all its suspend/resume cycles and its `inline` sub-pipeline calls, which **share** this bag — control-flow D4) | unnamespaced `{{myvar}}` (author `set_variable` keys) + the seeded `user.*`/`channel.*`/`stream.*`/`args.*`/`loop.*`/`call.*` namespaces |
| **User** | `ViewerDatum` (G.14, `per-viewer-data.md`) via `set_viewer_data`/`adjust_viewer_data` | forever (per broadcaster+viewer), until explicitly overwritten or GDPR-erased | not template-namespaced directly — read back via a fresh `set_viewer_data`-adjacent lookup action into a run variable (existing actions, §6.1 of `commands-pipelines.md`) |
| **Channel** | `NamedCounter` (G.4) via `set_counter`/`adjust_counter` | forever (per broadcaster), until explicitly overwritten | `{{count.<name>}}` |
| **Global** | none — **deliberately not offered.** A cross-channel variable would violate tenant isolation (every table is `BroadcasterId`-scoped by design, `platform-conventions.md`). "Global" in old-bot terms (e.g. a bot-wide setting) is config, not a pipeline variable — authors needing cross-channel state use `run_pipeline` against a shared pipeline definition template, not a shared variable. |

A `run_pipeline detached` call gets a **fresh Run scope** (new `ActionContext.Variables`, seeded only from `Args`,
per control-flow D4) — it cannot read the caller's Run-scope variables, only User/Channel scope and its own args.
`inline` calls **share** the caller's Run scope (existing behavior, unchanged) plus receive `Args` bound into named
parameters (§2.5).

#### 2.3 Wait-for-event / resume-later (E3)

**New action `wait_for_event`:**

| Action `Type` | Parameters | Behavior |
|---|---|---|
| `wait_for_event` | `{ string EventType, Dictionary<string,string>? MatchOn, int TimeoutSeconds, string? OnTimeout (continue\|abort) }` | suspends the run until a matching event fires or `TimeoutSeconds` elapses (max 24h, same clamp as §10 scheduling) |

##### 2.3.1 Suspend

When the engine reaches a `wait_for_event` step in a run that has not already resolved a matching queued event
(§2.3.2): it **resolves `MatchOn`'s templated values against the current Run scope immediately** (so `{{trigger.RewardId}}`
captured at suspend time, never re-evaluated later against a different context), snapshots the run (`VariablesJson`,
`LoopCursorsJson` for every currently-open loop the walk is inside, `CallStackJson` for every open `inline` frame),
upserts a `PipelineRunState` row (`Status=suspended`, `SuspendedAtStepId`=this step, `WaitingForEventType`,
`WaitingForMatchJson`=the resolved literal values, `ResumeDeadline = now + TimeoutSeconds`), and **releases the
concurrency slot** the run was holding (`IPipelineEngine.GetActiveCountForChannel` — a suspended run does not count
against the channel's active-run cap, unlike `wait`'s in-memory hold per `commands-pipelines.md` §10's own rationale
for why `wait` can't do this job).

##### 2.3.2 Resume

**Resume trigger — the same event bus every `EventResponse`/EventSub translator already publishes to
(`IEventBus`, `platform-conventions.md`).** A new `PipelineRunResumeListener` (Infrastructure, hosted, subscribes to
`IEventBus`) checks every published event against `(BroadcasterId, EventType, Status=suspended)` rows; for each
candidate row it string/value-matches the event's fields against `WaitingForMatchJson` (same `IValuePredicate`
equality comparator as §6.2's `var_compare` — exact match per key, all keys must match). On a match: loads the
`PipelineRunState`, restores `Variables`/loop cursors/call stack into a fresh `ActionContext`, re-admits the run
through the **normal concurrency gate** (a resume can be deferred by admission control same as a fresh run — resume
is not exempt from `MaxTotalActions`/`MaxRuntime`, which both **continue accumulating from where they left off**,
persisted alongside the snapshot), marks the row `Status=running`, `ResumedAt=now`, and continues the depth-first
walk from the step **after** `SuspendedAtStepId`. Binds the resuming event's fields into `{{event.*}}` for that one
step's continuation (mirrors the `webhook.*`/`payload.*` seeding pattern, §6.3 of `commands-pipelines.md`).

If a matching event is **already sitting** on the bus's short-lived recent-event buffer at the instant a run reaches
`wait_for_event` (race: event arrived a few ms before the step executed) — the listener's own subscription means this
race is closed by construction: the run always creates its `PipelineRunState` row (suspend) **before** any resume
lookup can find it, so "immediate resolve" is not a separate code path, it's just a suspend immediately followed by
a resume on the next event-bus tick. No special-cased fast path, no duplicate logic.

##### 2.3.3 Restart

On process restart, in-memory runs that had **not yet** hit `wait_for_event` are lost (unchanged from today — a
fire-and-forget run mid-execution at crash time is not recoverable, matching `pipeline-control-flow.md`'s existing
"no per-run state table" note for non-suspended runs). Runs that **had** suspended are durable: `PipelineRunState`
rows with `Status=suspended` survive in the database untouched; `PipelineRunResumeListener` re-subscribes on boot and
resumes normally the next time a matching event arrives — **no explicit "replay on restart" step needed**, because
the row itself IS the persisted wait state (this is the direct fix for old-bot gap #7's "replays 'already live' state
on bot restart" requirement — the state was never only in-memory to begin with).

##### 2.3.4 Timeout

A **5-second sweeper** `PipelineRunTimeoutService` (Infrastructure, `BackgroundService`, same shape as
`ScheduledPipelineExpiryService` in `commands-pipelines.md` §10) ticks over `Status=suspended AND ResumeDeadline <
now` rows: `OnTimeout=continue` resumes the run from the step **after** `wait_for_event` with `{{event}}` unbound
(empty), so the author can branch on "did it actually resolve" via an `if` checking a sentinel variable the author
sets right after; `OnTimeout=abort` (default) marks the row `Status=expired`, journals `PipelineExecutionCompletedEvent`
with `Outcome=TimedOut`, and does not continue the walk.

##### 2.3.5 Cancellation

`IPipelineEngine.CancelAllForChannelAsync` (existing, control-flow-adjacent) additionally marks every
`Status=suspended` row for that channel `Status=cancelled` (a stream-offline cancel must not leave a Lucky-Feather
cycle waiting forever for an event that will never come once the channel resets). Manual cancel: `DELETE
…/pipelines/runs/{runStateId}` (§4.6's blast-radius surface links here for a live-run kill).

#### 2.4 Loop iteration scope (E6)

A loop iteration sees: the enclosing Run-scope bag (loops do **not** get their own variable scope — `set_variable`
inside a loop body mutates the shared Run bag, matching today's linear-step behavior) plus the loop-local read-only
bindings `{{loop.item}}`/`{{loop.index}}`/`{{loop.count}}` (control-flow §4, unchanged) and, new here,
**`{{loop.previous_item}}`** (the prior iteration's `{{loop.item}}`, empty on iteration 0) — the concrete primitive
that closes gap #3's "per-iteration wait duration computed from loop state" (Raid's `{{loop.item}} - previousItem}}`
becomes `{{expr:{{loop.item}} - {{loop.previous_item}}}}` via the arithmetic template function, §3.3).

**Loop timeout guard (E6):** `loop`'s `BlockConfigJson` gains `MaxLoopRuntimeSeconds int?` (nullable = inherit the
whole-run `MaxRuntime`) — lets an author cap one loop tighter than the run (e.g. a countdown loop capped at 120s even
inside a run whose `MaxRuntime` is 300s for other reasons). Breach aborts the **run** (not just the loop) with
`Outcome=AbortedBudget`, `Reason=loop_runtime_exceeded` — consistent with control-flow D6's "any cap breach aborts
the run cleanly," no partial-loop continuation semantics to keep the termination guarantee simple.

#### 2.5 Sub-pipeline argument passing and return value (E4)

`run_pipeline`'s `Args` (control-flow §4, today `IReadOnlyList<string>?`, positional) gains **named binding**: the
callee pipeline declares its expected parameter names on `Pipeline.ParameterNamesJson List<string>?` **[VC:JSON]**
(new nullable column on H.1, additive) — when set, `Args[i]` binds into the callee's Run-scope variable
`ParameterNamesJson[i]` (so the callee references `{{amount}}` instead of a positional `{{args.1}}`); when the
callee declares no parameter names, `Args` bind positionally into `{{args.1}}..{{args.N}}` exactly as a chat-command
invocation does today (one consistent binding rule, no special pipeline-call-only syntax).

**Return value — new action `return_value`:**

| Action `Type` | Parameters | Behavior |
|---|---|---|
| `return_value` | `{ string Value }` | renders `Value` (template) and sets it as the current run's return value; **implicitly also `stop`s** the pipeline (a return ends execution — matches every language's `return` semantics, avoids an author forgetting a trailing `stop`) |

The caller receives it in `{{call.result}}`, bound **only** for the step immediately following the `run_pipeline`
step that produced it (same lifetime pattern as `{{event.*}}` after a resume, §2.3.2) — and, if the caller wants it
kept, an explicit `set_variable` copies it into a durable Run-scope name. `detached` calls **never** populate
`{{call.result}}` (no return channel to an independent run — matches control-flow D4's "independent run" semantics;
an author needing a detached call's outcome uses `wait_for_event` against a domain event the detached pipeline
itself publishes, or `Wait=true` to block for the detached run's `PipelineExecution` outcome via a new lightweight
poll the engine performs internally, not exposed as a separate primitive).

#### 2.6 Recursion depth limit (E5)

`MaxRecursionDepth` (control-flow D4/D6, tier-scaled) defaults to **8** for the free/self-host baseline (matches the
§6.3.2 template `all`/`any` cap-of-8 convention and the §6.3 recursion-depth-8 convention — one consistent "8" ceiling
across the whole spec family, easy to remember, generous for any real automation). Static-cycle validation
(`ValidateAsync`, control-flow §3) additionally walks the `wait_for_event`-suspended call graph: a pipeline that
calls itself **through** a suspend/resume boundary (A calls B inline, B suspends, on resume B calls A inline) is
still a static cycle in the **call graph** (which pipeline can call which), independent of the runtime suspend state,
so it is caught at save time exactly like a same-tick cycle — the suspend doesn't hide it.

#### 2.7 Global termination budget interplay

`MaxTotalActions`/`MaxRuntime` (control-flow D6) **persist across suspend/resume** (§2.3.2) — a run that suspends for
3 minutes waiting on an event does not get its wall-clock or action budget reset on resume; `MaxRuntime` is measured
as **cumulative running time** (`SuspendedAt`→`ResumedAt` gaps excluded from the clock — a run "waiting" isn't
"running", so a Lucky Feather cycle that legitimately waits 5 minutes doesn't burn its runtime budget sitting idle;
only the time actually executing steps counts). This is the one runtime-semantics fork the owner would want stated
explicitly: **wall-clock while suspended does not count against `MaxRuntime`**, only active execution time does —
otherwise no long-lived automation could ever exist under a sane cap.

### 3. The primitive set — full catalogue mapped to the gap list

#### 3.0 Build status (as-built, checked 2026-09-30)

Every primitive below is specced in this section; this table says which ones exist in the tree. "Built" means the type or behaviour is in `server/src` today; "unbuilt" means nothing implements it. The build-or-cut call for each unbuilt row is the owner's.

| Primitive | Spec | Status |
|---|---|---|
| `PipelineTrigger` child table (E1) | §1.3 | **Built** — `Domain/Commands/Entities/PipelineTrigger.cs`, `Pipeline.Triggers`, read by the chat, timer and event dispatchers. The `ambiguous_trigger_ownership` save rule is unbuilt. |
| Condition tree (E2) | §1.2 | **Built** in the entity (`PipelineStepCondition.ParentConditionId`, `GroupOp`) and the engine (`EvaluateConditionTreeAsync`); the flat-AND upcast is `IPipelineTreeCompatibilityService`. The `condition_tree_too_deep` validation is unbuilt. The as-built condition types are `user_role`, `random` and `comparison` (there is no `var_compare` or `cooldown` condition). |
| `PipelineRunState` + `wait_for_event` (E3) | §1.4, §2.3 | **Built**, in a different shape: `wait_for_event` takes `event_name` + `timeout_seconds` (no `MatchOn`); a run resumes when `IPipelineEngine.ResumeSuspendedRunsForEventAsync` is called with an equal event name (`EventResponseExecutor` calls it); `WaitForEventTimeoutSweepWorker` resumes timed-out waits down the honest timeout path (`event.timed_out=true`, run continues — there is no `OnTimeout` abort). Offline cancel is built. `PipelineRunResumeListener` and `PipelineRunTimeoutService` do not exist. |
| Named `run_pipeline` args, `return_value`, `{{call.result}}` (E4) | §2.5 | **Built** — `Pipeline.ParameterNamesJson`, `return_value`, `call.result`. |
| `MaxRecursionDepth` = 8 (E5) | §2.6 | **Built** — `PipelineEngine.MaxRecursionDepth`. |
| `{{loop.previous_item}}`, `MaxLoopRuntimeSeconds` (E6) | §2.4 | **Built** — engine and loop `BlockConfigJson`. |
| `try` block, `detached_step` block | §1.1, §2.1 | **Built** in the engine. The editor authors `try`, not `detached_step` (§4.0). |
| `wait_until` action | §3.3 | **Unbuilt.** Only the raid-specific `wait_until_raid_fires` exists. |
| Templated `wait` duration | §3.3 | **Built in part** — `wait` resolves templates inside `seconds` / `milliseconds`. The `SecondsExpr` alternate form and the arithmetic to compute a duration are unbuilt. |
| `update_reward` | §3.2 | **Unbuilt.** |
| `record_add` / `record_list` / `record_update` / `record_remove`, `ViewerRecordList` | §3.4 | **Unbuilt.** |
| `list_find` | §3.2 | **Unbuilt.** (`pick_from_list` exists and is a different action.) |
| Template functions `{{json.*}}`, `{{expr:}}`, `{{random.from:}}`, `{{random.weighted:}}`, `{{str.*}}`, `{{commands.list:}}`, `{{commands.describe:}}` | §3.3 | **Unbuilt.** The helper registry today carries `count.<key>`, `list.pick.<name>`, `args.<n>`, `random.number.*`, `random.pick.*` and the seeded namespaces. |
| `FailureCode` on `ActionResult`, `{{last.failurecode}}` | §3.5 | **Unbuilt.** The engine seeds `last.success`, `last.output` and `last.error` after every step. |
| Debounce/latch recipe | §3.6 | Composition of built primitives (`adjust_counter`, `if`); no editor recipe entry exists. |
| `DryRun` flag on `ActionContext` | §4.6 | **Unbuilt.** The dry run that exists is `POST pipelines/{id}/test-run`: the real engine runs a *saved* pipeline and captures every side-effecting action (`CapturingCommandAction`). |
| `GET pipelines/{id}/usages` | §4.6 | **Unbuilt.** The built route is `GET pipelines/{id}/blast-radius` (counted commands, chat triggers, timers, event responses; delete only). |
| `DELETE pipelines/runs/{runStateId}` | §2.3.5 | **Unbuilt.** |
| `stale_client_tree_payload` rejection | §6.3 | **Unbuilt.** |

#### 3.1 New block-kinds (this spec, beyond control-flow's five)

| `BlockKind` | Closes gap # |
|---|---|
| `try` (§1.1, §2.1) | #13 (per-block error handling) |
| `detached_step` (§1.1, §2.1) | #14 (detached single action, not a whole sub-pipeline) |

#### 3.2 New actions (this spec, beyond control-flow's three)

| Action `Type` | Params | Closes gap # |
|---|---|---|
| `wait_for_event` (§2.3) | `{ EventType, MatchOn, TimeoutSeconds, OnTimeout }` | #2 |
| `return_value` (§2.5) | `{ Value }` | #4 (sub-pipeline return, needed for Todo/SongRequest/Sus-style helper decomposition) |
| `update_reward` (NET-NEW) | `{ string RewardRef, string? Title, long? Cost, string? Prompt, bool? IsPaused, string? Description }` — templated, typed failure (`RewardNotFound`\|`RewardNotManaged`\|`RateLimited`), broker-pattern (no token in config, resolves via the tenant's Helix client) | #9 (Lucky Feather's live price/prompt rewrite) |
| `record_add` / `record_list` / `record_update` / `record_remove` (NET-NEW, §3.4) | see §3.4 | #8 (per-user/channel list-of-records) |
| `list_find` (NET-NEW) | `{ string ListVar, string Field, string Op (contains\|equals\|iequals\|startswith\|matches), string Value, string ResultVar }` | #19 (fuzzy/contains lookup over a list variable — Voice's partial-name search) |

#### 3.3 Template function additions (§6.3 of `commands-pipelines.md` — new function families, same resolver)

| Function | Form | Closes gap # |
|---|---|---|
| JSON-path extraction | `{{json.<path>:<expr>}}` — e.g. `{{json.settings.osConfig.win95.timings.glitch:{{widget.settings}}}}`, dot/bracket path into a JSON-string-valued variable, unknown path ⇒ empty string (fail-closed, non-fatal, matches every other unknown-token rule) | #5 |
| Arithmetic | `{{expr:<infix expression over resolved tokens>}}` — `+ - * / min max clamp()`, e.g. `{{expr:{{count.score}} + {{random.number:-5:5}}}}`, `{{expr:clamp({{count.score}}, 0, 100)}}`; numeric-only, non-numeric operand ⇒ the whole expression renders empty (fail-closed) | #6 |
| Weighted/filtered random over a list variable | `{{random.from:<list-var>}}` (uniform pick) / `{{random.weighted:<list-var>:<weight-field>}}` (weighted pick, list of `{value, weight}` objects) — distinct from the existing static-array `random_response` action; this is the **template-function** form usable inline, e.g. inside a `set_variable` picking a filtered JSON array's surviving element | #4 |
| `wait_until` | new **action** (not template fn) `{ string TimestampExpr }` — waits until the templated absolute instant (`{{expr:{{run.startedat}} + 90s}}` style; instant arithmetic reuses `{{expr:…}}` on duration-normalized instants) rather than a relative duration; distinct from `wait` | #7 |
| String-manipulation functions | `{{str.upper:<expr>}}`, `{{str.lower:<expr>}}`, `{{str.alternate:<expr>}}` (per-character alternating case), `{{str.reverse:<expr>}}`, `{{str.truncate:<expr>:<n>}}`, `{{str.length:<expr>}}` (returns a number, usable inside `{{expr:…}}` or an `if.*` numeric predicate), `{{str.regexreplace:<expr>:<pattern>:<replacement>}}` (via the shared `IRegexMatcher`, NonBacktracking, same ReDoS policy as §6.4) | #15 (BSOD's length-conditional SSML rewrite, Mock's alternating case) |
| Templated wait duration | `wait`'s existing `{ int? Seconds, int? Milliseconds }` (§6.1) is **relaxed** to accept a template string coercible to int (`{ string? SecondsExpr }` alt form) — so `wait { SecondsExpr: "{{expr:{{tts.durationms}} / 1000}}" }` feeds a prior action's `Output`/`ResultVariable` straight into the wait. No new action; existing `wait` widened. | #16 |
| Multiple named placeholders | already satisfied by existing `set_variable` (§6.1, unchanged) + `random_response`'s template substitution reading **any** Run-scope variable, not just fixed context fields — **no gap, confirmed by inspection**: `random_response`'s `Messages` are rendered through the same `ITemplateEngine.Render(string, ActionContext)` (§6.3) that resolves arbitrary `{{myvar}}`/`{{myvar2}}` keys set by prior `set_variable` steps. | #18 (confirmed satisfied, not a build item) |
| Registry introspection | new **read-only pseudo-namespace** `{{commands.list:<separator>}}` (comma/newline-joined list of trigger names the **caller's own role** can currently fire — dispatcher pre-seeds via `ICommandDispatcher`'s existing resolution path filtered by the triggering user's level, same seed-before-render pattern as every Helix/economy token) + `{{commands.describe:<name>}}` (that command's `Description`) — both **data**, not a new action, consumed by an authored `!commands`/`!help` pipeline exactly like any other token | #20 |

#### 3.4 Per-user/per-channel list-of-records primitive (gap #8)

New entity **`ViewerRecordList`** (Domain — schema owner: this spec extends `per-viewer-data.md`'s `ViewerDatum`
family with a list-shaped sibling rather than overloading the scalar `ViewerDatum`):

| Table | Change | Fields |
|---|---|---|
| **`ViewerRecordList`** | add table (tenant+viewer scoped, soft-delete) | `Id Guid`; `BroadcasterId Guid`; `ViewerUserId Guid?` (null = **channel-scoped** list, e.g. banned-songs; set = **per-user** list, e.g. Todo items); `ListKey string(50)` (author-chosen name, unique `(BroadcasterId, ViewerUserId, ListKey)`); `ItemsJson List<Dictionary<string,object?>>` **[VC:JSON]** (ordered array of structured records — each item an author-defined field bag); `ConfigSchemaVersion int` |

Actions (§3.2, category `data`):

| `Type` | Params | Behavior |
|---|---|---|
| `record_add` | `{ string ListKey, Dictionary<string,object?> Fields, string? Target }` | appends one item to the (viewer- or channel-scoped) list; returns the item's **0-based index** as `Output` |
| `record_list` | `{ string ListKey, string ResultVar, string? Target, string? FilterField, string? FilterValue }` | reads the list (optionally filtered) into `ResultVar` as a JSON-array-string variable, consumable by `loop foreach` / `list_find` / `{{json.*}}` |
| `record_update` | `{ string ListKey, int Index, Dictionary<string,object?> Fields, string? Target }` | merges `Fields` into the item at `Index` (author resolves the index via `record_list` + position-in-filtered-list, matching old-bot Todo's exact numbering-≠-DB-id shape at `Todo.cs:96-260`) |
| `record_remove` | `{ string ListKey, int Index, string? Target }` | removes the item at `Index`, **compacts** (later indexes shift down — matches old-bot's position-based semantics, not an id-stable delete) |

This single table + four actions covers Todo (#11: per-user list, CRUD, position numbering), Voice history (#12),
Lurk/Unlurk id-set (#18: a channel-scoped list with one field `{userId}`, membership test via `list_find`),
song-request history (#13), banned-song list (#23) — five behaviours, one primitive, exactly the "generic composable
primitive, not five bespoke tables" rule.

#### 3.5 Typed action failure reasons (gap #12 — BUG fix)

Every provider-calling action's `ActionResult` (§4.4 of `commands-pipelines.md`, unchanged record shape) gains a
**`FailureCode string?`** field (additive — `ActionResult(bool Success, string? Output, string? ErrorMessage,
string? FailureCode, IReadOnlyDictionary<string,string>? VariablesSet, bool StopPipeline)`). Every provider action
(Twitch raid/ban/timeout/shoutout, `update_reward`, music, OBS-adjacent — wherever such actions land per their owning
subsystem spec) **must** populate a **declared enum** of failure codes (e.g. `raid`'s: `AlreadyRaiding`\|
`TargetNotFound`\|`SelfRaid`\|`RateLimited`\|`Unknown`) rather than a free-text `ErrorMessage` a condition would have
to substring-match. A new condition operand form on `var_compare`: `LeftOperand = "{{last.failurecode}}"` (the prior
step's `FailureCode`, seeded into Run scope automatically after every action executes, like `{{call.result}}`) lets
an author branch on it (`equals AlreadyRaiding`) — **never** on `ErrorMessage` text. This is a **direct requirement
on every provider-action spec**, not new plumbing here; this spec names the contract and the seeded variable.

#### 3.6 Debounce/latch primitive (gap #11)

**No new primitive needed** — closes by composition of existing/this-spec primitives, confirmed by walking the
concrete case: Lucky Feather's "only the first steal in a window starts the hold" = `adjust_counter` (existing,
atomic) on a per-cycle flag key + an `if` gate (`var_compare` `equals 0` before incrementing) wrapping the
`wait_for_event`/`schedule_pipeline` chain-start. **Named pattern, not a new block**: the editor's block palette
(§4.2) ships this as a **documented recipe** (`if {{count.<key>}} equals 0 → set_counter <key> 1 → start the
timed chain`), the same way Streamer.bot ships "sub-action patterns" without a dedicated language construct. No
schema/action delta.

#### 3.7 Full 26-behaviour → primitive map

The Status column says **specced**: every row composes primitives that this spec or an earlier one defines. A row is only authorable once its primitives are built — §3.0 lists the unbuilt ones.

| # | Behaviour | Primitives used | Status |
|---|---|---|---|
| 1 | Fight/Hug 5-way | `PipelineTrigger` ×2 (E1), condition-tree `if`/`switch` (E2, D2), `record_list`/live-lookup existing action, `random_response`, TTS action (existing per `commands-pipelines.md` — confirm exists, out of this spec's scope) | specced |
| 2 | Hug | same as #1 | specced |
| 3 | BSOD | `{{json.*}}` (§3.3), `{{random.from:}}`/`{{random.weighted:}}` (§3.3), `{{str.regexreplace}}`/`{{expr:}}` (§3.3), templated `wait` (§3.3), `try`/`catch` (§1.1/§2.1) for refund-on-failure, Spotify pause/resume (existing music actions per `commands-pipelines.md` §6.1 — pause/resume additions are that subsystem's, referenced not owned here) | specced (`song_pause` / `song_resume` now exist; the rest per §3.0) |
| 4 | Raid | `wait_until` (§3.3), `loop foreach` + `{{loop.previous_item}}` (§2.4), `detached_step` (§1.1) for OBS switch, `FailureCode` (§3.5) for "already raiding" | specced |
| 5 | Lucky Feather steal | `update_reward` (§3.2), `record_list`-adjacent "latest record" via `record_list`+filter, multi-placeholder `random_response` (confirmed satisfied §3.3) | specced |
| 6 | Lucky Feather config-change | **new trigger kind** — `PipelineTrigger.Kind=event` bound to reward-lifecycle event types (`reward.enabled`/`reward.disabled`/`reward.paused`/`reward.resumed` — event-catalogue additions owned by the rewards subsystem, referenced here as the `event` trigger kind already generic in E1/H.1) | specced (reward-lifecycle event *types* are the rewards subsystem's own addition; the *trigger kind* to bind them is generic and already exists) |
| 7 | Lucky Feather timer cycle | `wait_for_event` (E3) **or** two chained `schedule_pipeline` calls (existing §10) — this spec's `wait_for_event` is the generalized fix control-flow's can't-be-generic #3 called for | specced |
| 8 | Voice Swap | `record_update` ×2 (§3.4) for the cross-user swap, `schedule_pipeline` with `DedupeKey` (existing §10, already spec'd — confirmed wired) | specced |
| 9 | `!sus` | `{{expr:}}` (§3.3) for the score formula, nested `if`/`switch` (existing D2) for tier buckets, `random_response` | specced |
| 10 | `!stats` | existing parallel DB-read actions (economy/analytics tokens, `commands-pipelines.md` §6.3) — no new primitive | specced |
| 11 | Todo | `record_add`/`record_list`/`record_update`/`record_remove` (§3.4), `switch` on `{{args.1}}` (existing D2) | specced |
| 12 | Voice | `record_list`, `list_find` (§3.2/§3.4) for fuzzy match, `loop foreach` (existing D3) for per-locale grouping | specced |
| 13 | SongRequest | `record_add` (history), existing music actions, `{{str.*}}` (§3.3) for URL-vs-search parsing via `{{expr:}}`+string fns | specced |
| 14 | `!ratio` | `{{expr:}}` (§3.3), nested `if`/`switch` (existing D2), `random_response` | specced |
| 15 | `!quote` | existing index-based random DB read — no new primitive (a data-access detail inside an existing `random_response`-adjacent read action, out of scope) | specced |
| 16 | ~20 TTS-bit commands | `{{random.number:min:max}}` (existing per CLAUDE.md), `random_response`, single canonical `speak`/TTS action (existing, confirm one canonical action per `commands-pipelines.md` — not a gap this spec introduces) | specced |
| 17 | `!mock` | `record_list` (last message — needs the chat-history read action, existing/adjacent), `{{str.alternate}}` (§3.3) | specced |
| 18 | Lurk/Unlurk | `record_add`/`record_remove`/`list_find` (§3.4) as a channel-scoped id-set | specced |
| 19 | `!wrongsong` | `record_list` (most-recent filter), `record_remove`, existing music skip action | specced |
| 20 | `!leaderboard` | existing economy leaderboard tokens/actions — no new primitive | specced |
| 21 | `!setpronoun` | existing `set_viewer_data` (G.14) + a new **allow-list validation condition** `var_compare` against a `record_list`-backed allow-list (no raw SQL; the old-bot shortcut, gap-adjacent to #19, closed by `list_find`) | specced |
| 22 | `!followage` | existing Helix follow-lookup token (`{{target.followage}}`, §6.3 of `commands-pipelines.md`) — no new primitive | specced |
| 23 | Banger/BanSong | `record_add`/`list_find` (§3.4) for the ban-list, existing music playlist actions | specced |
| 24 | `!skip` | existing permission-scoped condition (`user_role`) + `record_list` filtered by requester | specced |
| 25 | `!commands` | `{{commands.list:}}` (§3.3) | specced |
| 26 | `!help` | `{{commands.describe:}}` (§3.3) | specced |

**26/26 specced.** No bespoke block anywhere in the map — every row composes primitives from control-flow.md,
commands-pipelines.md §6, or this spec's §3.

### 4. The editor — nested block-list interaction design

#### 4.0 Editor in the Vue dashboard

The editor lives in `dashboard/src/views/dashboard/pipelines/` (`StepPalette`, `StepCard`, `StepInspector`, `PipelineDryRunButton`, `RunsPanel`, ...). The Kotlin editor (`PipelinesScreen.kt`) was removed with `app/`. Which of §4.1 to §4.6 the Vue editor already meets is not checked here; the sections below are the target.

#### 4.1 Canvas shape

A pipeline renders as a **vertically stacked, indented list** — exactly the shape of a code editor's outline view,
not a canvas. Each row is one `PipelineStep`. Indentation level = tree depth (`ParentStepId` chain length). A block
step (`if`/`switch`/`loop`/`random_branch`/`try`/`detached_step`) renders as a **header row** (its `BlockKind` +
summary of `BlockConfigJson`, e.g. `if user.ismod`) followed by its indented children, followed by a **footer row**
(a thin "end if" cap, collapsible — clicking the header collapses the whole subtree to one line for deep-nesting
readability, gap addressed explicitly by the owner's "how deep nesting stays readable" requirement). Multiple
`PipelineTrigger` rows (E1) render as a **fixed header strip above the tree** — a chip per trigger with an add
(`+`) affordance, never inline in the block list (triggers are not steps).

#### 4.2 Add / remove / reorder

- **Add:** a `+` affordance at the end of any block's child list (or the root) opens a **block palette** — grouped by
  category (`flow`: if/switch/loop/random_branch/try/detached_step/run_pipeline/wait_for_event/return_value; `chat`:
  send_message/send_reply/…; `data`: set_variable/record_*/…; `moderation`: ban/timeout/…; `music`; `provider`).
  Selecting an item inserts a default-configured step at that position, immediately opens its **inspector panel**
  (right-side, not modal — keeps the tree visible) for parameter entry.
- **Remove:** a per-row overflow menu (`⋯`) with **Delete** — deleting a block step deletes its entire subtree; the
  confirm dialog states the **count** of descendant steps being removed (e.g. "delete this `if` and 6 steps inside
  it?") per the consequence-visibility law (§4.6).
- **Reorder:** drag the row's leading grip handle. Dropping **between** two siblings at the same indent reorders
  (`Order` renumber, transactional). Dropping **onto** a block header (highlighted drop-zone while dragging) moves
  the step **into** that block as its last child — indent changes to match. Dropping at the **left edge** of an
  indent guide (a thin vertical line per nesting level, standard code-editor affordance) moves the step **out** one
  level, becoming a sibling of its former parent. Both cross-level moves are one drag gesture; the drop-target
  highlight shows the resulting indent live before release (no separate "confirm move" step — reversible via undo,
  §4.5).
- **Switch/random_branch children:** `switch_case`/`random_case` rows render as sub-headers directly under their
  parent (not draggable **out** of the switch/random_branch — a case has no meaning outside its parent, so the drop
  affordance for those rows only accepts reordering among siblings or a delete, never an out-of-block drag).

#### 4.3 Condition-tree sub-editor (E2)

Opened from an `if`/`switch_case`(guard)/loop-`while` step's inspector as an **inline expandable panel**, not a
separate screen. Renders the same nested-indent idiom as the block list, one level deeper in visual weight (a
lighter card background) so it reads as "inside this step," never mistaken for the outer tree:

- A **group row** shows its `GroupOp` as a toggle chip (`AND`/`OR`, click to flip — applies to the group's own
  children only). A `+ Add condition` / `+ Add group` pair at the end of each group's child list.
- A **leaf row** shows `ConditionType` + operands as inline editable fields (matches the existing flat-condition
  editor's field set — `user_role` picker, `var_compare` operator dropdown + operand text with template-token
  autocomplete, etc.) plus a `NOT` toggle.
- **Grouping/re-grouping:** multi-select two or more sibling rows (checkbox on hover/select-mode) → **Group**
  action wraps them in a new group node at that position with a chosen `GroupOp`; **Ungroup** on a group with the
  cursor inside it lifts its children up to the parent's level and deletes the now-empty group node. This is the
  concrete answer to "groupable/re-groupable" — two explicit commands, not free-form drag-to-nest (conditions nest
  shallow enough — depth ≤6 — that drag-based regrouping would be more error-prone than click-to-group for this
  specific sub-editor, unlike the block list where drag is the primary and only sane input for deep step trees).
- Live-rendered **plain-language summary** above the tree (`"runs when: (A and B) or (C and not D)"`) recomputed on
  every edit — the per-control "what does this do" requirement (§4.6) applied specifically to conditions, since a
  condition tree is the hardest artifact to read back from raw structure.

#### 4.4 Readability at depth

- **Collapse/expand per block** (§4.1) — collapsed state persists per-pipeline in the editor's local UI state (not
  persisted server-side; a fresh load starts fully expanded).
- **Indent guides** — a thin vertical line per nesting level (standard code-editor convention), colored by depth
  modulo a small palette so depth 1/4/7 share a color but adjacent levels never do (visually separable without a
  rainbow at depth 8).
- **Minimap-adjacent step counter** — the pipeline header shows total step count and current `MaxStepCount`/
  `MaxTotalActions` cap (from the tier entitlement, §3.13a of `commands-pipelines.md`) as a live `N / cap` — ties
  directly into the consequence-visibility law (an author sees they're approaching the cap before hitting a save
  error).
- **Breadcrumb on the inspector panel** — when editing a deeply nested step's params, the inspector header shows the
  ancestor chain (`Pipeline → if user.ismod → loop foreach songs → send_message`) so context is never lost purely
  from indentation, which becomes hard to visually count past ~4 levels.

#### 4.5 Keyboard support

| Key | Action |
|---|---|
| `↑`/`↓` | move focus to prev/next visible row (respects collapsed state) |
| `→`/`←` | expand/collapse the focused block row |
| `Enter` | open the focused row's inspector panel |
| `Delete`/`Backspace` | delete the focused row (with the same descendant-count confirm as the mouse path) |
| `Ctrl+↑`/`Ctrl+↓` | reorder the focused row among its current siblings (no cross-level move — keyboard reorder stays same-level for predictability; cross-level moves are drag-only or via the inspector's explicit "move into/out of" menu item, §4.2's Delete-menu sibling) |
| `Tab`/`Shift+Tab` (on a non-block leaf row) | move the focused step one level deeper into the preceding sibling block (if it's a block) / one level out to the parent's level — the keyboard equivalent of the drag-to-nest gesture |
| `Ctrl+D` | duplicate the focused row (and its subtree, if a block) as the next sibling |
| `Ctrl+Z`/`Ctrl+Shift+Z` | undo/redo — **every** structural edit (add/remove/reorder/nest) and every inspector field change is one undo step, client-side history, cleared on save (matches the design system's existing undo conventions where present, no new mechanism invented) |
| `Ctrl+F` | search steps by action type / config text / template-token substring, jumps focus + auto-expands ancestors |

#### 4.6 Consequence-visibility law — wired into the editor, not a later pass

Per `SHORTCOMINGS-EXECUTION-PLAN.md` binding rule 4 (every control says what it does; destructive saves show a
counted blast radius), extended here for the editor: destructive/wide saves show a real-data blast radius;
dependents are named before save; disabled controls give a reason; dry-run wherever possible. (This is the
"consequence-visibility law" named elsewhere in this spec.)

- **Per-step plain-language line.** Every step row, in its collapsed one-line form, renders a **generated
  description** from its `Type`+`ConfigJson` (e.g. `send_message: "Hey {{user.name}}!"`, `wait_for_event: waits up
  to 5m for a redemption on Lucky Feather`) — never a bare enum name. Block headers do the same
  (`if: user is a moderator`, from the condition-tree's plain-language summary, §4.3).
- **Save-time blast radius (real data, not a guess).** Before committing a save that **changes a `PipelineTrigger`**
  (renaming/removing a trigger phrase) or **deletes/renames a Run-scope variable name referenced elsewhere** or
  **changes a `ListKey`/`NamedCounter` key an authored step still reads**, the save flow calls the existing
  `ValidateAsync` dry-run (control-flow §3/§6) **plus a new usage-count query**: `GET
  …/pipelines/{id}/usages` (NET-NEW, `pipelines:read` floor) returning `{ CommandsReferencing:
  List<CommandSummary>, TimersReferencing: List<TimerSummary>, EventResponsesReferencing:
  List<EventResponseSummary>, ScheduledPendingCount: int, SuspendedRunCount: int }` — counted from real rows
  (`Command.PipelineId`, `Timer.PipelineId`, `EventResponse.PipelineId`, `ScheduledPipelineTask` §10,
  `PipelineRunState` §1.4), never a static estimate. The save confirm dialog names each dependent **by name**
  (`"3 commands use this pipeline: !fight, !hit, !attack"`) before the author confirms a change that could break
  them, and separately flags **live suspended runs** (`"2 runs are currently waiting on this pipeline — they will
  resume against the NEW version"`, since resume always loads the current step tree, never a frozen snapshot —
  named here explicitly as the behavior, not left implicit).
- **Disabled-control reasons.** A block-palette item disabled by a tier cap (`MaxStepCount` reached, or a
  `record_*` action disabled because the deployment has no `ViewerRecordList` migration applied — never happens
  post-ship, listed for completeness) shows a tooltip naming the exact reason and, where applicable, the upgrade
  path (mirrors `tier_limit_reached`'s upsell payload, §3.13a of `commands-pipelines.md`).
- **Dry-run.** The existing `POST …/pipelines/validate` (§5 of `commands-pipelines.md`, unchanged) is called
  **on every structural edit** (debounced), not just before save — the editor surfaces validation errors
  (unreachable `switch_case`, missing `switch` default, `random_case` with no weight, condition-tree depth
  exceeded, cycle detected) inline on the offending row **as the author edits**, not only at save time. A
  **"run once, dry"** button (new, per-pipeline) executes the tree against a synthetic `ActionContext` seeded with
  the author's own identity and placeholder trigger values, **suppressing every side-effecting action** (chat
  send, ban, reward mutation, HTTP egress, sound playback — each such action's `ICommandAction` implementation
  checks a `DryRun bool` flag on `ActionContext`, new field, and returns a **simulated** `ActionResult.Ok` describing
  what *would* have happened instead of doing it) and shows the resulting step-by-step trace (which branches were
  taken, what each step *would* have sent) in a side panel — the closest a tree-shaped automation gets to a true
  preview without live side effects.

### 5. Failure + safety

#### 5.1 Step failure mid-tree

Unchanged fail-closed default (control-flow, `commands-pipelines.md` §0 migration note: unknown action/condition ⇒
abort; action exception ⇒ stop, `Status=failed`) with **two** explicit opt-ins:

1. **`try` block** (§1.1/§2.1): a failure inside `try`'s `body` children is caught, walks `catch` children instead,
   and the run **continues** past the `try` block rather than aborting.
2. **`PipelineStep.ContinueOnError`** (H.2, `bool`, default `false`; wire name `continue_on_error`): when a step's
   action **returns a failed `ActionResult`**, the run does **not** abort — the walk carries on with the next step.
   The engine honours it on both the flat path (`RunStepsAsync`) and the tree leaf executor. `last.success`,
   `last.output` and `last.error` are seeded from the failed step either way, so an author can branch on the failure
   with an `if` right after it (the pattern behind "refund the redemption when TTS fails"). An **unhandled exception**
   thrown by an action still aborts the run; `ContinueOnError` does not catch it.

Every other step keeps the hard-abort default.

#### 5.2 Partial execution

`PipelineExecution.StepsExecuted`/`StepsSkipped` (H.4, existing) already record exactly how far a run got.
`PipelineRunState` (§1.4) additionally lets an operator **see** a currently-suspended run's position
(`SuspendedAtStepId`) via the dashboard — no new column, same fields exposed read-only.

#### 5.3 Retries

**No automatic retry** — an old-bot behaviour never asked for one, and blind retry of a side-effecting action (ban,
chat send, reward mutation) risks duplicate effects. The generic primitive for "try, and do something else on
failure" is `try`/`catch` (§5.1); an author who wants a bounded retry composes it explicitly: `loop repeat N` body =
`try { action } catch { if attempt < N: continue }` — expressible today with existing primitives, so no dedicated
`retry` block is added (keeps the primitive count minimal per the generic-primitives rule; a `retry N` sugar could
be added later as pure editor sugar over this exact composition without a schema change, but is **not** part of this
spec's decided scope — deliberately decided **not** to add it, not deferred: the compositional path already covers
it losslessly).

#### 5.4 Guards against a runaway bad pipeline harming a live stream

All from control-flow D6, reused, plus this spec's additions:

| Guard | Scope | Value (baseline) |
|---|---|---|
| `MaxTotalActions` | whole run | tier-scaled (control-flow D6) |
| `MaxRecursionDepth` | `run_pipeline inline` call chain | **8** (§2.6) |
| `MaxIterations` | per `loop` | tier-scaled (control-flow D6) |
| `MaxRuntime` | whole run, **active time only** (§2.7) | tier-scaled (control-flow D6) |
| `MaxLoopRuntimeSeconds` | per `loop`, optional tighter cap | author-set, default = inherit `MaxRuntime` (§2.4) |
| `ResumeDeadline` clamp | `wait_for_event` | **[1s, 24h]**, same clamp as §10 scheduling |
| Concurrency admission | per-channel active-run cap | existing (`IPipelineEngine.GetActiveCountForChannel`) — a suspended run does **not** hold a slot (§2.3.1), so a pipeline that legitimately waits a long time cannot starve the channel's concurrency budget the way an in-memory `wait` would |
| `detached_step` isolation | one action | a detached action's own exception never aborts the parent run (§2.1) — bounds the blast radius of Raid's fire-and-forget OBS switch to itself |
| `HttpEgressAllowlist`/broker pattern | provider actions | unchanged (`commands-pipelines.md` §6.1) — no new egress surface introduced by this spec |

### 6. Migration + compatibility

#### 6.1 Existing flat pipelines → tree (lossless upcast)

Every existing row keeps its columns; **nothing is deleted or retyped**. The upcast is a **read-time compatibility
view** used only until the editor's first save rewrites the pipeline natively:

1. **`Pipeline.TriggerKind` → `PipelineTrigger`.** On first read by the new editor, a single synthetic
   `PipelineTrigger` row is materialized in-memory (not yet persisted) from `Pipeline.TriggerKind` +, for
   `TriggerKind=command`, the wrapping `Command`'s own `Name`/`Aliases`/`PrefixMode`/`MatchMode` (§1.3's "still owns
   its own trigger phrase" rule) — the editor shows this as one trigger chip. Saving the pipeline **persists** the
   real `PipelineTrigger` row(s) and leaves `Pipeline.TriggerKind` as the now-summary column (§1.3). Until the first
   save, `Pipeline.TriggerKind` remains authoritative for the dispatcher — **no behavior change** pre-save.
2. **`PipelineStepCondition` flat-AND list → condition tree.** For a step whose conditions today are N flat rows
   with `ParentConditionId=null` (the only shape that exists pre-migration, since the column is net-new), the
   read-time view synthesizes an **implicit root `and` group** wrapping all N as its children, `Order`-preserved —
   this is **semantically identical** to today's "every condition must pass" evaluation, so no behavior changes for
   any existing pipeline. A pipeline with **zero** conditions on a step continues to mean "always true," unchanged.
   Saving through the new editor persists the (possibly still-flat) tree explicitly; a pipeline never touched by the
   new editor keeps working forever on the implicit-root reading — **there is no forced migration pass**, no
   backfill job, no risk window.
3. **No `PipelineRunState` for legacy pipelines** until one of their runs first hits a `wait_for_event` step — which
   cannot happen for a pipeline authored before this spec (the action didn't exist to place). Legacy pipelines are
   therefore **never** affected by the new suspend/resume machinery unless an author explicitly adds a
   `wait_for_event` step through the new editor.

**Net effect:** a legacy pipeline, read and re-run without ever being opened in the new editor, executes **byte-for-
byte identically** to today. The tree model is additive-only until an author opts a specific pipeline into the new
constructs by editing it.

#### 6.2 The owner's imported legacy pipelines specifically

The old-bot behaviours (§3.7) are **not** imported as pipeline rows today (they're hand-written C#, per the analysis
doc's framing — "hand-written C# standing in for what the new tree must do declaratively"). There is therefore no
literal database row to migrate for those 26 behaviours; §3.7's map is the **authoring target** for re-implementing
them declaratively in the new system, not a migration of existing `Pipeline` rows. Any `Pipeline` rows that **do**
already exist in the current NomNomzBot database (authored during earlier development against the flat model) follow
exactly the §6.1 upcast — the "owner's imported legacy pipelines must survive" requirement is satisfied by §6.1's
losslessness, and separately, the 26 old-bot behaviours get **freshly authored** trees using the primitive catalogue
in §3, not migrated bytes (there's nothing byte-shaped to migrate — they were C#).

#### 6.3 Older-client saves

The tree columns (`BlockKind`/`BlockConfigJson` on H.2 per control-flow D1, `ParentConditionId`/`GroupOp` on H.3 per
E2, the `PipelineTrigger` table per E1) are **all nullable-or-additive** — an older client that only knows the flat
`Branch`/single-condition shape can still **read** a tree-authored pipeline (it will render nonsensically in an old
UI — nested blocks show as a flat list — but the API does not reject the read) and can still **write** a
flat-shaped pipeline (no tree columns touched, defaults apply). The compatibility boundary the owner decision (E9)
draws is at the **write** path for constructs an old client cannot express: `ICommandConfigValidator` (existing,
`commands-pipelines.md` §3.6) rejects a save that would **orphan** a tree structure an old client's payload doesn't
account for — concretely, if the persisted pipeline already has `BlockKind`-typed steps or a multi-node condition
tree, and an incoming `PUT` payload's `PipelineGraphDto` (§4.3 of `commands-pipelines.md`) omits those steps
entirely (an old client serializing only what it understands), the save is rejected with `stale_client_tree_payload`
rather than silently deleting the parts the old client didn't send — **never silently downgraded**, per E9. A
same-or-newer client always sends the full tree it read, so this only fires for a genuinely stale client attempting
a lossy write.

### 7. Decisions (resolved)

`PipelineTrigger` child table for N triggers (E1); `PipelineStepCondition` self-FK + `GroupOp` condition tree (E2);
`PipelineRunState` + `wait_for_event` action + `PipelineRunResumeListener` + `PipelineRunTimeoutService` for
wait-for-event/resume-later (E3); named-parameter `run_pipeline` args + `return_value` action + `{{call.result}}`
(E4); `MaxRecursionDepth=8` baseline + call-graph cycle validation across suspend boundaries (E5); per-loop
`{{loop.previous_item}}` + `MaxLoopRuntimeSeconds` (E6); full 22-item gap list closed by `try`/`detached_step` block-
kinds, `wait_for_event`/`return_value`/`update_reward`/`record_*`/`list_find` actions, and `{{json.*}}`/`{{expr:}}`/
`{{random.from:}}`/`{{random.weighted:}}`/`wait_until`/`{{str.*}}`/`{{commands.*}}` template functions, with the two
remaining gaps (#18, #11-debounce) confirmed satisfied by existing composition, not new primitives (E7); nested
block-list editor with drag reorder/nest, condition-tree group/ungroup sub-editor, keyboard parity, collapse-at-depth,
and the consequence-visibility law wired in as save-time real-data blast-radius + dry-run + per-step plain-language
descriptions (E8); lossless read-time upcast of every existing flat pipeline via an implicit-root condition group and
a synthesized single `PipelineTrigger`, no forced backfill, stale-client writes rejected not silently downgraded (E9).

### Owner/CTO decisions — SETTLED 2026-08-25

The three items raised during authoring are decided; none remain open.

| # | Question | Decision | Reason |
|---|---|---|---|
| 1 | `MaxRecursionDepth` baseline | **8** | Matches the existing "8" ceilings elsewhere in the spec family; consistency beats a novel number. |
| 2 | Dedicated `retry N` primitive? | **No** | It composes from `loop` + `try`. A bespoke retry block would violate the generic-primitives-not-bespoke-features rule. |
| 3 | Does suspended wall-clock count against `MaxRuntime`? | **No** | The only coherent reading: otherwise a pipeline waiting 20 minutes for a redeem dies on its runtime budget and wait-for-event is useless. The runtime budget measures WORK, not waiting. |

## custom-events

> **As-built (2026-09-30):** `poll` and `socket` ingress are built. **Not built — S-CUSTOMDATA-PUSH:** the `CustomData` webhook adapter (the `push` ingress). No adapter resolves a source by `InboundWebhookEndpointId` and calls `IngestAsync`, so `SourceKind = push` is accepted by the API but receives nothing. Each unbuilt part is marked where it appears and stays as the target design.

> **Why.** Heart-rate (Pulsoid/HypeRate) is the obvious ask — but it's a special case of a far more useful primitive: **an arbitrary external data source pushes data → the bot fires a trigger, exposes the data, and feeds an overlay.** Speccing "heart rate" as bespoke code would be a missed generalization (and against the project's extensibility line). This subsystem is the generic hook: a streamer defines a named **custom data source**; each datum becomes a normalized **`custom.<name>` event** that fires a pipeline trigger, surfaces as `{{custom.<name>.*}}` template variables, and is pushed to overlays as a live value. **Pulsoid and HypeRate ship as presets on top — not as separate subsystems** — and so does anything else (a sensor, a companion app's state, a REST ticker, a subathon feed).

### 0. Decisions (binding)

| # | Decision |
|---|---|
| D1 | **One generic mechanism.** A `CustomDataSource` produces a normalized **`custom.<name>` event**. Each event (a) fires the pipeline trigger `custom.<name>` (registered as an `event` trigger kind, like the engagement triggers — **no new `TriggerKind` enum value**), (b) exposes `{{custom.<name>.<field>}}` + `{{custom.<name>.raw}}` + `{{custom.<name>.at}}`, and (c) updates the source's **latest value** for overlays. Heart rate is just a source named e.g. `heartrate`. |
| D2 | **Three ingress kinds, decided per source (`SourceKind`):** **`push`** — **not built (S-CUSTOMDATA-PUSH)**; an inbound webhook (reuses `webhooks.md` H.10 via a new `CustomData` adapter kind: verify→dedup→journal→ingest, no parallel ingress); **`poll`** — an interval HTTP fetch, FQDN-constrained by the tenant's existing `HttpEgressAllowlist` (no new SSRF surface), one runner per source via `IRunOnceGuard`; **`socket`** — an outbound WS/Socket.IO client (the `supporter-events.md` hosted-service pattern), one connection per source via `IRunOnceGuard`. |
| D3 | **Arbitrary payload, structured access via a field-mapping.** Each source carries a JSON-path **field map** (`bpm <- $.data.heartRate`) extracting named fields from the raw payload; the bounded raw payload stays available as `{{custom.<name>.raw}}`. The mechanism never assumes a schema. |
| D4 | **Latest value is cached, events are journaled — no event/snapshot table.** The latest extracted value per source lives in `ICacheService` (transient, fast). Every `CustomDataReceivedEvent` flows through `IEventBus` and is journaled by the existing decorator (full history, replay). The pipeline **dispatcher seeds the `custom.*` latest values into the run's `InitialVariables`** at dispatch (one cache read at dispatch — keeps the template resolver I/O-free per the corpus rule), so a `!heartrate` command can read `{{custom.heartrate.bpm}}` even when it wasn't the trigger. |
| D5 | **Overlay feed via the existing surface.** A first-party **"Custom Data" widget** (catalogue entry in `widgets-overlays.md`) binds a source name and renders its live value (number, gauge, text); updates ride the existing `IOverlayClient`/`widget_event` push. No bespoke overlay transport. |
| D6 | **Presets are auto-discovered.** An `ICustomDataSourcePreset` descriptor (Key, DisplayName, `SourceKind`, default endpoint, auth shape, default field-map) is discovered at startup. **Pulsoid and HypeRate ship as `socket` presets** (their WS endpoints + token/OAuth + `bpm` mapping prefilled). Adding a preset = drop a descriptor — no engine edit. |
| D7 | **Exposed to the Automation API.** `CustomDataReceivedEvent` carries `[Event("Custom.<name>", Public)]` and lands in the unified event catalog (`dev-platform.md` §2 — attribute-driven, no descriptor); its projection is source name, fields, timestamp, so external tools subscribe to custom data just like any other event (`automation-api.md` §4.2, `Custom.*`). |
| D8 | **Safe + opt-in.** Source auth secrets (socket/push) are AEAD via `IFieldCipher`; ingest is rate-limited (`IRateLimiter`, per-source inbound bucket, tier-scaled); sources are **disabled until configured** (default-deny). Schema delta **G.13 `CustomDataSource`**; `webhooks.md` adapter-kind enum gains `CustomData`. |

### 1. Entities

Domain G. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`CustomDataSource`** | **G.13 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Name string(50)` (the `<name>` in `custom.<name>`; lowercase, slug); `DisplayName string(100)`; `SourceKind string(20)` **[VC:enum]** (`push`\|`poll`\|`socket`); `PresetKey string(50)?` (the `ICustomDataSourcePreset` key, null for a hand-rolled source); `EndpointUrl string(500)?` (poll URL / socket URL; null for push); `AuthSecretCipher text?` **[PII]** (AEAD via `IFieldCipher` — bearer token / OAuth access token for socket/poll/push auth); `FieldMapJson text` **[VC:JSON]** (`{ "<field>": "<jsonpath>" }`); `PollIntervalSeconds int?` (poll only; clamped to a tier-scaled floor); `InboundWebhookEndpointId Guid?` FK→`InboundWebhookEndpoint.Id` (push only — the H.10 endpoint backing this source); `IsEnabled bool` (default false); `LastReceivedAt DateTime?`; `LastAttemptAt DateTime?` (last fetch attempt, success or failure — poll only); `LastError string(1000)?` (last fetch/ingest error, null after a success); `ConsecutiveFailureCount int` (reset to 0 on success); `LastFieldErrorsJson string(1000)?` **[VC:JSON]** (`{ "<field>": "<error>" }` for field-map entries that failed on the last ingest — the working fields still ingest); `NextRetryAt DateTime?` (earliest next poll, set by `CustomDataPollBackoffPolicy`, cleared on success); `DisabledAt DateTime?` + `DisabledReason string(500)?` (set when the source is auto-disabled after crossing the failure threshold); `CreatedByUserId Guid` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Name)`. |

A "latest value" is **not** a table — it is `ICacheService` key `customdata:{broadcasterId}:{name}` (D4). Event history is the event journal (D4).

### 2. Domain events (→ pipeline trigger)

Inherit `DomainEventBase`. Published via `IEventBus`; consumed by `CustomEventTriggerSource` (§3) and the Automation API bridge.

```csharp
namespace NomNomzBot.Domain.Events;

public sealed record CustomDataReceivedEvent : DomainEventBase
{
    public required string SourceName { get; init; }                       // the `<name>`
    public required IReadOnlyDictionary<string, string> Fields { get; init; } // extracted per the field-map
    public required string RawPayload { get; init; }                       // bounded raw (size-capped)
}
```

### 3. Service interfaces

Namespace `NomNomzBot.Application.CustomEvents`. `Task<Result<T>>` / `Task<Result>`. Impl in `NomNomzBot.Infrastructure/CustomEvents/`.

```csharp
public interface ICustomDataSourceService
{
    Task<Result<PagedList<CustomDataSourceDto>>> ListAsync(Guid broadcasterId, PaginationParams pagination, CancellationToken ct = default);
    // Autocomplete over name/display name for pick-list inputs; empty query = first `limit` by display name; limit clamped.
    Task<Result<IReadOnlyList<CustomDataSourceOptionDto>>> SearchAsync(Guid broadcasterId, string? query, int limit, CancellationToken ct = default);
    Task<Result<CustomDataSourceDto>> GetAsync(Guid broadcasterId, Guid id, CancellationToken ct = default);
    Task<Result<CustomDataSourceDto>> CreateAsync(Guid broadcasterId, Guid actorUserId, UpsertCustomDataSourceRequest request, CancellationToken ct = default);
    Task<Result<CustomDataSourceDto>> UpdateAsync(Guid broadcasterId, Guid id, Guid actorUserId, UpsertCustomDataSourceRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(Guid broadcasterId, Guid id, Guid actorUserId, CancellationToken ct = default);

    // Fires a CustomDataReceivedEvent from a sample payload so the streamer can wire/preview a pipeline.
    Task<Result> TestAsync(Guid broadcasterId, Guid id, string samplePayload, CancellationToken ct = default);

    Task<Result<IReadOnlyList<CustomDataSourcePresetDto>>> ListPresetsAsync(CancellationToken ct = default);

    // One-off GET against the source's EndpointUrl (the SSRF-gated poll egress seam): returns the fetched body plus the flattened leaf `$.foo.bar` key-paths so the streamer picks a key instead of typing a JSONPath blind.
    Task<Result<CustomDataSourceTestFetchDto>> TestFetchAsync(Guid broadcasterId, Guid id, CancellationToken ct = default);

    // Real, counted blast radius of deleting the source (S-CONSEQ): event responses bound to `custom.<name>` + widgets reading the same key. A MINIMUM — template text and code scripts can name it and cannot be read.
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(Guid broadcasterId, Guid id, CancellationToken ct = default);
}

// The single ingest path — extracts fields per the field-map, publishes the event, updates the cached latest value.
// Called by: the CustomData webhook adapter (push), CustomDataPollHostedService (poll), CustomDataSocketHostedService (socket).
public interface ICustomDataIngestService
{
    Task<Result> IngestAsync(Guid broadcasterId, string sourceName, string rawPayload, CancellationToken ct = default);
}

// Auto-discovered presets (Pulsoid, HypeRate, …). One per supported provider.
public interface ICustomDataSourcePreset
{
    string Key { get; }                 // e.g. "pulsoid", "hyperate"
    string DisplayName { get; }
    CustomDataSourceTemplate Template { get; }  // SourceKind, default endpoint, auth kind, default field-map
}

public sealed record UpsertCustomDataSourceRequest(string Name, string DisplayName, string SourceKind, string? PresetKey, string? EndpointUrl, string? AuthSecret, IReadOnlyDictionary<string, string> FieldMap, int? PollIntervalSeconds, bool IsEnabled);
public sealed record CustomDataSourceDto(Guid Id, string Name, string DisplayName, string SourceKind, string? PresetKey, string? EndpointUrl, bool HasAuthSecret, IReadOnlyDictionary<string, string> FieldMap, int? PollIntervalSeconds, bool IsEnabled, DateTime? LastReceivedAt, IReadOnlyDictionary<string, string> FieldErrors);
public sealed record CustomDataSourcePresetDto(string Key, string DisplayName, string SourceKind);
public sealed record CustomDataSourceOptionDto(Guid Id, string Name, string DisplayName);
public sealed record CustomDataSourceTestFetchDto(string RawJson, IReadOnlyList<string> KeyPaths, bool Truncated);
```

`CustomEventTriggerSource` (Singleton, consumes `CustomDataReceivedEvent`) matches bound pipelines/event-responses whose trigger kind is `custom.<SourceName>` and dispatches with the event fields as variables. `CustomDataSocketHostedService` / `CustomDataPollHostedService` (`IHostedService`, `IRunOnceGuard`-guarded) own the socket/poll ingress and call `ICustomDataIngestService`. Push sources are meant to ingest through a new `CustomData` webhook adapter (`webhooks.md`), which resolves the source by `InboundWebhookEndpointId` and calls the same `IngestAsync`. **Not built (S-CUSTOMDATA-PUSH):** the adapter does not exist; a `push` source has no ingress today.

### 4. Pipeline triggers, variables, overlay

- **Trigger:** `custom.<name>` (registered with the trigger registry, `commands-pipelines.md §4.1`, as an `event` kind). The streamer binds any pipeline.
- **Variables:** `{{custom.<name>.<field>}}` (mapped fields), `{{custom.<name>.raw}}` (bounded raw), `{{custom.<name>.at}}` (last-received timestamp) — seeded into the run at dispatch (D4), available to **any** pipeline, not just the triggered one.
- **Overlay:** the "Custom Data" widget (`widgets-overlays.md` catalogue) binds `name` and renders the live value via `IOverlayClient`/`widget_event`. A heart-rate gauge is this widget bound to `heartrate.bpm`.

No new pipeline **actions** — responses use existing actions (`send_message`, `play_tts`, `widget_event`, …).

### 5. REST surface

Controller `CustomDataSourcesController`, `[Route("api/v{version:apiVersion}/custom-data-sources")]`. `[Authorize]`; Gate-2 keys.

| Verb | Path | Request | Response | Gate |
|---|---|---|---|---|
| GET | `/` | — | `PaginatedResponse<CustomDataSourceDto>` | management / Moderator · `customdata:read` |
| GET | `/search` | `?q=&limit=` (default 20) | `StatusResponseDto<IReadOnlyList<CustomDataSourceOptionDto>>` | management / Moderator · `customdata:read` |
| GET | `/{id}` | — | `StatusResponseDto<CustomDataSourceDto>` | management / Moderator · `customdata:read` |
| POST | `/` | `UpsertCustomDataSourceRequest` | `StatusResponseDto<CustomDataSourceDto>` | management / Editor · `customdata:write` |
| PUT | `/{id}` | `UpsertCustomDataSourceRequest` | `StatusResponseDto<CustomDataSourceDto>` | management / Editor · `customdata:write` |
| GET | `/{id}/blast-radius` | — | `StatusResponseDto<BlastRadiusDto>` | management / Editor · `customdata:write` |
| DELETE | `/{id}` | — | `StatusResponseDto<bool>` | management / Editor · `customdata:write` |
| POST | `/{id}/test` | `{ string SamplePayload }` | `StatusResponseDto<bool>` | management / Editor · `customdata:write` |
| POST | `/{id}/test-fetch` | — | `StatusResponseDto<CustomDataSourceTestFetchDto>` | management / Editor · `customdata:write` |
| GET | `/presets` | — | `StatusResponseDto<IReadOnlyList<CustomDataSourcePresetDto>>` | management / Moderator · `customdata:read` |

Seed in `roles-permissions.md`: **`customdata:read`** (`management`, Moderator 10, `Low`), **`customdata:write`** (`management`, Editor 30, `Low`). The trigger *bindings* are ordinary pipeline config (`pipelines:write`).

### 6. DI & testing

No per-module installer (there is no `AddCustomEvents()`): the `AddInfrastructure` scans bind everything (backend-structure.md §4). `ICustomDataSourceService`→`CustomDataSourceService` and `ICustomDataIngestService`→`CustomDataIngestService` (Scoped by the `I<X>Service` convention; no per-entity repository class); `CustomDataSocketHostedService` + `CustomDataPollHostedService` (`AddHostedWorkers`, `IRunOnceGuard`-guarded, started for enabled `socket`/`poll` sources); all `ICustomDataSourcePreset` impls **auto-discovered** (Pulsoid, HypeRate). The `CustomData` webhook adapter registers with `webhooks.md`'s adapter registry (**not built — S-CUSTOMDATA-PUSH**). `CustomDataReceivedEvent` is picked up by the unified event catalog via its `[Event("Custom.<name>", Public)]` attribute — no descriptor registration.

**Tests (prove behavior):** ingesting a raw payload through `IngestAsync` extracts the mapped fields (`$.data.heartRate`→`bpm`), publishes exactly one `CustomDataReceivedEvent`, updates the cached latest value, and stamps `LastReceivedAt`; the `custom.<name>` trigger fires the bound pipeline with `{{custom.<name>.bpm}}` populated, and a **non-triggered** pipeline referencing the same var reads the cached latest (resolver stays I/O-free — the value is in `InitialVariables`); a `poll` source only fetches an allowlisted FQDN (a non-allowlisted URL is rejected at create/update); a disabled source ingests nothing and starts no socket/poll runner; the `CustomData` webhook adapter routes a verified inbound delivery to `IngestAsync` for the right source (**not built — S-CUSTOMDATA-PUSH**); the Pulsoid/HypeRate presets resolve to a `socket` template with the `bpm` field-map; the Automation API receives the event as `Custom.<name>` with the PII-safe projection; rate-limit denial drops the datum without publishing.

### 7. Decisions (resolved)

One generic `custom.<name>` mechanism — trigger + variables + overlay, heart rate as a preset (D1); three ingress kinds push/poll/socket reusing webhooks/egress-allowlist/socket-hosted-service (D2); arbitrary payload + JSON-path field-map (D3); cached latest + journaled events, dispatcher-seeded vars keep the resolver I/O-free (D4); overlay via the existing Custom Data widget + `widget_event` (D5); auto-discovered presets, Pulsoid + HypeRate ship (D6); exposed to the Automation API as `Custom.<name>` (D7); AEAD secrets, rate-limited, opt-in; schema delta **G.13 `CustomDataSource`** + `webhooks` adapter-kind `CustomData` (D8).

## automation-api

> **AS-BUILT vs TARGET.** The **descriptor-based registry ships**: `IAutomationEventRegistry` is fed by hand-written
> `IAutomationEventDescriptor` implementations (`PublicName`, `Description`, `DomainEventType`, `ProjectPayload`), discovered by
> assembly scan in `NomNomzBot.Infrastructure/AutomationApi/Events/` — exposing a new event today means adding one descriptor,
> and only events that have a descriptor are on the stream. The **expose-all event stream** that D6 and §3 (`IAutomationEventRegistry`,
> the `[Event]`/`[NotExposed]`/`[Pii]` attribute projection over the unified event catalog of `dev-platform.md` §1–§2) describe is the
> **target**, not yet built; it is the slice **S-AUTOMATION-EXPOSE-ALL**. Read D6, §2's `Visibility=Internal` audit events, §3's
> `IAutomationEventRegistry` block, §4.2's event rules and §6's "delivers **every** catalog event" test as the target contract.
> The data-plane REST surface in §4.1 is as built.

> **Why.** Streamer.bot's biggest extensibility win is its WebSocket/HTTP server: external surfaces — Stream Deck, Touch Portal, Bitfocus Companion, mobile remotes, custom scripts in any language — connect, **run any action**, **subscribe to the event stream**, read state, and send chat. Our SignalR hubs (`DashboardHub`/`OverlayHub`/`OBSRelayHub`/`AdminHub`) serve our own frontend/overlays over a Microsoft-client transport; they are **not** a language-agnostic third-party surface, and `webhooks.md` is a passive event-adapter layer, not a command/query/subscribe API. This subsystem adds the missing active control surface: a documented **plain WebSocket + REST** API, authed by per-channel scoped tokens, that drives pipelines and streams events to any tool. It is the foundation the first-party **Stream Deck** integration and any community control surface ride on.

### 0. Decisions (binding)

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

### 1. Entities

Domain P. UUIDv7 PK, `BaseEntity` timestamps, soft-delete filter, `BroadcasterId Guid` tenant scope.

| Table | Schema ref | Scope | Key fields (type) |
|---|---|---|---|
| **`AutomationApiToken`** | **P.17 (NEW)** `[soft-delete]` `ITenantScoped` | tenant | `Id Guid` PK; `BroadcasterId Guid` FK→`Channels.Id` Index; `Name string(100)` (label); `TokenHash string(64)` **Unique** (SHA-256 of the secret — the secret is never stored); `TokenPrefix string(16)` (non-secret display id, e.g. `nnzb_ak_AB12`); `ScopesJson text` **[VC:JSON]** (`string[]` ⊆ `invoke`\|`read`\|`events`\|`chat`); `AllowedPipelineIdsJson text?` **[VC:JSON]** (`Guid[]`; null/empty ⇒ any pipeline when `invoke` granted); `LastUsedAt DateTime?`; `ExpiresAt DateTime?` (null ⇒ no expiry); `RevokedAt DateTime?`; `CreatedByUserId Guid` FK→`Users.Id`; `CreatedAt/UpdatedAt/DeletedAt`. **Unique** `(BroadcasterId, Name)`. |

No table for WS sessions or subscriptions (D9) — they live in `IAutomationSessionRegistry` (in-memory, per node).

### 2. Domain events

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

### 3. Service interfaces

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

### 4. The data-plane protocol

#### 4.1 REST (`/automation/v1`, API-token authed)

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

#### 4.2 WebSocket (`/automation/v1/stream`)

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

#### 4.3 Exposure (D7)

The routes/protocol are identical on every profile. Binding is owned by the existing `ExposureModel` (`platform-conventions`): self-host binds localhost + LAN (the operator's own tunnel for remote); SaaS serves it at the managed per-tenant edge. No profile-specific surface.

### 5. REST surface (management plane)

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

### 6. DI & testing

`NomNomzBot.Infrastructure/AutomationApi/DependencyInjection.cs` (`AddAutomationApi()`): `IAutomationApiTokenService`→`AutomationApiTokenService` (Scoped); `IAutomationTokenAuthenticator`→`AutomationTokenAuthenticator` (Scoped); `IAutomationCommandService`→`AutomationCommandService` (Scoped); `AutomationApiTokenRepository` (Scoped); `IAutomationSessionRegistry`→`AutomationSessionRegistry` (Singleton, in-memory); `IAutomationEventRegistry`→`AutomationEventRegistry` (Singleton, **reflects** every `DomainEventBase` subtype into the unified event catalog — attribute-driven, descriptor-free, `dev-platform.md` §2); `IAutomationEventBridge`→`AutomationEventBridge` (Singleton `IHostedService`, subscribes `IEventBus`). The `/automation/v1` route group uses `ApiTokenAuthenticationHandler`; rate-limit buckets resolve through `IRateLimiter` per token.

**Tests (prove behavior):** creating a token returns the plaintext **once** and persists only the hash, with the requested scopes (a second read never exposes the secret); `AuthenticateAsync` accepts a valid secret and rejects an expired/revoked/soft-deleted one and stamps `LastUsedAt`; `InvokePipelineAsync` with scope `invoke` enqueues a `manual`-trigger execution attributed to the token name, while a token lacking `invoke` (or invoking a pipeline outside its `AllowedPipelineIds`) is rejected and **no execution is enqueued**; a `chat`-scoped call reaches `IChatProvider.SendMessageAsync`, a token without `chat` does not; the event bridge delivers a `Supporter.Received` public event **only** to sessions that subscribed to it **and** hold scope `events`, with the **attribute-generated projection** (`[NotExposed]` members absent, `[Pii]` members absent for a Public-tier session), and delivers **every** catalog event (expose-all — an event with no attributes still arrives under its default wire name); rate-limit denial returns `Retry-After` and performs no side effect; rotating/revoking emits the audit events and invalidates the old secret.

### 7. Decisions (resolved)

Plain WebSocket + REST, not SignalR (D1); per-channel scoped hashed API tokens, default-deny scopes + invoke-allowlist, always required (D2); header/first-message auth, never query-param (D3); two planes — JWT management vs token-scoped data (D4); invocation via `TriggerKind=manual` with a synthetic automation actor (D5); curated auto-discovered public event catalog, PII-safe, default-deny, cluster-wide via the shared bus (D6); profile-agnostic surface with exposure owned by `ExposureModel` (D7); rate-limited + audited (D8); schema delta **P.17 `AutomationApiToken`**, no session table, no overlap with `webhooks.md` (D9).

## template-helpers-catalog

Stoney, 2026-10-26: "go for it, you may make it crazy to 1000+ but they have to be useful and nicely organized".

This file is the design for 1000+ template helper forms. It holds no code. It is the input for the build lanes
(section 8). The 18 groups Stoney approved on 2026-10-26 are the scope; every row names a real data source that
was read in this session, or it is in the Cut table (section 7.20).

Status words used below:

- **as-built**: on `master` today (`TemplateHelperRegistry.cs`, `TemplateResolver.cs`), including the `{date:…}`
  expressions. They landed on `master` as commit `bf2487658` (`git log --oneline master -8` lists it second, after
  `e36a1513a`). Commit `e3fa37878` (the same change, from worktree `agent-a84138f1995d34e3f`) is not an ancestor of
  `master` (`git merge-base --is-ancestor e3fa37878 master` printed `NOT_ANCESTOR`), so the catalog names `bf2487658`.
- **not checked**: a fact this session did not read. It is checked before a lane builds on it.

### 1. Facts this design starts from (read this session)

| Fact | Where |
|---|---|
| The registry on `master` has 185 rows: 171 `Literal(`/`Prefixed(` rows plus 14 `DateExpression(` rows (the brief said 173). The command `grep -cE '^\s+(Literal\|Prefixed)\(' TemplateHelperRegistry.cs` prints `172`, because line 163 is the `DateExpression` helper's own `Prefixed(displayKey, …)` call, not a row; `grep -cE '^\s+DateExpression\(' …` prints `14`. | `server/src/NomNomzBot.Application/Abstractions/Templating/TemplateHelperRegistry.cs` |
| The resolver finds placeholders with `\{([^{}]+)\}`: one level, no nesting, no escape. | `TemplateResolver.cs:1687` `VariablePattern()` |
| `{list.pick.…}` and `{custom.…}` expand in pre-passes before the main pass. | `TemplateResolver.cs:117-134` |
| `{transform.<name>:<text>}` runs last, in a depth-bounded loop, so `{transform.upper:{user.name}}` works only because the inner key is replaced first. | `TemplateResolver.cs:167-170`, regex at `:1684` |
| `ExtractPlaceholders` collects the keys first; each group resolves only when `NeedsAny(needed, …)` is true. | `TemplateResolver.cs:140`, `:1365`, `:1373` |
| An unknown key renders as written. | `TemplateResolver.cs:96`, `:160` |
| Save-time validation uses the same one-level regex. | `TemplateHelperValidator.cs` `PlaceholderPattern()` |
| `TemplateHelperCoverageTests` scans the resolver source and the registry and fails when they differ. | `server/tests/NomNomzBot.Infrastructure.Tests/Platform/Templating/TemplateHelperCoverageTests.cs:228`, `:248` |
| Help text keys are `template.helper.<key>` in code and `template_helper_<key>` in `server/i18n/strings/values/strings.xml:5375` and `values-nl/strings.xml:5359`. | strings files |
| The i18n loader already reads several files per language (`strings_attention.xml`, `strings_builtin_replies_*.xml`). | `server/i18n/strings/values/` listing |
| The SDK has `format(template, values)` only, a plain `{name}` fill. There is no `NomNomz.template.render` today. | `server/src/NomNomzBot.Infrastructure/DevPlatform/SdkRuntimeSurface.cs:665-667` |
| The precedent for "one call, typed from a registry" is `streamStats`: `StreamMetricTypeScript` reflects every `IStreamMetric` class into `NnzStreamMetricMap`. | `server/src/NomNomzBot.Infrastructure/DevPlatform/StreamMetricTypeScript.cs` |
| `TemplatesController` serves `GET api/v1/templates/helpers`. | `server/src/NomNomzBot.Api/Controllers/V1/TemplatesController.cs:46` |
| Spec §6.3.2 already designs `if.*` (boolean path and value predicate, depth 8, about 4 KB output, cycle detection). It writes `{{…}}`; the as-built engine uses `{…}`. | `.claude/docs/design/spec/commands-pipelines.md` §6.3.2 |

### 2. Naming rules

1. One style: `{namespace.key}` reads a value. `{namespace.key:args}` calls a helper with arguments.
   A namespace may own one root form `{namespace:args}` (for example `{if:…}`, `{math:…}`, `{date:…}`).
2. Namespaces are lowercase, one word: `text`, `num`, `math`, `if`, `default`, `switch`, `chance`, `pick`, `set`,
   `var`, `include`, `stream`, `channel`, `user`, `target`, `viewer`, `count`, `list`, `music`, `chat`, `tts`,
   `platform`, `poll`, `prediction`, `hypetrain`, `goal`, `charity`, `ad`, `schedule`, `activity`, `emote`,
   `args`, `command`, `fun`, `lookup`, `bot`, `date`, `time`, `event`, `random`, `roll`, `quote`, `giveaway`,
   `currency`, `clip`, `link`.
3. Keys are `camelCase` after the first dot (`user.followAge`), matching the as-built keys. Lookup is not
   case-sensitive (as-built: `StringComparer.OrdinalIgnoreCase`). A capital first letter on a pronoun key
   capitalizes the value (as-built, `TemplateResolver.cs:161`); the rule extends to every text-valued key.
4. `user.*` is the person who triggered the template. `target.*` is the first `@mention` argument. `viewer.*`
   is a stats view of `user`, and `{viewer.x}` stays an alias of `{user.stats.x}`.
5. **Renamed keys are migrated, not kept.** Stoney chose on 2026-10-27: "A one-time database migration rewrites
   every saved template to the new names. No alias code stays." The migration `RewriteRetiredTemplateKeys` rewrites
   the retired keys in every saved template column; the registry holds canonical keys only.
6. Booleans are never printed (spec §6.3.2). A state such as `user.isSub` is a value for `if`, `switch` and
   conditions. The as-built `stream.isLive`, `target.known` and `tts.audioconnected` keep printing `true`/`false`
   as aliases, because templates use them today.

### 3. Argument syntax (shared by every helper)

| Rule | Form | Example |
|---|---|---|
| Key and arguments | the first `:` after the key starts the arguments | `{text.repeat:3\|ha}` |
| Argument separator | `\|` at brace depth 0 | `{if:{user.isSub}\|thanks\|sub for perks}` |
| Nesting | any `{…}` inside an argument is a full placeholder, resolved first (inside out) | `{text.upper:{user.name}}` |
| Lazy branches | `if`, `switch`, `default`, `chance` resolve only the branch they pick | `{if:{stream.isLive}\|{stream.uptime}\|offline}` |
| Optional arguments | `[…]` in the Name column; a missing argument takes the default named in the row | `{num.round:{x}}` = 0 decimals |
| Named arguments | `name=value` inside an argument, for helpers with more than 2 optional arguments | `{text.cut:{chat.message}\|max=200\|end=…}` |
| Escape | `\|` `\:` `\{` `\}` `\\` print the character. In ANY argument, `\s` prints a space and `\n` prints a new line (`\\s` prints a backslash and `s`) | `{text.replace:a\|b\\|c}`, `{text.repeat:3\|rofl\s}` = `rofl rofl rofl ` |
| Literal braces | `{{` prints `{` and `}}` prints `}` (Stoney's group 16) | `{{not a key}}` prints `{not a key}` |
| Quoting | none. Spaces in an argument are kept exactly as written; the resolver never trims one. A helper that prints the argument (text, a separator, a pad, a branch output, a variable value, a pick item) prints the spaces. A helper that reads the argument (a number, a count, a mode, a name, a key, a code, a condition) ignores the spaces around it. Stoney, 2026-10-30: "you should not ignore the whitespace when resolving the string template". `\s` and `\n` also print a space and a new line (see Escape) | `{text.repeat:3\|ha }` = `ha ha ha `; `{text.repeat: 3 \|ha}` = `hahaha`; `{text.pad.left:5\|7\|\s}` |
| Unknown or invalid | renders the token as written and logs one warning (as-built for unknown keys and for `date:`) | `{nope}` prints `{nope}` |
| Limits | nesting depth 8, output 4 KB per render, a cycle in `include`/`set` stops with the token as written | spec §6.3.2 |

**Parser change.** The one-level regex (`TemplateResolver.cs:1687`), the transform regex (`:1684`), the list-pick and
custom-data pre-passes and the validator regex are replaced by **one** tokenizer `TemplateParser` that builds a
small tree (`TextNode`, `HelperNode(key, args[])`). Resolution walks the tree inside out. The as-built
`{transform.x:…}` and `{verb:a|b}` shapes already fit the new rule, so they keep working. The as-built
`{random.pick.a.b.c}` (dots as separators) and `{roll.<name>.<min>.<max>}` keep their dotted form as aliases.

**OPEN DECISION D1 (Stoney): `{{` as a literal brace.** Today `{{user}}` renders `{ViewerOne}`, because the inner
`{user}` matches and the outer braces stay. Stored templates written in the old bot's `{{…}}` style may rely on that.
Making `{{` a literal changes them. Proposal: L1 counts stored templates that hold `{{` (commands, event responses,
timers, pipelines, Discord, webhooks) with one read-only query on the dev box and reports the count. Stoney picks:
(a) `{{` literal, with a one-time data pass that rewrites `{{key}}` to `{key}` per channel; or (b) the escape is
`\{` only and `{{key}}` keeps today's output. Until he picks, L1 builds (b) and `\{`.

### 4. Data-source declaration

Every registry row declares what it needs, so the resolver fetches only what the template uses (today:
`ExtractPlaceholders` plus `NeedsAny`, hand-written per group).

```
TemplateHelperEntry(
    Key,                // canonical key, e.g. "music.queue.position"
    Aliases,            // as-built keys that resolve here
    Arguments,          // typed list: name, kind (text|number|duration|key|list), optional, default
    Contexts,           // as-built TemplateHelperContext set
    EventScoped,        // as-built flag
    Source,             // TemplateDataSource: the provider's fetch group, e.g. MusicQueue, HelixHypeTrain
    Freshness,          // Pure | Seed | Memory | Cached(ttl) | Live
    Scope,              // Channel | Viewer | Target | Global
    Sample,             // fixed sample output (section 5), asserted by tests
    DescriptionKey)     // template_helper_<ns>_<key>
```

Resolution order per render:

1. Parse once into the tree.
2. Collect every `HelperNode` key (also inside branches, so the fetch is planned in one go).
3. Group the nodes by `Source`. Each provider's `PrepareAsync` runs once per source, with every node that needs it
   (one Helix call for `hypetrain.level` and `hypetrain.progress`).
4. `Pure` and `Seed` need no fetch. `Memory` reads `ChannelContext`. `Cached(ttl)` uses `HybridCache` keyed by
   channel and source. `Live` calls the API each render, and only `lookup.*` and `twitch.*` user lookups do that.
5. Sources run in parallel per render, each with the row's timeout; a failed source renders its fallback text.

### 5. Fixed sample data (every Output cell uses this)

Tests render each row against this fixture and assert the Output cell exactly. Random rows run with a seeded
`Random(1)` and the test asserts the value the seed gives; the Output cell shows the allowed set.

| Item | Value |
|---|---|
| Clock | 2026-10-26T14:30:00Z (Monday), channel zone Europe/Amsterdam (15:30 local), language `en` |
| Channel | login `samplechannel`, display `SampleChannel`, Twitch id `123456`, prefix `!` |
| Stream | live since 12:15:00Z (uptime 2h 15m), title `Building a bot`, game `Software and Game Development`, 42 viewers now, peak 57 |
| Last stream | ended 2026-10-24T22:00:00Z, game `Just Chatting` |
| User | `ViewerOne` (login `viewerone`, id `1001`), she/her, Tier 1 sub 7 months, follows since 2025-09-10, VIP no, mod no |
| Target | `ViewerTwo` (login `viewertwo`, id `1002`), he/him, follows since 2026-01-05 |
| Arguments | `!cmd @ViewerTwo hello big world` (4 arguments) |
| Counters | `deaths` = 12, `wins` = 3 (deaths this stream: 4) |
| Pick list | `snacks` = chips, cookies, fruit |
| Viewer stats | ViewerOne: watch 12h 30m, first seen 2025-09-10, 25 messages this stream, 1,204 in total, streak 5 streams, last redemption `Hydrate`, 2,500 points, rank 4, rank 3 has 2,800 |
| Music | now `Song A` by `Artist A`, 1:23 of 3:30, requested by ViewerTwo; 5 songs queued; ViewerOne is at place 3 with 2 songs, her next song starts in 7m 40s |
| Poll | `Best snack?`: chips 12 votes (60%), cookies 8 (40%), 1m 30s left |
| Prediction | `Win?`: Yes 3,000 points (75%), No 1,000 (25%), locks in 45s |
| Hype train | level 3, 60% to level 4, 4m 10s left, record level 5 |
| Goals | followers 1,234 of 1,500; subs 80 of 100 |
| Ads | next ad in 12m, 2 snoozes left, last ad 48m ago |
| Schedule | next segment Friday 2026-10-30 20:00 local, title `Bot night` |
| Chat activity | 18 messages per minute, 33 unique chatters this stream, top chatter today ViewerOne (140) |
| Platforms | Twitch 42, Kick 10, YouTube 8 viewers (60 in total) |
| Bot | name `SampleBot`, version `1.42.0`, up 3d 4h |
| Lookups (stubbed HTTP, never the live service) | Open-Meteo for `Amsterdam`: 12 °C, feels like 10 °C, WMO code 61 (`light rain`), timezone `Europe/Amsterdam`. Frankfurter `EUR` to `USD`: rate `1.162`, date 2026-10-26. Tests stub the `HttpMessageHandler`; they never call the live service. |

### 6. Code shape

**Name: `ITemplateHelperProvider`.** One provider owns one namespace. "Provider" is the word the codebase already uses
for a DI-registered source of something keyed by name (`IThirdPartyEmoteProvider`, `IMusicProvider`,
`IPronounProvider`). "Namespace" alone would clash with the C# keyword in speech and docs.

```csharp
public interface ITemplateHelperProvider
{
    string Namespace { get; }                                     // "music"
    IReadOnlyList<TemplateHelperEntry> Entries { get; }           // its rows, canonical keys and aliases
    ValueTask PrepareAsync(TemplateRenderScope scope,             // one fetch per Source for all nodes
        IReadOnlyCollection<HelperNode> nodes, CancellationToken ct);
    ValueTask<string?> RenderAsync(TemplateRenderScope scope,     // null = render the token as written
        HelperNode node, CancellationToken ct);
}
```

- `TemplateRenderScope` carries the broadcaster id, `ChannelContext`, the seed variables, the clock
  (`TimeProvider`), the channel zone and language, the `set:` variable bag and a per-render cache.
- Seed variables still win over a provider (as-built rule, `TemplateResolver.cs:56`).

**Folder layout** (beside the resolver, by domain, one file per responsibility):

```
server/src/NomNomzBot.Application/Abstractions/Templating/
    ITemplateHelperProvider.cs, ITemplateHelperRegistry.cs, TemplateHelperEntry.cs (grows the fields of section 4),
    TemplateDataSource.cs, HelperNode.cs, TemplateRenderScope.cs
server/src/NomNomzBot.Infrastructure/Platform/Templating/
    TemplateResolver.cs           (thin: parse, plan, dispatch by namespace, join)
    Parsing/TemplateParser.cs, Parsing/TemplateNode.cs
    TemplateHelperRegistry.cs     (the aggregate: every provider's Entries; ForContext)
    Helpers/Text/TextTemplateHelpers.cs          (+ TextTransformCatalog.cs moves here)
    Helpers/Numbers/NumberTemplateHelpers.cs     Helpers/Logic/LogicTemplateHelpers.cs
    Helpers/Stream/StreamTemplateHelpers.cs      Helpers/People/UserTemplateHelpers.cs (user, target, viewer)
    Helpers/Counters/CounterTemplateHelpers.cs   Helpers/Music/MusicTemplateHelpers.cs
    Helpers/LiveEvents/LiveEventTemplateHelpers.cs  Helpers/Ads/AdScheduleTemplateHelpers.cs
    Helpers/Activity/ChatActivityTemplateHelpers.cs Helpers/Emotes/EmoteTemplateHelpers.cs
    Helpers/Chat/ChatFormatTemplateHelpers.cs    Helpers/Platforms/PlatformTemplateHelpers.cs
    Helpers/Arguments/ArgumentTemplateHelpers.cs Helpers/Fun/FunTemplateHelpers.cs
    Helpers/Lookups/LookupTemplateHelpers.cs (+ one client per outside source)
    Helpers/Bot/BotTemplateHelpers.cs            Helpers/Events/EventSeedTemplateHelpers.cs (the seed keys)
    Dates/ (as-built, unchanged; wrapped by Helpers/Dates/DateTemplateHelpers.cs)
server/i18n/strings/values/strings_template_<namespace>.xml   (+ values-nl/ the same file names)
server/tests/NomNomzBot.Infrastructure.Tests/Platform/Templating/Helpers/<Namespace>/…Tests.cs
```

A provider with many keys splits by sub-domain (for example `MusicQueueHelpers` and `MusicNowPlayingHelpers`) when the
file passes one responsibility; no file holds more than one namespace.

**How the 171 + 14 as-built rows move.** L1 moves each as-built row, unchanged in key, context and help key, to the
provider of its namespace (`channel`, `stream` → Stream; `user`, `target`, `viewer`, pronoun grammar → People;
`count`, `list`, `custom` → Counters; `random`, `roll` → Logic; `transform` → Text; `date`, `time` → Dates; the
event-seed keys (`tier`, `bits`, `poll.*`, …) → Events; Discord and playlist seeds → Events). The resolver's
`ResolveBuiltInsAsync` groups move with them as each provider's `PrepareAsync`. The canonical key of each moved row is
in section 7.1; the old key becomes its alias.

**Registry.** The static `TemplateHelperRegistry.All` becomes the injected `ITemplateHelperRegistry` (an aggregate of
every provider's `Entries`). `TemplatesController`, `TemplateHelperValidator`, `TemplateSampleRenderer` and the
TypeScript writer read it. Providers are found by one reflection scan in L1 (the `StreamMetricTypeScript` pattern), so
no lane edits `DependencyInjection.cs`.

**i18n.** Each provider owns `strings_template_<namespace>.xml` in `values` and `values-nl`; key
`template_helper_<namespace>_<key>`. The as-built `template_helper_*` keys stay in `strings.xml` until L1 moves them
(one move, no rename, so no translation is lost). A test asserts every entry has an English and a Dutch string.

**Dashboard and SDK.** The dashboard reads `GET api/v1/templates/helpers?context=` (as-built route) and shows the list
grouped by namespace with search (a shadcn `Command` list; no UI is written in this lane). The SDK types come from the
same registry (section 11).

**Tests that replace `TemplateHelperCoverageTests`' source scan.** (1) Every entry renders its `Sample` against the
fixture of section 5. (2) Every alias resolves to the same output as its canonical key. (3) No two providers claim the
same key or alias. (4) Every entry has both strings. (5) The SDK type file lists exactly the registry keys.

### 7. Catalog

Columns: Name | Example | Output (fixed data, section 5) | Real data source | Lane. One row per helper form.
"pure" means the helper computes from its arguments only, in the named file.

#### 7.1 As-built keys and their canonical names (aliases; nothing breaks)

| Name (as-built key) | Example (canonical) | Output | Real data source | Lane |
|---|---|---|---|---|
| `channel` | `{channel.login}` | samplechannel | `ChannelContext.ChannelName` (`IChannelRegistry.cs`) | L1 |
| `channel.display` | `{channel.display}` | SampleChannel | `ChannelContext.DisplayName` | L1 |
| `channel.id` | `{channel.id}` | 123456 | `ChannelContext.TwitchChannelId` | L1 |
| `streamer` | `{channel.display}` | SampleChannel | `ChannelContext.DisplayName` | L1 |
| `stream.title` | `{stream.title}` | Building a bot | `ChannelContext.CurrentTitle` | L1 |
| `stream.game` | `{stream.game}` | Software and Game Development | `ChannelContext.CurrentGame` | L1 |
| `stream.uptime` | `{stream.uptime}` | 2h 15m | `ChannelContext.WentLiveAt` | L1 |
| `stream.viewers` | `{stream.viewers}` | 42 | `ChannelContext.ViewerCount` | L1 |
| `stream.isLive` | `{stream.isLive}` | true | `ChannelContext.IsLive` | L1 |
| `stream.startedAt` | `{stream.startedAt}` | 2026-10-26T12:15:00.0000000+00:00 | `ChannelContext.WentLiveAt` | L1 |
| `tts.audioconnected` | `{tts.audioConnected}` | true | `TemplateResolver.ResolveAudioSourceConnected` | L1 |
| `status` | `{stream.status}` | live | `ChannelContext.IsLive` | L1 |
| `tense` | `{stream.tense}` | is | pronoun grammar + `IsLive` | L1 |
| `provider` | `{event.platform}` | twitch | event seed | L1 |
| `ad.duration` | `{event.ad.duration}` | 90 | event seed (channel.ad_break.begin) | L1 |
| `ad.when` | `{event.ad.when}` | in 5 minutes | event seed (ad upcoming) | L1 |
| `ad.seconds` | `{event.ad.seconds}` | 300 | event seed | L1 |
| `ad.automatic` | `{event.ad.automatic}` | true | event seed | L1 |
| `poll.title` | `{event.poll.title}` | Best snack? | event seed (channel.poll.*) | L1 |
| `poll.status` | `{event.poll.status}` | completed | event seed | L1 |
| `poll.winner` | `{event.poll.winner}` | chips | event seed | L1 |
| `poll.winner.votes` | `{event.poll.winner.votes}` | 12 | event seed | L1 |
| `poll.winner.percentage` | `{event.poll.winner.percentage}` | 60 | event seed | L1 |
| `poll.results` | `{event.poll.results}` | chips 12, cookies 8 | event seed | L1 |
| `poll.id` | `{event.poll.id}` | poll-1 | event seed | L1 |
| `poll.duration` | `{event.poll.duration}` | 120 | event seed | L1 |
| `poll.choices` | `{event.poll.choices}` | chips, cookies | event seed | L1 |
| `prediction.id` | `{event.prediction.id}` | pred-1 | event seed (channel.prediction.*) | L1 |
| `prediction.title` | `{event.prediction.title}` | Win? | event seed | L1 |
| `prediction.window` | `{event.prediction.window}` | 60 | event seed | L1 |
| `prediction.outcomes` | `{event.prediction.outcomes}` | Yes, No | event seed | L1 |
| `prediction.total_points` | `{event.prediction.totalPoints}` | 4000 | event seed | L1 |
| `prediction.status` | `{event.prediction.status}` | resolved | event seed | L1 |
| `prediction.winner` | `{event.prediction.winner}` | Yes | event seed | L1 |
| `prediction.winner.points` | `{event.prediction.winner.points}` | 3000 | event seed | L1 |
| `prediction.winner.users` | `{event.prediction.winner.users}` | 9 | event seed | L1 |
| `hype_train.id` | `{event.hypetrain.id}` | ht-1 | event seed (channel.hype_train.*) | L1 |
| `hype_train.level` | `{event.hypetrain.level}` | 3 | event seed | L1 |
| `hype_train.total` | `{event.hypetrain.total}` | 1800 | event seed | L1 |
| `hype_train.goal` | `{event.hypetrain.goal}` | 3000 | event seed | L1 |
| `followed_at` | `{event.followedAt}` | 2025-09-10T18:00:00Z | event seed (channel.follow) | L1 |
| `tier` | `{event.tier}` | 1 | event seed (subscribe) | L1 |
| `months` | `{event.months}` | 7 | event seed | L1 |
| `streak` | `{event.streak}` | 7 | event seed | L1 |
| `message` | `{event.message}` | love the stream | event seed | L1 |
| `also_said` | `{event.alsoSaid}` | and hello | event seed | L1 |
| `count` | `{event.count}` | 5 | event seed (gift count) | L1 |
| `anonymous` | `{event.anonymous}` | false | event seed | L1 |
| `bits` | `{event.bits}` | 100 | event seed (cheer) | L1 |
| `gifter` | `{event.gifter}` | ViewerTwo | event seed (gift received) | L1 |
| `gifter.id` | `{event.gifter.id}` | 1002 | event seed | L1 |
| `viewers` | `{event.viewers}` | 25 | event seed (raid) | L1 |
| `reward` | `{event.reward}` | Hydrate | event seed (redemption) | L1 |
| `reward.id` | `{event.reward.id}` | rw-1 | event seed | L1 |
| `redemption.id` | `{event.redemption.id}` | rd-1 | event seed | L1 |
| `cost` | `{event.cost}` | 500 | event seed | L1 |
| `input` | `{event.input}` | play song A | event seed | L1 |
| `moderator` | `{event.moderator}` | ModOne | event seed (ban) | L1 |
| `reason` | `{event.reason}` | spam | event seed | L1 |
| `duration` | `{event.duration}` | 600 | event seed | L1 |
| `broadcaster` | `{event.broadcaster}` | SampleChannel | event seed (stream.online) | L1 |
| `title` | `{event.title}` | Building a bot | event seed | L1 |
| `game` | `{event.game}` | Software and Game Development | event seed | L1 |
| `viewer.name` | `{event.viewer.name}` | ViewerOne | event seed (engagement.*) | L1 |
| `engagement.daysSinceLastSeen` | `{event.engagement.daysSinceLastSeen}` | 14 | event seed | L1 |
| `engagement.streak` | `{event.engagement.streak}` | 5 | event seed | L1 |
| `engagement.months` | `{event.engagement.months}` | 13 | event seed | L1 |
| `engagement.years` | `{event.engagement.years}` | 1 | event seed | L1 |
| `supporter.name` | `{event.supporter.name}` | ViewerOne | event seed (supporter.*) | L1 |
| `supporter.kind` | `{event.supporter.kind}` | tip | event seed | L1 |
| `supporter.amount` | `{event.supporter.amount}` | 5.00 | event seed | L1 |
| `supporter.currency` | `{event.supporter.currency}` | EUR | event seed | L1 |
| `supporter.tier` | `{event.supporter.tier}` | 1 | event seed | L1 |
| `supporter.quantity` | `{event.supporter.quantity}` | 1 | event seed | L1 |
| `supporter.message` | `{event.supporter.message}` | keep going | event seed | L1 |
| `obs.event.<field>` | `{event.obs.<field>}` | Scene 2 | event seed (obs-control.md §6) | L1 |
| `vts.event.<field>` | `{event.vts.<field>}` | Wave | event seed (vtube-studio.md §4) | L1 |
| `time` | `{time.now}` | 15:30:00 | `TimeProvider` + `ChannelContext.Timezone` | L1 |
| `time.utc` | `{time.utc}` | 14:30:00 UTC | `TimeProvider` | L1 |
| `date` | `{date}` | 2026-10-26 | `TimeProvider` + zone | L1 |
| `botname` | `{bot.name}` | SampleBot | `TemplateResolver.GetBotNameAsync` | L1 |
| `random.user` | `{random.chatter}` | ViewerOne or ViewerTwo | `ChannelContext.SessionChatters` | L1 |
| `random.number.<n>` | `{random.number:10}` | 1..10 | pure: `RandomNumberSpec.cs` | L1 |
| `random.number.<min>.<max>[.<step>]` | `{random.number:5\|50\|5}` | 5, 10 … 50 | pure: `RandomNumberSpec.cs` | L1 |
| `roll.<name>.<min>.<max>[.<step>]` | `{roll.love:0\|100}` | 0..100 | pure: `TemplateResolver.ResolveRolls` | L1 |
| `roll.<name>` | `{roll.love}` | the value rolled above | render scope | L1 |
| `roll.<name>.complement` | `{roll.love.complement}` | 100 minus the roll | render scope | L1 |
| `random.pick.<a.b.c>` | `{pick:a\|b\|c}` | a, b or c | `NoImmediateRepeatPicker` | L1 |
| `count.<key>` | `{count.deaths}` | 12 | `INamedCounterService` | L1 |
| `list.pick.<name>` | `{list.pick:snacks}` | chips, cookies or fruit | `IPickListService` | L1 |
| `custom.<name>.<field>` | `{custom.<name>.<field>}` | 21.5 | custom-data latest value (`TemplateResolver.ExpandCustomDataAsync`) | L1 |
| `transform.<name>:<text>` | `{text.<name>:<text>}` | HELLO | pure: `TextTransformCatalog.cs` | L1 |
| `args` | `{args.all}` | @ViewerTwo hello big world | command seed | L1 |
| `args.<n>` | `{args.1}` | @ViewerTwo | command seed | L1 |
| `user` | `{user.display}` | ViewerOne | trigger seed | L1 |
| `user.name` | `{user.login}` | viewerone | trigger seed | L1 |
| `user.id` | `{user.id}` | 1001 | trigger seed | L1 |
| `user.provider` | `{user.platform}` | twitch | trigger seed | L1 |
| `user.accountAge` | `{user.accountAge}` | 4 years, 2 months | `IUserService` (users table) | L1 |
| `user.followAge` | `{user.followAge}` | 1 year, 1 month | `TemplateResolver.ResolveFollowAgeAsync` | L1 |
| `user.pronouns` | `{user.pronouns}` | she/her | `IPronounResolutionService` | L1 |
| `user.messageCount` | `{user.messageCount}` | 1204 | chat messages table (`ResolveUserDbFieldsAsync`) | L1 |
| `user.lastmessage` | `{user.lastMessage}` | hello there | `ResolveLastMessagesAsync` | L1 |
| `user.link` | `{user.link}` | twitch.tv/viewerone | trigger seed | L1 |
| `viewer.messages` | `{user.stats.messages}` | 1,204 | `IViewerAnalyticsService.GetProfileAsync` | L1 |
| `viewer.watchtime` | `{user.stats.watchTime}` | 12h 30m | `ViewerProfileDto.TotalWatchSeconds` | L1 |
| `viewer.firstseen` | `{user.stats.firstSeen}` | 2025-09-10 | `ViewerProfileDto.FirstSeenAt` | L1 |
| `viewer.redemptions` | `{user.stats.redemptions}` | 31 | `ViewerProfileDto.TotalRedemptions` | L1 |
| `viewer.songrequests` | `{user.stats.songRequests}` | 9 | `ViewerProfileDto.TotalSongRequests` | L1 |
| `viewer.commands` | `{user.stats.commands}` | 77 | `ViewerProfileDto.TotalCommandsUsed` | L1 |
| `viewer.days` | `{user.stats.days}` | 412 | `ViewerProfileDto.FirstSeenAt` | L1 |
| `viewer.avgperday` | `{user.stats.avgPerDay}` | 2.9 | `ViewerProfileDto` | L1 |
| `viewer.botpercent` | `{user.stats.botPercent}` | 6% | `ViewerProfileDto` | L1 |
| `viewer.data.<key>` | `{user.data.<key>}` | blue | `IViewerDataService` | L1 |
| `target` | `{target.display}` | ViewerTwo | command seed | L1 |
| `target.name` | `{target.login}` | viewertwo | `ResolveTargetAsync` | L1 |
| `target.displayname` | `{target.display}` | ViewerTwo | `ResolveTargetAsync` | L1 |
| `target.known` | `{target.known}` | true | `ResolveTargetAsync` | L1 |
| `target.id` | `{target.id}` | 1002 | `ResolveTargetAsync` | L1 |
| `target.followAge` | `{target.followAge}` | 9 months | `ResolveFollowAgeAsync` | L1 |
| `target.lastmessage` | `{target.lastMessage}` | gg | `ResolveLastMessagesAsync` | L1 |
| `target.lastmessage.full` | `{target.lastMessage.full}` | gg well played | `ResolveLastMessagesAsync` | L1 |
| `target.randommessage` | `{target.randomMessage}` | gg | `ResolveLastMessagesAsync` | L1 |
| `target.link` | `{target.link}` | twitch.tv/viewertwo | seed | L1 |
| `target.messages` | `{target.stats.messages}` | 310 | `IViewerAnalyticsService` | L1 |
| `target.watchtime` | `{target.stats.watchTime}` | 4h 5m | `IViewerAnalyticsService` | L1 |
| `target.firstseen` | `{target.stats.firstSeen}` | 2026-01-05 | `IViewerAnalyticsService` | L1 |
| `target.redemptions` | `{target.stats.redemptions}` | 4 | `IViewerAnalyticsService` | L1 |
| `target.songrequests` | `{target.stats.songRequests}` | 2 | `IViewerAnalyticsService` | L1 |
| `target.commands` | `{target.stats.commands}` | 12 | `IViewerAnalyticsService` | L1 |
| `target.days` | `{target.stats.days}` | 294 | `IViewerAnalyticsService` | L1 |
| `target.avgperday` | `{target.stats.avgPerDay}` | 1.1 | `IViewerAnalyticsService` | L1 |
| `target.botpercent` | `{target.stats.botPercent}` | 2% | `IViewerAnalyticsService` | L1 |
| `target.data.<key>` | `{target.data.<key>}` | red | `IViewerDataService` | L1 |
| `name` | `{name}` | ViewerTwo | target else user | L1 |
| `link` | `{link}` | twitch.tv/viewertwo | target else user | L1 |
| `subject` | `{subject}` | he | `IPronounResolutionService` | L1 |
| `object` | `{object}` | him | `IPronounResolutionService` | L1 |
| `possessive` | `{possessive}` | his | `IPronounResolutionService` | L1 |
| `presentTense` | `{presentTense}` | is | `IPronounResolutionService` | L1 |
| `genderedTerm` | `{genderedTerm}` | guy | `IPronounResolutionService` | L1 |
| `user.subject` | `{user.subject}` | she | `IPronounResolutionService` | L1 |
| `user.object` | `{user.object}` | her | `IPronounResolutionService` | L1 |
| `user.possessive` | `{user.possessive}` | her | `IPronounResolutionService` | L1 |
| `user.presentTense` | `{user.presentTense}` | is | `IPronounResolutionService` | L1 |
| `user.genderedTerm` | `{user.genderedTerm}` | girl | `IPronounResolutionService` | L1 |
| `user.tense` | `{user.tense}` | is | grammar + `IsLive` | L1 |
| `target.subject` | `{target.subject}` | he | `IPronounResolutionService` | L1 |
| `target.object` | `{target.object}` | him | `IPronounResolutionService` | L1 |
| `target.possessive` | `{target.possessive}` | his | `IPronounResolutionService` | L1 |
| `target.presentTense` | `{target.presentTense}` | is | `IPronounResolutionService` | L1 |
| `target.genderedTerm` | `{target.genderedTerm}` | guy | `IPronounResolutionService` | L1 |
| `target.tense` | `{target.tense}` | is | grammar + `IsLive` | L1 |
| `verb:<sing\|plur>` | `{verb:plays\|play}` | plays | `TemplateResolver.ResolveVerbAgreement` | L1 |
| `user.verb:<sing\|plur>` | `{user.verb:plays\|play}` | plays | `ResolveVerbAgreement` | L1 |
| `target.verb:<sing\|plur>` | `{target.verb:plays\|play}` | plays | `ResolveVerbAgreement` | L1 |
| `channel.name` | `{channel.display}` (Discord) | SampleChannel | Discord seed (`DiscordGoLiveNotificationHandler`) | L1 |
| `channel.title` | `{stream.title}` (Discord) | Building a bot | Discord seed | L1 |
| `channel.game` | `{stream.game}` (Discord) | Software and Game Development | Discord seed | L1 |
| `channel.url` | `{channel.url}` | https://twitch.tv/samplechannel | Discord seed | L1 |
| `stream.url` | `{stream.url}` | https://twitch.tv/samplechannel | Discord seed | L1 |
| `channel.login` | `{channel.login}` | samplechannel | Discord seed | L1 |
| `channel.avatar` | `{channel.avatar}` | https://static-cdn.jtvnw.net/…/avatar.png | Discord seed | L1 |
| `stream.thumbnail` | `{stream.thumbnail}` | https://static-cdn.jtvnw.net/…/thumb.jpg | Discord seed | L1 |
| `raw.message` | `{event.rawMessage}` | hello | Discord seed | L1 |
| `playlist_id` | `{event.playlist.id}` | pl-1 | `PlaylistAddAction` seed | L1 |
| `track_name` | `{event.track.name}` | Song A | `PlaylistAddAction` seed | L1 |
| `music.favorite.track` | `{music.favorite.track}` | Song A | `song_request_favorite` seed | L1 |
| `music.favorite.artist` | `{music.favorite.artist}` | Artist A | `song_request_favorite` seed | L1 |
| `music.favorite.count` | `{music.favorite.count}` | 3 | `song_request_favorite` seed | L1 |
| `music.favorite.outcome` | `{music.favorite.outcome}` | queued | `song_request_favorite` seed | L1 |

#### 7.2 Date expressions (as-built on `master`, commit `bf2487658`; kept as they are)

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `date:<source>` | `{date:now}` | 2026-10-26 15:30 | `Templating/Dates/DateSourceReader.cs` | L1 |
| `date:<source>\|format:<pattern>` | `{date:now\|format:dddd 'the' [o] 'of' MMMM}` | Monday the 26th of October | `Dates/DateOutputFormatter.cs` | L1 |
| `date:<source>\|<+/-amount><unit>` | `{date:now\|+1d\|format:yyyy-MM-dd}` | 2026-10-27 | `Dates/DateCalculator.cs` | L1 |
| `date:<source>\|start:<unit>` | `{date:now\|start:month\|format:yyyy-MM-dd}` | 2026-10-01 | `Dates/DateCalculator.cs` | L1 |
| `date:<source>\|end:<unit>` | `{date:now\|end:day\|format:HH:mm:ss}` | 23:59:59 | `Dates/DateCalculator.cs` | L1 |
| `date:<source>\|next:<weekday>` | `{date:now\|next:friday\|format:ddd d MMM}` | Fri 30 Oct | `Dates/DateCalculator.cs` | L1 |
| `date:<source>\|prev:<weekday>` | `{date:now\|prev:sunday\|format:ddd d MMM}` | Sun 25 Oct | `Dates/DateCalculator.cs` | L1 |
| `date:<source>\|tz:<zone>` | `{date:now\|tz:America/New_York\|format:HH:mm}` | 10:30 | `Dates/DateCalculator.cs` (NodaTime) | L1 |
| `date:<source>\|lang:<language>` | `{date:now\|lang:nl\|format:dddd}` | maandag (Dutch output) | `Dates/DateExpressionContext.cs` | L1 |
| `date:<source>\|relative` | `{date:now\|-3d\|relative}` | 3 days ago | `Dates/DateOutputFormatter.cs` (Humanizer) | L1 |
| `date:<source>\|ordinal` | `{date:now\|ordinal}` | 26th | `Dates/DateOutputFormatter.cs` | L1 |
| `date:<source>\|until[:<unit>]` | `{date:2026-12-25\|until:days}` | 59 days | `Dates/DateSpanFormatter.cs` | L1 |
| `date:<source>\|since[:<unit>]` | `{date:{followed_at}\|since:breakdown}` | 1 year, 1 month, 15 days, 19 hours, 30 minutes | `Dates/DateSpanFormatter.cs` | L1 |
| `date:<source>\|diff:<date>[:<unit>]` | `{date:2026-12-25\|diff:2026-12-31:days}` | 6 days | `Dates/DateSpanFormatter.cs` | L1 |

#### 7.3 `text` — text tools (group 1, lane L2a)

All rows are pure functions in `Helpers/Text/` beside the as-built `TextTransformCatalog.cs`; they work on text
elements (graphemes), as the as-built catalog does. Source column: "pure" = `TextTransformCatalog.cs` (extended).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `text.upper:<t>` | `{text.upper:hello}` | HELLO | pure | L2a |
| `text.lower:<t>` | `{text.lower:HeLLo}` | hello | pure | L2a |
| `text.title:<t>` | `{text.title:big world}` | Big World | pure | L2a |
| `text.sentence:<t>` | `{text.sentence:hello WORLD. bye}` | Hello world. Bye | pure | L2a |
| `text.capitalize:<t>` | `{text.capitalize:hello world}` | Hello world | pure | L2a |
| `text.decapitalize:<t>` | `{text.decapitalize:Hello}` | hello | pure | L2a |
| `text.swapcase:<t>` | `{text.swapcase:Hello}` | hELLO | pure | L2a |
| `text.spaced:<t>` | `{text.spaced:hype}` | h y p e | pure | L2a |
| `text.spaced:<t>\|<sep>` | `{text.spaced:hype\|.}` | h.y.p.e | pure | L2a |
| `text.alternating:<t>` | `{text.alternating:hello}` | HeLlO | pure | L2a |
| `text.mocking:<t>` | `{text.mocking:hello}` | hElLo | pure | L2a |
| `text.spongecase:<t>` | `{text.spongecase:hello world}` | hElLo WoRlD | pure | L2a |
| `text.reverse:<t>` | `{text.reverse:abc}` | cba | pure | L2a |
| `text.reverse.words:<t>` | `{text.reverse.words:hello big world}` | world big hello | pure | L2a |
| `text.trim:<t>` | `{text.trim:  hi  }` | hi | pure | L2a |
| `text.squish:<t>` | `{text.squish:a    b  c}` | a b c | pure | L2a |
| `text.truncate:<n>\|<t>` | `{text.truncate:5\|hello world}` | hello… | pure | L2a |
| `text.cut:<t>\|max=<n>\|end=<s>` | `{text.cut:hello world\|max=8\|end=...}` | hello... | pure | L2a |
| `text.cut.words:<t>\|<n>` | `{text.cut.words:hello big world\|2}` | hello big… | pure | L2a |
| `text.pad.left:<t>\|<n>[\|<c>]` | `{text.pad.left:7\|3\|0}` | 007 | pure | L2a |
| `text.pad.right:<t>\|<n>[\|<c>]` | `{text.pad.right:ab\|4\|.}` | ab.. | pure | L2a |
| `text.center:<t>\|<n>[\|<c>]` | `{text.center:hi\|6\|*}` | \*\*hi\*\* | pure | L2a |
| `text.repeat:<n>\|<t>` | `{text.repeat:3\|ha}` | hahaha | pure | L2a |
| `text.repeat:<n>\|<t>\|<sep>` | `{text.repeat:3\|ha\| }` | ha ha ha | pure | L2a |
| `text.replace:<t>\|<find>\|<with>` | `{text.replace:hello world\|world\|chat}` | hello chat | pure | L2a |
| `text.replace.first:<t>\|<find>\|<with>` | `{text.replace.first:a a a\|a\|b}` | b a a | pure | L2a |
| `text.replace.icase:<t>\|<find>\|<with>` | `{text.replace.icase:Hello\|hello\|bye}` | bye | pure | L2a |
| `text.remove:<t>\|<find>` | `{text.remove:hello world\|o}` | hell wrld | pure | L2a |
| `text.wrap:<t>\|<l>[\|<r>]` | `{text.wrap:hi\|[\|]}` | [hi] | pure | L2a |
| `text.quote:<t>` | `{text.quote:hi}` | "hi" | pure | L2a |
| `text.paren:<t>` | `{text.paren:hi}` | (hi) | pure | L2a |
| `text.lines.wrap:<t>\|<n>` | `{text.lines.wrap:aaa bbb ccc\|7}` | aaa bbb / ccc (2 lines) | pure | L2a |
| `text.words.count:<t>` | `{text.words.count:hello big world}` | 3 | pure | L2a |
| `text.chars.count:<t>` | `{text.chars.count:hello}` | 5 | pure | L2a |
| `text.letters.count:<t>` | `{text.letters.count:a1 b2}` | 2 | pure | L2a |
| `text.lines.count:<t>` | `{text.lines.count:a\nb}` | 2 | pure | L2a |
| `text.count:<t>\|<find>` | `{text.count:banana\|a}` | 3 | pure | L2a |
| `text.word.first:<t>` | `{text.word.first:hello big world}` | hello | pure | L2a |
| `text.word.last:<t>` | `{text.word.last:hello big world}` | world | pure | L2a |
| `text.word:<n>\|<t>` | `{text.word:2\|hello big world}` | big | pure | L2a |
| `text.words.first:<n>\|<t>` | `{text.words.first:2\|hello big world}` | hello big | pure | L2a |
| `text.words.last:<n>\|<t>` | `{text.words.last:2\|hello big world}` | big world | pure | L2a |
| `text.words.from:<n>\|<t>` | `{text.words.from:2\|hello big world}` | big world | pure | L2a |
| `text.words.range:<a>\|<b>\|<t>` | `{text.words.range:1\|2\|hello big world}` | hello big | pure | L2a |
| `text.words.shuffle:<t>` | `{text.words.shuffle:a b c}` | a permutation of a b c | pure (seeded) | L2a |
| `text.words.sort:<t>` | `{text.words.sort:c a b}` | a b c | pure | L2a |
| `text.words.unique:<t>` | `{text.words.unique:a b a}` | a b | pure | L2a |
| `text.word.random:<t>` | `{text.word.random:a b c}` | a, b or c | pure (seeded) | L2a |
| `text.word.longest:<t>` | `{text.word.longest:hi hello yo}` | hello | pure | L2a |
| `text.chars.shuffle:<t>` | `{text.chars.shuffle:abc}` | a permutation of abc | pure (seeded) | L2a |
| `text.first:<n>\|<t>` | `{text.first:3\|hello}` | hel | pure | L2a |
| `text.last:<n>\|<t>` | `{text.last:3\|hello}` | llo | pure | L2a |
| `text.substring:<from>\|<len>\|<t>` | `{text.substring:2\|3\|hello}` | ell | pure | L2a |
| `text.initials:<t>` | `{text.initials:big world}` | BW | pure | L2a |
| `text.slug:<t>` | `{text.slug:Hello Big World!}` | hello-big-world | pure | L2a |
| `text.snake:<t>` | `{text.snake:Hello Big World}` | hello_big_world | pure | L2a |
| `text.kebab:<t>` | `{text.kebab:Hello Big World}` | hello-big-world | pure | L2a |
| `text.camel:<t>` | `{text.camel:hello big world}` | helloBigWorld | pure | L2a |
| `text.pascal:<t>` | `{text.pascal:hello big world}` | HelloBigWorld | pure | L2a |
| `text.hashtag:<t>` | `{text.hashtag:big world}` | #BigWorld | pure | L2a |
| `text.url.encode:<t>` | `{text.url.encode:a b&c}` | a%20b%26c | pure (`Uri.EscapeDataString`) | L2a |
| `text.url.decode:<t>` | `{text.url.decode:a%20b}` | a b | pure | L2a |
| `text.query.encode:<t>` | `{text.query.encode:a b}` | a+b | pure | L2a |
| `text.path.encode:<t>` | `{text.path.encode:a/b c}` | a%2Fb%20c | pure | L2a |
| `text.base64.encode:<t>` | `{text.base64.encode:hi}` | aGk= | pure | L2a |
| `text.base64.decode:<t>` | `{text.base64.decode:aGk=}` | hi | pure | L2a |
| `text.html.strip:<t>` | `{text.html.strip:<b>hi</b>}` | hi | pure | L2a |
| `text.emotes.strip:<t>` | `{text.emotes.strip:hi Kappa there}` | hi there | `ChatEmoteCatalogue.cs` (channel emote names) | L2a |
| `text.links.strip:<t>` | `{text.links.strip:see https://a.b now}` | see now | pure | L2a |
| `text.mentions.strip:<t>` | `{text.mentions.strip:@ViewerTwo hi}` | hi | pure | L2a |
| `text.digits:<t>` | `{text.digits:a1b22}` | 122 | pure | L2a |
| `text.letters:<t>` | `{text.letters:a1b2}` | ab | pure | L2a |
| `text.vowels.remove:<t>` | `{text.vowels.remove:hello}` | hll | pure | L2a |
| `text.censor:<t>\|<word>` | `{text.censor:you noob\|noob}` | you \*\*\*\* | pure | L2a |
| `text.mask:<t>\|<keep>` | `{text.mask:secret\|2}` | \*\*\*\*et | pure | L2a |
| `text.smallcaps:<t>` | `{text.smallcaps:hello}` | ʜᴇʟʟᴏ | pure (Unicode map) | L2a |
| `text.upsidedown:<t>` | `{text.upsidedown:hello}` | ollǝɥ | pure (Unicode map) | L2a |
| `text.fullwidth:<t>` | `{text.fullwidth:hi}` | ｈｉ | pure (Unicode map) | L2a |
| `text.bold:<t>` | `{text.bold:hi}` | 𝐡𝐢 | pure (Unicode math bold) | L2a |
| `text.italic:<t>` | `{text.italic:hi}` | 𝘩𝘪 | pure (Unicode math italic) | L2a |
| `text.monospace:<t>` | `{text.monospace:hi}` | 𝚑𝚒 | pure (Unicode math mono) | L2a |
| `text.script:<t>` | `{text.script:hi}` | 𝒽𝒾 | pure (Unicode math script) | L2a |
| `text.bubble:<t>` | `{text.bubble:hi}` | ⓗⓘ | pure (Unicode circled) | L2a |
| `text.squared:<t>` | `{text.squared:HI}` | 🄷🄸 | pure (Unicode squared) | L2a |
| `text.strike:<t>` | `{text.strike:hi}` | h̶i̶ | pure (U+0336) | L2a |
| `text.underline:<t>` | `{text.underline:hi}` | h̲i̲ | pure (U+0332) | L2a |
| `text.superscript:<t>` | `{text.superscript:hi}` | ʰⁱ | pure (Unicode map) | L2a |
| `text.plain:<t>` | `{text.plain:𝐡𝐢 ⓗⓘ}` | hi hi | pure (NFKC fold; `MessageNormalizer.cs` style) | L2a |
| `text.leet:<t>` | `{text.leet:leet}` | l337 | pure | L2a |
| `text.rot13:<t>` | `{text.rot13:hello}` | uryyb | pure | L2a |
| `text.uwu:<t>` | `{text.uwu:really}` | weawwy | pure | L2a |
| `text.clap:<t>` | `{text.clap:big world}` | big 👏 world | pure | L2a |
| `text.clap:<t>\|<sep>` | `{text.clap:big world\|🔥}` | big 🔥 world | pure | L2a |
| `text.stutter:<t>` | `{text.stutter:hello}` | h-hello | pure | L2a |
| `text.yell:<t>` | `{text.yell:hello}` | HELLO! | pure | L2a |
| `text.plural:<n>\|<one>\|<many>` | `{text.plural:3\|sub\|subs}` | subs | pure | L2a |
| `plural:<n>\|<one>\|<many>` | `{plural:1\|sub\|subs}` | sub | pure (root alias of `text.plural`) | L2a |
| `text.plural.count:<n>\|<one>\|<many>` | `{text.plural.count:3\|sub\|subs}` | 3 subs | pure | L2a |
| `text.plural.auto:<n>\|<word>` | `{text.plural.auto:2\|box}` | boxes | pure (Humanizer `Pluralize`, dependency added by `bf2487658`) | L2a |
| `text.singular:<word>` | `{text.singular:boxes}` | box | pure (Humanizer `Singularize`) | L2a |
| `text.article:<word>` | `{text.article:apple}` | an apple | pure (English only; other languages return the word) | L2a |
| `text.possessive:<name>` | `{text.possessive:James}` | James' | pure | L2a |
| `text.join.and:<a>\|<b>\|<c>` | `{text.join.and:a\|b\|c}` | a, b and c | pure (channel language word for "and") | L2a |
| `text.join.or:<a>\|<b>\|<c>` | `{text.join.or:a\|b\|c}` | a, b or c | pure | L2a |
| `text.length.fit:<t>\|<n>` | `{text.length.fit:hello\|3}` | hel | pure (no ending) | L2a |
| `text.lines.first:<t>` | `{text.lines.first:a\nb}` | a | pure | L2a |
| `text.lines.join:<t>\|<sep>` | `{text.lines.join:a\nb\| / }` | a / b | pure | L2a |
| `text.escape.chat:<t>` | `{text.escape.chat:/ban x}` | ⁄ban x (a leading slash or dot is neutralised so chat never runs a command) | pure | L2a |

#### 7.4 `num` and `math` — numbers and math (group 2, lane L2b)

Pure functions in `Helpers/Numbers/`. Number words, ordinals and Roman numerals use Humanizer (added by commit
`bf2487658` through `Directory.Packages.props`). Number and currency formats use `CultureInfo` of the channel
language (`ChannelContext.Language`); that commit turned `InvariantGlobalization` off, so `nl` formats render.
`math` uses a small safe expression evaluator (numbers, `+ - * / % ^ ( )`, the functions listed): no variables
other than resolved placeholders, no code. **Not checked:** which evaluator library; L2b picks one in its slice and
records it (or writes a 100-line shunting-yard parser, which is allowed: no library is a dependency rule here).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `math:<expr>` | `{math:{event.bits}/100}` (bits 250) | 2.5 | pure | L2b |
| `math:<expr>` precedence | `{math:2+3*4}` | 14 | pure | L2b |
| `math:<expr>` brackets | `{math:(2+3)*4}` | 20 | pure | L2b |
| `math:<expr>` power | `{math:2^10}` | 1024 | pure | L2b |
| `math:<expr>` modulo | `{math:17%5}` | 2 | pure | L2b |
| `math:<expr>` with counter | `{math:{count.deaths}*2}` | 24 | pure + `INamedCounterService` | L2b |
| `math.sqrt:<n>` | `{math.sqrt:81}` | 9 | pure | L2b |
| `math.abs:<n>` | `{math.abs:-4}` | 4 | pure | L2b |
| `math.floor:<n>` | `{math.floor:2.7}` | 2 | pure | L2b |
| `math.ceil:<n>` | `{math.ceil:2.1}` | 3 | pure | L2b |
| `math.pow:<a>\|<b>` | `{math.pow:3\|3}` | 27 | pure | L2b |
| `math.log:<n>[\|<base>]` | `{math.log:100\|10}` | 2 | pure | L2b |
| `math.add:<a>\|<b>` | `{math.add:2\|3}` | 5 | pure | L2b |
| `math.sub:<a>\|<b>` | `{math.sub:5\|3}` | 2 | pure | L2b |
| `math.mul:<a>\|<b>` | `{math.mul:4\|3}` | 12 | pure | L2b |
| `math.div:<a>\|<b>` | `{math.div:7\|2}` | 3.5 | pure | L2b |
| `math.div.int:<a>\|<b>` | `{math.div.int:7\|2}` | 3 | pure | L2b |
| `math.mod:<a>\|<b>` | `{math.mod:7\|2}` | 1 | pure | L2b |
| `math.sum:<a>\|<b>\|…` | `{math.sum:1\|2\|3}` | 6 | pure | L2b |
| `math.avg:<a>\|<b>\|…` | `{math.avg:1\|2\|6}` | 3 | pure | L2b |
| `math.median:<a>\|…` | `{math.median:1\|9\|3}` | 3 | pure | L2b |
| `num.min:<a>\|<b>\|…` | `{num.min:4\|9\|2}` | 2 | pure | L2b |
| `num.max:<a>\|<b>\|…` | `{num.max:4\|9\|2}` | 9 | pure | L2b |
| `num.clamp:<n>\|<min>\|<max>` | `{num.clamp:120\|0\|100}` | 100 | pure | L2b |
| `num.round:<n>[\|<places>]` | `{num.round:2.456\|2}` | 2.46 | pure | L2b |
| `num.round:<n>` | `{num.round:2.5}` | 3 (away from zero) | pure | L2b |
| `num.truncate:<n>` | `{num.truncate:2.9}` | 2 | pure | L2b |
| `num.percent:<part>\|<whole>` | `{num.percent:1234\|1500}` | 82% | pure | L2b |
| `num.percent:<part>\|<whole>\|<places>` | `{num.percent:1234\|1500\|1}` | 82.3% | pure | L2b |
| `num.percentOf:<p>\|<n>` | `{num.percentOf:10\|250}` | 25 | pure | L2b |
| `num.ratio:<a>\|<b>` | `{num.ratio:3\|12}` | 1:4 | pure | L2b |
| `num.diff:<a>\|<b>` | `{num.diff:2800\|2500}` | 300 | pure | L2b |
| `num.format:<n>` | `{num.format:1234}` | 1,234 | pure (channel culture) | L2b |
| `num.format:<n>` (Dutch channel) | `{num.format:1234}` | 1.234 (Dutch output) | pure | L2b |
| `num.format:<n>\|<places>` | `{num.format:1234.5\|2}` | 1,234.50 | pure | L2b |
| `num.compact:<n>` | `{num.compact:1234}` | 1.2k | pure | L2b |
| `num.compact:<n>` millions | `{num.compact:3400000}` | 3.4M | pure | L2b |
| `num.compact:<n>` billions | `{num.compact:2100000000}` | 2.1B | pure | L2b |
| `num.ordinal:<n>` | `{num.ordinal:3}` | 3rd | Humanizer `Ordinalize` | L2b |
| `num.ordinal:<n>` (Dutch channel) | `{num.ordinal:3}` | 3e (Dutch output) | Humanizer | L2b |
| `num.ordinal.words:<n>` | `{num.ordinal.words:3}` | third | Humanizer `ToOrdinalWords` | L2b |
| `num.words:<n>` | `{num.words:42}` | forty-two | Humanizer `ToWords` | L2b |
| `num.words:<n>` (Dutch channel) | `{num.words:42}` | tweeënveertig (Dutch output) | Humanizer | L2b |
| `num.roman:<n>` | `{num.roman:2026}` | MMXXVI | Humanizer `ToRoman` | L2b |
| `num.fromRoman:<r>` | `{num.fromRoman:XIV}` | 14 | Humanizer `FromRoman` | L2b |
| `num.currency:<n>` | `{num.currency:5}` | €5.00 (channel currency) | pure; currency code from `ICurrencyConfigService`? see D2 | L2b |
| `num.currency:<n>\|<code>` | `{num.currency:5\|USD}` | $5.00 | pure (ISO 4217 + culture) | L2b |
| `num.currency.compact:<n>\|<code>` | `{num.currency.compact:1500\|USD}` | $1.5k | pure | L2b |
| `num.bytes:<n>` | `{num.bytes:1536}` | 1.5 KB | Humanizer `Bytes` | L2b |
| `num.duration:<seconds>` | `{num.duration:8100}` | 2h 15m | pure (`TemplateResolver.FormatUptime` style) | L2b |
| `num.duration.long:<seconds>` | `{num.duration.long:8100}` | 2 hours, 15 minutes | Humanizer `TimeSpan.Humanize(2)` | L2b |
| `num.duration.clock:<seconds>` | `{num.duration.clock:83}` | 1:23 | pure | L2b |
| `num.sign:<n>` | `{num.sign:5}` | +5 | pure | L2b |
| `num.abs:<n>` | `{num.abs:-5}` | 5 | pure | L2b |
| `num.parity:<n>` | `{num.parity:7}` | odd | pure (word, channel language) | L2b |
| `num.isEven:<n>` | `{if:{num.isEven:8}\|even\|odd}` | even | pure (boolean for `if`) | L2b |
| `num.between:<n>\|<a>\|<b>` | `{if:{num.between:5\|1\|10}\|in range\|out}` | in range | pure (boolean) | L2b |
| `num.parse:<t>` | `{num.parse:1.2k}` | 1200 | pure | L2b |
| `num.digits:<n>` | `{num.digits:12345}` | 5 | pure | L2b |
| `num.digitSum:<n>` | `{num.digitSum:123}` | 6 | pure | L2b |
| `num.inc:<n>` | `{num.inc:4}` | 5 | pure | L2b |
| `num.dec:<n>` | `{num.dec:4}` | 3 | pure | L2b |
| `num.hex:<n>` | `{num.hex:255}` | FF | pure | L2b |
| `num.binary:<n>` | `{num.binary:5}` | 101 | pure | L2b |
| `num.convert:<n>\|<from>\|<to>` length | `{num.convert:10\|km\|mi}` | 6.21 | pure (fixed unit table) | L2b |
| `num.convert:<n>\|c\|f` temperature | `{num.convert:20\|c\|f}` | 68 | pure | L2b |
| `num.convert:<n>\|kg\|lb` | `{num.convert:2\|kg\|lb}` | 4.41 | pure | L2b |
| `num.convert:<n>\|cm\|in` | `{num.convert:180\|cm\|in}` | 70.87 | pure | L2b |
| `num.convert:<n>\|cm\|ft` | `{num.convert:180\|cm\|ft}` | 5'11" | pure | L2b |
| `num.bar:<value>\|<max>` | `{num.bar:6\|10}` | ██████░░░░ | pure (alias of `meter`) | L2b |
| `meter:<percent>` | `{meter:60}` | ██████░░░░ 60% | pure (group 17) | L2b |
| `meter:<percent>\|<width>` | `{meter:60\|5}` | ███░░ 60% | pure | L2b |
| `meter:<percent>\|<width>\|<full>\|<empty>` | `{meter:60\|5\|🟩\|⬜}` | 🟩🟩🟩⬜⬜ 60% | pure | L2b |
| `meter.plain:<percent>` | `{meter.plain:60}` | ██████░░░░ | pure (no number) | L2b |
| `meter.hearts:<percent>` | `{meter.hearts:60}` | ❤️❤️❤️🖤🖤 | pure | L2b |
| `meter.stars:<n>\|<max>` | `{meter.stars:3\|5}` | ★★★☆☆ | pure | L2b |

**OPEN DECISION D2 (Stoney): the channel currency.** `num.currency:<n>` with no code needs a channel currency. The
channel settings hold a language and a zone (`ChannelContext.Language`, `.Timezone`), not a money currency
(`ICurrencyConfigService` is the loyalty-points economy, not money; read 2026-10-26). Options: (a) no default, the
code is a required argument; (b) a new channel setting `MoneyCurrency` (neutral default `USD`, editable). Until he
picks, L2b builds (a) and the no-code row renders the number with 2 decimals and no symbol.

#### 7.5 Logic, composing and random (groups 3 and 16, lane L2c)

Pure in `Helpers/Logic/` unless the row names a service. `if` follows spec §6.3.2 (boolean path and value
predicate); this catalog adds the root form `{if:<value>|<then>|<else>}`, where `<value>` is true when it is a
non-empty text that is not `false`, `0` or `no`.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `if:<value>\|<then>\|<else>` | `{if:{user.isSub}\|thanks sub!\|sub for perks}` | thanks sub! | pure + `user.isSub` | L2c |
| `if:<value>\|<then>` | `{if:{user.isVip}\|💎}` | (empty: not VIP) | pure | L2c |
| `if.<path>:<then>\|<else>` | `{if.stream.live:on\|off}` | on | spec §6.3.2 form A | L2c |
| `if.<path>.equals:<v>:<then>\|<else>` | `{if.user.login.equals:viewerone:hi me\|hi}` | hi me | spec §6.3.2 form B | L2c |
| `if.<path>.iequals:<v>:…` | `{if.user.login.iequals:VIEWERONE:yes\|no}` | yes | spec §6.3.2 | L2c |
| `if.<path>.contains:<v>:…` | `{if.args.all.contains:hello:hi back\|}` | hi back | spec §6.3.2 | L2c |
| `if.<path>.startswith:<v>:…` | `{if.args.1.startswith:@:mention\|word}` | mention | spec §6.3.2 | L2c |
| `if.<path>.endswith:<v>:…` | `{if.args.all.endswith:world:yes\|no}` | yes | spec §6.3.2 | L2c |
| `if.<path>.matches:<re>:…` | `{if.args.2.matches:^h:h-word\|other}` | h-word | spec §6.3.2 (`IRegexMatcher`, spec §6.4, not checked) | L2c |
| `if.<path>.gt:<n>:…` | `{if.count.deaths.gt:10:rough day\|ok}` | rough day | spec §6.3.2 | L2c |
| `if.<path>.lt:<n>:…` | `{if.stream.viewers.lt:10:cozy\|busy}` | busy | spec §6.3.2 | L2c |
| `if.<path>.gte:<n>:…` | `{if.user.months.gte:6:veteran\|new}` | veteran | spec §6.3.2 | L2c |
| `if.<path>.lte:<n>:…` | `{if.count.wins.lte:3:keep going\|great}` | keep going | spec §6.3.2 | L2c |
| `if.not:<value>\|<then>\|<else>` | `{if.not:{user.isMod}\|not a mod\|mod}` | not a mod | pure | L2c |
| `if.all:<a>\|<b>\|<then>\|<else>` | `{if.all:{user.isSub}\|{stream.isLive}\|both\|no}` | both | pure | L2c |
| `if.any:<a>\|<b>\|<then>\|<else>` | `{if.any:{user.isMod}\|{user.isSub}\|yes\|no}` | yes | pure | L2c |
| `if.empty:<value>\|<then>\|<else>` | `{if.empty:{args.1}\|who?\|hi {args.1}}` | hi @ViewerTwo | pure | L2c |
| `default:<value>\|<fallback>` | `{default:{stream.game}\|nothing}` | Software and Game Development | pure | L2c |
| `default:<value>\|<fallback>` (empty) | `{default:{args.5}\|nobody}` | nobody | pure | L2c |
| `coalesce:<a>\|<b>\|<c>` | `{coalesce:{args.5}\|{target.display}\|{user.display}}` | ViewerTwo | pure | L2c |
| `switch:<value>\|<case>=<out>\|…\|<else>` | `{switch:{user.pronouns}\|she/her=queen\|he/him=king\|royal}` | queen | pure | L2c |
| `switch.range:<n>\|<upTo>=<out>\|…` | `{switch.range:{count.deaths}\|5=fine\|10=hmm\|oof}` | oof | pure | L2c |
| `chance:<percent>\|<then>[\|<else>]` | `{chance:10\|jackpot!\|no luck}` | jackpot! (10%) or no luck | pure (seeded) | L2c |
| `pick:<a>\|<b>\|<c>` | `{pick:rock\|paper\|scissors}` | rock, paper or scissors | `NoImmediateRepeatPicker` (`Application/Common/Picking`) | L2c |
| `pick.weighted:<w>=<a>\|<w>=<b>` | `{pick.weighted:1=rare\|9=common}` | common (90%) or rare | pure (seeded) | L2c |
| `pick.n:<n>\|<a>\|<b>\|<c>` | `{pick.n:2\|a\|b\|c}` | 2 of a, b, c | pure (seeded) | L2c |
| `pick.shuffle:<a>\|<b>\|<c>` | `{pick.shuffle:a\|b\|c}` | a permutation, joined with ", " | pure (seeded) | L2c |
| `random.number:<max>` | `{random.number:6}` | 1..6 | `RandomNumberSpec.cs` | L2c |
| `random.number:<min>\|<max>[\|<step>]` | `{random.number:10\|50\|10}` | 10, 20 … 50 | `RandomNumberSpec.cs` | L2c |
| `random.decimal:<min>\|<max>\|<places>` | `{random.decimal:0\|1\|2}` | 0.00..1.00 | pure (seeded) | L2c |
| `random.percent` | `{random.percent}` | 0%..100% | pure (seeded) | L2c |
| `random.bool` | `{if:{random.bool}\|heads\|tails}` | heads or tails | pure (seeded) | L2c |
| `random.letter` | `{random.letter}` | A..Z | pure (seeded) | L2c |
| `random.color` | `{random.color}` | #3FA7D6 (a hex color) | pure (seeded) | L2c |
| `random.chatter` | `{random.chatter}` | ViewerOne or ViewerTwo | `ChannelContext.SessionChatters` | L2c |
| `random.chatter.weighted` | `{random.chatter.weighted}` | ViewerOne (more likely: more messages) | `ChannelContext.SessionChatters` + chat messages this stream (`IChatSearchService`) | L2c |
| `random.chatter.notMe` | `{random.chatter.notMe}` | ViewerTwo | `ChannelContext.SessionChatters` minus user | L2c |
| `random.chatter.sub` | `{random.chatter.sub}` | ViewerOne | `SessionChatters` + subscriber rows (`ViewerProfileDto.IsSubscriber`) | L2c |
| `random.chatter.mention` | `{random.chatter.mention}` | @ViewerOne | `ChannelContext.SessionChatters` | L2c |
| `random.quote` | `{random.quote}` | #12 "that was close" (ViewerTwo, 2026-03-01) | `IQuoteService.GetRandomAsync` | L2c |
| `quote:<n>` | `{quote:12}` | #12 "that was close" | `IQuoteService.GetAsync` | L2c |
| `quote.text:<n>` | `{quote.text:12}` | that was close | `QuoteDto.Text` | L2c |
| `quote.author:<n>` | `{quote.author:12}` | ViewerTwo | `QuoteDto.QuotedDisplayName` | L2c |
| `quote.game:<n>` | `{quote.game:12}` | Just Chatting | `QuoteDto.ContextGame` | L2c |
| `quote.date:<n>` | `{quote.date:12}` | 2026-03-01 | `QuoteDto.QuotedAt` | L2c |
| `quote.count` | `{quote.count}` | 48 | `IQuoteService.ListAsync` total | L2c |
| `quote.latest` | `{quote.latest}` | #48 "chat is wild" | `IQuoteService.ListAsync` | L2c |
| `set:<name>=<value>` | `{set:x={user.display}}hi {x}` | hi ViewerOne | render scope (`TemplateRenderScope` variable bag) | L2c |
| `var.<name>` | `{set:x=5}{var.x}` | 5 | render scope | L2c |
| `{<name>}` after `set` | `{set:greet=hey}{greet}` | hey | render scope (a set name shadows no registered key; a clash is a save-time error) | L2c |
| `include.cmd:<name>` | `{include.cmd:hug}` | the `!hug` reply rendered for this user (renamed from `include.command` on 2026-10-27; `{command.*}` is the running command, see 7.16) | `ChannelContext.Commands` (`CachedCommand`) + `ITemplateResolver` | L2c |
| `include.builtin:<key>` | `{include.builtin:uptime}` | the reply of a built-in that only reads and that any viewer may use (`WhisperSafe`, level 0), run as the viewer who triggered the template; any other built-in prints as written | `IBuiltinCommandCatalog` + `IBuiltinCommand.ExecuteAsync` | L2c |
| `include.list:<name>\|<n>` | `{include.list:snacks\|2}` | cookies | `IPickListService` | L2c |
| `pick.inline:<a>;<b>;<c>` | `{pick.inline:a;b;c}` | a, b or c (Stoney's "pick list inline"; `;` lets `\|` stay inside items) | `NoImmediateRepeatPicker` | L2c |
| `literal:<t>` | `{literal:{user}}` | {user} (nothing inside resolves) | pure | L2c |
| `{{` / `}}` | `{{x}}` | {x} (D1) | parser | L1 |
| `\{` / `\}` | `\{x\}` | {x} | parser | L1 |
| `nothing` | `a{nothing}b` | ab (for empty branches that read clearly) | pure | L2c |
| `newline` | `a{newline}b` | a + line break (Discord, webhooks; chat replaces with a space) | pure | L2c |
| `space` | `a{space}b` | a b | pure | L2c |
| `pipe` | `a{pipe}b` | a\|b | pure | L2c |
| `zws` | `@{zws}everyone` | @​everyone (zero-width space blocks a mention) | pure | L2c |

#### 7.6 `stream`, `channel`, `clip` — stream data (group 4, lane L2d)

Sources: `ChannelContext` (`server/src/NomNomzBot.Domain/Platform/Interfaces/IChannelRegistry.cs`: `IsLive`,
`WentLiveAt`, `LastStreamStartedAt`, `ViewerCount`, `CurrentTitle`, `CurrentGame`, `MessageCount`, `CommandsUsed`,
`SessionChatters`); `IStreamStatsService` (`Application/Dashboard/Services/IStreamStatsService.cs`, the
`IStreamMetric` classes in `Infrastructure/Dashboard/Stats/`: peakViewers, followers, newFollowers, subs, gifters,
selfSubs, bits, raidsIn, hypeTrain, redemptions, songRequesters, chat, topChatters, commandsRun, duration);
`IChannelAnalyticsService` (`Application/Contracts/Analytics/IChannelAnalyticsService.cs`: `ListStreamsAsync`,
`GetStreamAsync` → `StreamAnalyticsDto`, `GetSummaryAsync`, `GetTopCommandsAsync`); `IRaidHistoryReader`
(`Application/Raids/IRaidHistoryReader.cs` → `RaidStats(Count, LastAt)`); `ITwitchClipsApi`, `ITwitchChannelsApi`,
`ITwitchStreamsApi`, `ITwitchSubscriptionsApi`, `ITwitchVideosApi`, `ITwitchTeamsApi` (`Application/Contracts/Twitch/`).
Freshness: `ChannelContext` = Memory; stream metrics = Cached(30 s); Helix = Cached(60 s).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `stream.uptime.long` | `{stream.uptime.long}` | 2 hours, 15 minutes | `ChannelContext.WentLiveAt` + Humanizer | L2d |
| `stream.uptime.clock` | `{stream.uptime.clock}` | 2:15:00 | `ChannelContext.WentLiveAt` | L2d |
| `stream.uptime.minutes` | `{stream.uptime.minutes}` | 135 | `ChannelContext.WentLiveAt` | L2d |
| `stream.uptime.hours` | `{stream.uptime.hours}` | 2.25 | `ChannelContext.WentLiveAt` | L2d |
| `stream.uptime.since` | `{stream.uptime.since}` | live since 13:15 | `WentLiveAt` + channel zone | L2d |
| `stream.startedAt.local` | `{stream.startedAt.local}` | 13:15 | `WentLiveAt` + zone | L2d |
| `stream.startedAt.relative` | `{stream.startedAt.relative}` | 2 hours ago | `WentLiveAt` + Humanizer | L2d |
| `stream.status` | `{stream.status}` | live | `ChannelContext.IsLive` | L2d |
| `stream.isLive` (bool) | `{if:{stream.isLive}\|on air\|off air}` | on air | `ChannelContext.IsLive` | L2d |
| `stream.id` | `{stream.id}` | 40123456789 | `ChannelContext.CurrentStreamId` | L2d |
| `stream.title.short:<n>` | `{stream.title.short:8}` | Building… | `CurrentTitle` | L2d |
| `stream.game.short` | `{stream.game.short}` | Software and Game Dev… (40 chars) | `CurrentGame` | L2d |
| `stream.game.link` | `{stream.game.link}` | https://twitch.tv/directory/category/software-and-game-development | `CurrentGame` (slug, pure) | L2d |
| `stream.game.boxart` | `{stream.game.boxart}` | https://static-cdn.jtvnw.net/ttv-boxart/…-285x380.jpg | `ITwitchGamesApi.GetGamesAsync` | L2d |
| `stream.viewers.compact` | `{stream.viewers.compact}` | 42 | `ChannelContext.ViewerCount` | L2d |
| `stream.viewers.peak` | `{stream.viewers.peak}` | 57 | `PeakViewersMetric.cs` | L2d |
| `stream.viewers.average` | `{stream.viewers.average}` | 44 | viewer-count samples (`StreamFactReader.cs`; not checked for an average field, L2d checks) | L2d |
| `stream.viewers.peakAt` | `{stream.viewers.peakAt}` | 14:05 | `PeakViewersMetric.cs` (time: not checked) | L2d |
| `stream.followers.new` | `{stream.followers.new}` | 6 | `NewFollowersMetric.cs` | L2d |
| `stream.followers.newList` | `{stream.followers.newList}` | ViewerOne, ViewerTwo | `StreamStatsDto.NewFollowers` | L2d |
| `stream.followers.latest` | `{stream.followers.latest}` | ViewerTwo | `StreamStatsDto.NewFollowers` (last) | L2d |
| `stream.subs.new` | `{stream.subs.new}` | 3 | `SubsMetric.cs` (`new`) | L2d |
| `stream.subs.resubs` | `{stream.subs.resubs}` | 2 | `SubsMetric.cs` (`resub`) | L2d |
| `stream.subs.gifted` | `{stream.subs.gifted}` | 5 | `SubsMetric.cs` (`gift`) | L2d |
| `stream.subs.total` | `{stream.subs.total}` | 10 | `SubsMetric.cs` (`total`) | L2d |
| `stream.subs.topGifter` | `{stream.subs.topGifter}` | ViewerTwo | `GiftersMetric.cs` | L2d |
| `stream.subs.selfSubs` | `{stream.subs.selfSubs}` | 1 | `SelfSubsMetric.cs` | L2d |
| `stream.bits.total` | `{stream.bits.total}` | 1,250 | `BitsMetric.cs` | L2d |
| `stream.bits.top` | `{stream.bits.top}` | ViewerOne (500) | `BitsMetric.cs` (`top`) | L2d |
| `stream.raids.in` | `{stream.raids.in}` | 1 | `RaidsInMetric.cs` | L2d |
| `stream.raids.lastRaider` | `{stream.raids.lastRaider}` | OtherStreamer | `RaidsInMetric.cs` / `IRaidHistoryReader` | L2d |
| `stream.raids.lastRaiderViewers` | `{stream.raids.lastRaiderViewers}` | 25 | `RaidsInMetric.cs` (`viewers`) | L2d |
| `stream.hypetrains` | `{stream.hypetrains}` | 1 | `HypeTrainMetric.cs` (`trains`) | L2d |
| `stream.hypetrains.topLevel` | `{stream.hypetrains.topLevel}` | 3 | `HypeTrainMetric.cs` (`level`) | L2d |
| `stream.redemptions` | `{stream.redemptions}` | 14 | `RedemptionsMetric.cs` | L2d |
| `stream.songRequesters` | `{stream.songRequesters}` | 4 | `SongRequestersMetric.cs` | L2d |
| `stream.messages` | `{stream.messages}` | 2,430 | `ChatMetric.cs` (`messages`) | L2d |
| `stream.chatters.unique` | `{stream.chatters.unique}` | 33 | `ChatMetric.cs` (`uniqueChatters`) | L2d |
| `stream.commandsRun` | `{stream.commandsRun}` | 88 | `CommandsRunMetric.cs` | L2d |
| `stream.topChatter` | `{stream.topChatter}` | ViewerOne (140) | `TopChattersMetric.cs` | L2d |
| `stream.topChatters:<n>` | `{stream.topChatters:3}` | ViewerOne, ViewerTwo, ViewerThree | `TopChattersMetric.cs` | L2d |
| `stream.clips.today` | `{stream.clips.today}` | 2 | `ITwitchClipsApi.GetClipsByBroadcasterAsync` (started_at = start of the local day) | L2d |
| `stream.clips.thisStream` | `{stream.clips.thisStream}` | 1 | `GetClipsByBroadcasterAsync` (started_at = `WentLiveAt`) | L2d |
| `clip.latest` | `{clip.latest}` | https://clips.twitch.tv/SampleClip | `GetClipsByBroadcasterAsync` | L2d |
| `clip.latest.title` | `{clip.latest.title}` | huge play | `GetClipsByBroadcasterAsync` | L2d |
| `clip.latest.creator` | `{clip.latest.creator}` | ViewerTwo | `GetClipsByBroadcasterAsync` | L2d |
| `clip.top.week` | `{clip.top.week}` | https://clips.twitch.tv/TopClip | `GetClipsByBroadcasterAsync` (7 days, by views) | L2d |
| `clip.random` | `{clip.random}` | one clip URL of the last 30 days | `GetClipsByBroadcasterAsync` | L2d |
| `stream.last.endedAt` | `{stream.last.endedAt}` | 2026-10-24 | `IChannelAnalyticsService.ListStreamsAsync` | L2d |
| `stream.last.since` | `{stream.last.since}` | 1 day, 16 hours | `ListStreamsAsync` (`EndedAt`) | L2d |
| `stream.last.relative` | `{stream.last.relative}` | 2 days ago | `ListStreamsAsync` + Humanizer | L2d |
| `stream.last.duration` | `{stream.last.duration}` | 4h 10m | `StreamAnalyticsDto.DurationSeconds` | L2d |
| `stream.last.game` | `{stream.last.game}` | Just Chatting | `StreamAnalyticsDto.GameName` | L2d |
| `stream.last.title` | `{stream.last.title}` | Chill Saturday | `StreamAnalyticsDto.Title` | L2d |
| `stream.last.peak` | `{stream.last.peak}` | 61 | `StreamAnalyticsDto.PeakViewers` | L2d |
| `stream.last.followers` | `{stream.last.followers}` | 9 | `StreamAnalyticsDto.NewFollowers` | L2d |
| `stream.last.subs` | `{stream.last.subs}` | 4 | `StreamAnalyticsDto.NewSubscribers` | L2d |
| `stream.last.messages` | `{stream.last.messages}` | 3,102 | `StreamAnalyticsDto.TotalMessages` | L2d |
| `stream.games.history:<n>` | `{stream.games.history:3}` | Software and Game Development, Just Chatting, Minecraft | `ListStreamsAsync` (`GameName`, newest first, distinct) | L2d |
| `stream.games.thisStream` | `{stream.games.thisStream}` | Just Chatting → Software and Game Development | category changes this stream (event journal `channel.update`; not checked for a reader, L2d checks) | L2d |
| `stream.count` | `{stream.count}` | 214 | `ListStreamsAsync` total | L2d |
| `stream.count.month` | `{stream.count.month}` | 11 | `ListStreamsAsync` (this month) | L2d |
| `stream.hours.month` | `{stream.hours.month}` | 46h | `IChannelAnalyticsService.GetDailySeriesAsync` | L2d |
| `stream.average.duration` | `{stream.average.duration}` | 3h 50m | `GetSummaryAsync` (field: not checked) | L2d |
| `stream.number` | `{stream.number}` | stream #214 | `ListStreamsAsync` total | L2d |
| `stream.topCommand` | `{stream.topCommand}` | !hug (31) | `IChannelAnalyticsService.GetTopCommandsAsync` | L2d |
| `stream.marker` | `{stream.marker}` | marker set at 2:15:00 | `ITwitchStreamsApi.CreateStreamMarkerAsync` — **action, not a read: CUT** (see 7.20) | L2d |
| `channel.login` | `{channel.login}` | samplechannel | `ChannelContext.ChannelName` | L2d |
| `channel.mention` | `{channel.mention}` | @SampleChannel | `ChannelContext.DisplayName` | L2d |
| `channel.url` (all contexts) | `{channel.url}` | https://twitch.tv/samplechannel | `ChannelName` (pure) | L2d |
| `channel.followers` | `{channel.followers}` | 1,234 | `ITwitchChannelsApi.GetChannelFollowerCountAsync` | L2d |
| `channel.followers.compact` | `{channel.followers.compact}` | 1.2k | same | L2d |
| `channel.subs` | `{channel.subs}` | 80 | `ITwitchSubscriptionsApi.GetSubscriberCountAsync` | L2d |
| `channel.members` | `{channel.members}` | 12 | `IYouTubeMembersService.GetMemberCountAsync` (YouTube members; prints as written when they cannot be read) | L2d |
| `channel.subs.youtube` | `{channel.subs.youtube}` | 1,234 | `IYouTubeChannelStatsService.GetSubscriberCountAsync` (YouTube subscribers; prints as written when hidden or unreadable) | L2d |
| `channel.subPoints` | `{channel.subPoints}` | 92 | `GetSubscriberCountAsync` (points: not checked) | L2d |
| `channel.language` | `{channel.language}` | en | `ChannelContext.Language` | L2d |
| `channel.timezone` | `{channel.timezone}` | Europe/Amsterdam | `ChannelContext.Timezone` | L2d |
| `channel.localTime` | `{channel.localTime}` | 15:30 | `TimeProvider` + `Timezone` | L2d |
| `channel.personality` | `{channel.personality}` | Informative | `ChannelContext.Personality` | L2d |
| `channel.prefix` | `{channel.prefix}` | ! | `ChannelContext.CommandPrefix` | L2d |
| `channel.tags` | `{channel.tags}` | English, Coding | `ITwitchChannelsApi.GetChannelInformationAsync` | L2d |
| `channel.ccls` | `{channel.ccls}` | (empty: none) | `GetChannelInformationAsync` (content labels) | L2d |
| `channel.isBranded` | `{if:{channel.isBranded}\|#ad\|}` | (empty) | `GetChannelInformationAsync` | L2d |
| `channel.team` | `{channel.team}` | SampleTeam | `ITwitchTeamsApi.GetChannelTeamsAsync` | L2d |
| `channel.editors.count` | `{channel.editors.count}` | 2 | `ITwitchChannelsApi.GetChannelEditorsAsync` | L2d |
| `channel.mods.count` | `{channel.mods.count}` | 6 | `ITwitchModeratorsApi.GetModeratorsAsync` | L2d |
| `channel.vips.count` | `{channel.vips.count}` | 4 | `ITwitchModeratorsApi.GetVipsAsync` | L2d |
| `channel.vod.latest` | `{channel.vod.latest}` | https://www.twitch.tv/videos/123 | `ITwitchVideosApi.GetVideosByBroadcasterAsync` | L2d |
| `channel.vod.latest.title` | `{channel.vod.latest.title}` | Chill Saturday | `GetVideosByBroadcasterAsync` | L2d |
| `channel.raids.outCount:<login>` | `{channel.raids.outCount:otherstreamer}` | 3 | `IRaidHistoryReader` (`Outgoing`) | L2d |
| `channel.raids.inCount:<login>` | `{channel.raids.inCount:otherstreamer}` | 5 | `IRaidHistoryReader` (`Incoming`) | L2d |
| `channel.raids.lastOut` | `{channel.raids.lastOut}` | OtherStreamer | `IRaidHistoryReader` | L2d |
| `channel.raids.lastIn.at` | `{channel.raids.lastIn.at}` | 2026-10-24 | `RaidStats.LastAt` | L2d |
| `channel.age` | `{channel.age}` | 6 years, 2 months | `ITwitchUsersApi.GetUsersByIdsAsync` (`created_at`) | L2d |

#### 7.7 `user`, `target`, `viewer` — viewer data (groups 5 and 15, lane L2e)

`<who>` is `user` or `target`; every `user.*` row below also exists as `target.*` (the Example shows one side, the
row count counts both sides only where both are listed). Sources: `IViewerAnalyticsService`
(`Application/Contracts/Analytics/IViewerAnalyticsService.cs` → `ViewerProfileDto`, `WatchStreakDto`,
`GetEngagementSeriesAsync`); `IViewerProfileService` (`Application/Community/Services/`); `ICurrencyAccountService`,
`IEconomyLeaderboardService` (`Application/Economy/Services/` → `LeaderboardEntryDto(Rank, …, Value)`);
`ICurrencyConfigService` (points name); `IFollowStateService` (`Application/Moderation/Services/`);
`IPronounResolutionService`; `ITwitchUsersApi`, `ITwitchChatApi.GetUserChatColorAsync`; `ChannelContext.ModerationStandings`;
`IViewerSelfActivityService` (`Application/Contracts/Viewer/`); `IViewerDataService`. Seeds give the role booleans.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `user.display` | `{user.display}` | ViewerOne | trigger seed | L2e |
| `user.login` | `{user.login}` | viewerone | trigger seed | L2e |
| `user.mention` | `{user.mention}` | @ViewerOne | trigger seed | L2e |
| `user.platform` | `{user.platform}` | twitch | trigger seed (`user.provider`) | L2e |
| `user.platform.name` | `{user.platform.name}` | Twitch | trigger seed | L2e |
| `user.color` | `{user.color}` | #1E90FF | `ITwitchChatApi.GetUserChatColorAsync` | L2e |
| `user.avatar` | `{user.avatar}` | https://static-cdn.jtvnw.net/…/viewerone.png | `ITwitchUsersApi.GetUsersByIdsAsync` | L2e |
| `user.bio` | `{user.bio}` | I like bots | `GetUsersByIdsAsync` (`description`) | L2e |
| `user.createdAt` | `{user.createdAt}` | 2022-08-14 | `GetUsersByIdsAsync` | L2e |
| `user.accountAge.days` | `{user.accountAge.days}` | 1534 | `GetUsersByIdsAsync` | L2e |
| `user.followAge.days` | `{user.followAge.days}` | 411 | `IFollowStateService` | L2e |
| `user.followedAt` | `{user.followedAt}` | 2025-09-10 | `IFollowStateService` | L2e |
| `user.isFollower` | `{if:{user.isFollower}\|thanks for the follow\|follow?}` | thanks for the follow | `ViewerProfileDto.IsFollower` | L2e |
| `user.isSub` | `{if:{user.isSub}\|sub\|}` | sub | `ViewerProfileDto.IsSubscriber` | L2e |
| `user.subTier` | `{user.subTier}` | 1 | `ViewerProfileDto.SubTier` | L2e |
| `user.subTier.name` | `{user.subTier.name}` | Tier 1 | `SubTier` | L2e |
| `user.subMonths` | `{user.subMonths}` | 7 | `ITwitchSubscriptionsApi.CheckUserSubscriptionAsync` (months: not checked; else event journal) | L2e |
| `user.isMod` | `{if:{user.isMod}\|🛡️\|}` | (empty) | role seed (spec §6.3.2 `user.ismod`) | L2e |
| `user.isVip` | `{if:{user.isVip}\|💎\|}` | (empty) | `ChannelContext.ModerationStandings` / standing seed | L2e |
| `user.isBroadcaster` | `{if:{user.isBroadcaster}\|boss\|}` | (empty) | role seed | L2e |
| `user.isFirstChat` | `{if:{user.isFirstChat}\|welcome!\|}` | (empty) | `ChannelContext.FirstChatChecked` | L2e |
| `user.isReturning` | `{if:{user.isReturning}\|welcome back\|}` | welcome back | engagement seed / `ViewerProfileDto.LastSeenAt` | L2e |
| `user.role` | `{user.role}` | subscriber | role seed (highest rung, plain word) | L2e |
| `user.badges` | `{user.badges}` | subscriber, sub-gifter | chat message seed (badges; not checked as a seed, L2e checks `ChatMessageHandler.cs`) | L2e |
| `user.pronouns.subject` | `{user.pronouns.subject}` | she | `IPronounResolutionService` (alias of `user.subject`) | L2e |
| `user.stats.watchTime.hours` | `{user.stats.watchTime.hours}` | 12.5 | `ViewerProfileDto.TotalWatchSeconds` | L2e |
| `user.stats.watchTime.long` | `{user.stats.watchTime.long}` | 12 hours, 30 minutes | same + Humanizer | L2e |
| `user.stats.watchTime.rank` | `{user.stats.watchTime.rank}` | 9 | `IChannelAnalyticsService.GetTopViewersAsync` (metric Watch) | L2e |
| `user.stats.messages.rank` | `{user.stats.messages.rank}` | 2 | `GetTopViewersAsync` (metric Messages) | L2e |
| `user.stats.messages.stream` | `{user.stats.messages.stream}` | 25 | chat messages this stream (`IChatSearchService`, from `WentLiveAt`) | L2e |
| `user.stats.messages.today` | `{user.stats.messages.today}` | 31 | `IChatSearchService` (local day) | L2e |
| `user.stats.commands.stream` | `{user.stats.commands.stream}` | 3 | command runs this stream (`CommandsRunMetric.cs` per user: not checked) | L2e |
| `user.stats.firstSeen.relative` | `{user.stats.firstSeen.relative}` | 1 year ago | `ViewerProfileDto.FirstSeenAt` | L2e |
| `user.stats.lastSeen` | `{user.stats.lastSeen}` | 2026-10-24 | `ViewerProfileDto.LastSeenAt` | L2e |
| `user.stats.lastSeen.relative` | `{user.stats.lastSeen.relative}` | 2 days ago | `LastSeenAt` | L2e |
| `user.stats.streak` | `{user.stats.streak}` | 5 | `IViewerAnalyticsService.GetStreakAsync` (`CurrentStreak`) | L2e |
| `user.stats.streak.best` | `{user.stats.streak.best}` | 9 | `WatchStreakDto.MaxStreak` | L2e |
| `user.stats.streams` | `{user.stats.streams}` | 63 | `GetEngagementSeriesAsync` (days present; not checked as per-stream) | L2e |
| `user.activity.level` | `{user.activity.level}` | veteran | how active the viewer is in this channel, from the viewer's real message count (`ViewerProfileDto.TotalMessages`) against the channel's own steps: `new` below `ViewerCasualFrom` (default 10), `casual` from there, `regular` from `ViewerRegularFrom` (default 100), `veteran` from `ViewerVeteranFrom` (default 500). The steps are three channel settings on the channel basics read and write (`GET`/`PUT /channels/{id}/settings/basics`); a viewer with no profile has no messages and reads `new`. The sample is ViewerOne with 1204 messages | L2e |
| `user.stats.bits` | `{user.stats.bits}` | 2,300 | `ViewerProfileDto.TotalBitsCheered` | L2e |
| `user.stats.redemptions.last` | `{user.stats.redemptions.last}` | Hydrate | redemptions table (`IViewerSelfActivityService`; field: not checked) | L2e |
| `user.stats.redemptions.lastAt` | `{user.stats.redemptions.lastAt}` | 20 minutes ago | same | L2e |
| `user.stats.songRequests.stream` | `{user.stats.songRequests.stream}` | 2 | `IMusicHistoryReader` (this stream) | L2e |
| `user.points` | `{user.points}` | 2,500 | `ICurrencyAccountService.GetBalanceAsync` | L2e |
| `user.points.raw` | `{user.points.raw}` | 2500 | `GetBalanceAsync` | L2e |
| `user.points.name` | `{user.points} {user.points.name}` | 2,500 nomz | `ICurrencyConfigService` (channel points name) | L2e |
| `user.points.rank` | `{user.points.rank}` | 4 | `IEconomyLeaderboardService.GetRankingAsync` (`Rank`) | L2e |
| `user.points.rank.ordinal` | `{user.points.rank.ordinal}` | 4th | same + Humanizer | L2e |
| `user.points.nextRank.gap` | `{user.points.nextRank.gap}` | 300 | `GetRankingAsync` (rank 3 value minus own) | L2e |
| `user.points.nextRank.name` | `{user.points.nextRank.name}` | ViewerThree | `GetRankingAsync` | L2e |
| `user.points.top.percent` | `{user.points.top.percent}` | top 5% | `GetRankingAsync` + `ListAccountsAsync` total | L2e |
| `user.points.earnedToday` | `{user.points.earnedToday}` | 120 | `ICurrencyAccountService.GetLedgerAsync` (today) | L2e |
| `user.points.isFrozen` | `{if:{user.points.isFrozen}\|wallet frozen\|}` | (empty) | `CurrencyAccountDto` | L2e |
| `user.rank:<board>` | `{user.rank:watchtime}` | 9 | `IEconomyLeaderboardService.GetRankingAsync` (a configured board) | L2e |
| `user.rank.value:<board>` | `{user.rank.value:watchtime}` | 45000 | same | L2e |
| `user.data.<key>` | `{user.data.color}` | blue | `IViewerDataService` | L2e |
| `user.data.<key>:<default>` | `{user.data.color:none}` | blue | `IViewerDataService` | L2e |
| `user.quotes.count` | `{user.quotes.count}` | 3 | `IQuoteService.ListByUserAsync` | L2e |
| `user.giveaways.entered` | `{if:{user.giveaways.entered}\|you're in\|type !join}` | you're in | `IGiveawayService` (entry check: not checked) | L2e |
| `user.queue.position` | `{user.queue.position}` | 3 | `IViewerSelfQueueService` | L2e |
| `user.lastMessage.at` | `{user.lastMessage.at}` | 1 minute ago | `ResolveLastMessagesAsync` source | L2e |
| `user.randomMessage` | `{user.randomMessage}` | hello there | `ResolveLastMessagesAsync` source | L2e |
| `user.shoutoutLine` | `{user.shoutoutLine}` | — **CUT**: a shout-out text is the builtin's own reply, not a value | — | L2e |
| `target.mention` | `{target.mention}` | @ViewerTwo | resolved target | L2e |
| `target.isFollower` | `{if:{target.isFollower}\|follows\|does not follow}` | follows | `IFollowStateService` | L2e |
| `target.isSub` | `{if:{target.isSub}\|sub\|not a sub}` | not a sub | subscriber rows | L2e |
| `target.isLive` | `{if:{target.isLive}\|live now\|offline}` | offline | `ITwitchStreamsApi.GetStreamsAsync` (shout-out seed `target.isLive` as-built) | L2e |
| `target.game` | `{target.game}` | Minecraft | `ITwitchChannelsApi.GetChannelInformationByTwitchIdsAsync` | L2e |
| `target.title` | `{target.title}` | Building castles | same | L2e |
| `target.viewers` | `{target.viewers}` | 18 | `ITwitchStreamsApi.GetStreamsAsync` | L2e |
| `target.followers` | `{target.followers}` | 950 | `GetChannelFollowerCountAsync` (by target id) | L2e |
| `target.avatar` | `{target.avatar}` | https://static-cdn.jtvnw.net/…/viewertwo.png | `GetUsersByIdsAsync` | L2e |
| `target.bio` | `{target.bio}` | I build castles | `GetUsersByIdsAsync` | L2e |
| `target.createdAt` | `{target.createdAt}` | 2019-05-02 | `GetUsersByIdsAsync` | L2e |
| `target.accountAge` | `{target.accountAge}` | 7 years, 5 months | `GetUsersByIdsAsync` | L2e |
| `target.lastStream.game` | `{target.lastStream.game}` | Minecraft | `GetChannelInformationByTwitchIdsAsync` (last category set) | L2e |
| `target.lastStream.at` | `{target.lastStream.at}` | 3 days ago | `ITwitchVideosApi.GetVideosByTwitchUserIdAsync` (latest archive) | L2e |
| `target.team` | `{target.team}` | SampleTeam | `ITwitchTeamsApi.GetChannelTeamsAsync` | L2e |
| `target.points` | `{target.points}` | 800 | `ICurrencyAccountService.GetBalanceAsync` | L2e |
| `target.points.rank` | `{target.points.rank}` | 17 | `IEconomyLeaderboardService` | L2e |
| `target.stats.streak` | `{target.stats.streak}` | 2 | `IViewerAnalyticsService.GetStreakAsync` | L2e |
| `target.stats.lastSeen` | `{target.stats.lastSeen}` | 2026-10-25 | `ViewerProfileDto.LastSeenAt` | L2e |
| `target.activity.level` | `{target.activity.level}` | veteran | same level for the @mentioned viewer, with the same channel steps (ViewerTwo also has 1204 messages in the sample data) | L2e |
| `target.stats.bits` | `{target.stats.bits}` | 0 | `ViewerProfileDto.TotalBitsCheered` | L2e |
| `target.pronouns` | `{target.pronouns}` | he/him | `IPronounResolutionService` | L2e |
| `target.color` | `{target.color}` | #FF4500 | `GetUserChatColorAsync` | L2e |
| `target.role` | `{target.role}` | viewer | standings + subscriber rows | L2e |
| `target.isMod` | `{if:{target.isMod}\|mod\|}` | (empty) | `ITwitchModeratorsApi.GetModeratorsAsync` (cached list) | L2e |
| `target.isVip` | `{if:{target.isVip}\|vip\|}` | (empty) | `ITwitchModeratorsApi.GetVipsAsync` | L2e |
| `target.platform` | `{target.platform}` | twitch | resolved target | L2e |
| `target.shoutoutLink` | `{target.shoutoutLink}` | https://twitch.tv/viewertwo | resolved target (pure) | L2e |
| `args.<n>.user.<key>` | `{args.1.user.followAge}` | 9 months | the n-th argument resolved as a user, then any `user.*` key (Stoney's group 15) | L2e |
| `args.<n>.user.display` | `{args.1.user.display}` | ViewerTwo | same | L2e |
| `args.<n>.user.points` | `{args.1.user.points}` | 800 | same + `ICurrencyAccountService` | L2e |
| `args.<n>.user.game` | `{args.1.user.game}` | Minecraft | same + `GetChannelInformationByTwitchIdsAsync` | L2e |

#### 7.8 `count`, `list` — counters and lists (group 6, lane L2f)

Sources: `INamedCounterService` (`Application/Commands/Services/INamedCounterService.cs`: `SetAsync`, `AdjustAsync`
returning the new `long`); `IPickListService` (`Application/PickLists/Services/`). A write form (`:+1`, `:set`)
renders the value **after** the write. A write runs once per render even when the token appears twice (the plan
step 3 dedupes write nodes). Counter "since stream start" keeps a snapshot of the counter at `stream.online`
(new per-channel row; L2f adds it to both migration sets).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `count.<key>:+<n>` | `{count.deaths:+1}` | 13 | `INamedCounterService.AdjustAsync` | L2f |
| `count.<key>:-<n>` | `{count.deaths:-1}` | 11 | `AdjustAsync` | L2f |
| `count.<key>:set=<n>` | `{count.deaths:set=0}` | 0 | `INamedCounterService.SetAsync` | L2f |
| `count.<key>:reset` | `{count.deaths:reset}` | 0 | `SetAsync` | L2f |
| `count.<key>:+<n>\|max=<m>` | `{count.wins:+1\|max=3}` | 3 | `AdjustAsync` + clamp | L2f |
| `count.<key>.stream` | `{count.deaths.stream}` | 4 | stream-start snapshot + current value | L2f |
| `count.<key>.formatted` | `{count.deaths.formatted}` | 12 | `INamedCounterService` + channel culture | L2f |
| `count.<key>.ordinal` | `{count.deaths.ordinal}` | 12th | same + Humanizer | L2f |
| `count.<key>.words` | `{count.deaths.words}` | twelve | same + Humanizer | L2f |
| `count.<key>.perHour` | `{count.deaths.perHour}` | 1.8 | stream snapshot + uptime | L2f |
| `count.<key>.percentOf:<other>` | `{count.wins.percentOf:games}` | 25% | two counters | L2f |
| `count.<key>.ratio:<other>` | `{count.wins.ratio:deaths}` | 0.25 | two counters | L2f |
| `count.<key>.user` | `{count.hugs.user}` | 5 (this viewer's own count) | `IViewerDataService` key `count.hugs` (per-viewer counter) | L2f |
| `count.<key>.user:+1` | `{count.hugs.user:+1}` | 6 | `IViewerDataService` | L2f |
| `count.<key>.target:+1` | `{count.hugs.target:+1}` | 2 (hugs ViewerTwo got) | `IViewerDataService` (target side) | L2f |
| `count.<key>.top` | `{count.hugs.top}` | ViewerOne (5) | `IViewerDataService` (top value for key; query: not checked) | L2f |
| `count.list` | `{count.list}` | deaths 12, wins 3 | `INamedCounterService` (list: not checked; else counters table) | L2f |
| `list.pick:<name>` | `{list.pick:snacks}` | chips, cookies or fruit | `IPickListService` | L2f |
| `list.length:<name>` | `{list.length:snacks}` | 3 | `IPickListService` | L2f |
| `list.item:<name>\|<n>` | `{list.item:snacks\|2}` | cookies | `IPickListService` | L2f |
| `list.first:<name>` | `{list.first:snacks}` | chips | `IPickListService` | L2f |
| `list.last:<name>` | `{list.last:snacks}` | fruit | `IPickListService` | L2f |
| `list.join:<name>[\|<sep>]` | `{list.join:snacks\| / }` | chips / cookies / fruit | `IPickListService` | L2f |
| `list.join.and:<name>` | `{list.join.and:snacks}` | chips, cookies and fruit | `IPickListService` | L2f |
| `list.pick.n:<name>\|<n>` | `{list.pick.n:snacks\|2}` | 2 of chips, cookies, fruit | `IPickListService` | L2f |
| `list.shuffle:<name>` | `{list.shuffle:snacks}` | a permutation, joined with ", " | `IPickListService` | L2f |
| `list.sorted:<name>` | `{list.sorted:snacks}` | chips, cookies, fruit | `IPickListService` | L2f |
| `list.contains:<name>\|<v>` | `{if:{list.contains:snacks\|chips}\|yes\|no}` | yes | `IPickListService` | L2f |
| `list.indexOf:<name>\|<v>` | `{list.indexOf:snacks\|fruit}` | 3 | `IPickListService` | L2f |
| `list.random.index:<name>` | `{list.random.index:snacks}` | 1..3 | `IPickListService` | L2f |
| `list.cycle:<name>` | `{list.cycle:snacks}` | chips, then cookies, then fruit on the next renders | `IPickListService` + a cursor in `IViewerDataService`-style channel store (new key; not checked) | L2f |
| `list.inline.length:<a>;<b>` | `{list.inline.length:a;b;c}` | 3 | pure | L2f |
| `list.inline.item:<n>\|<a>;<b>` | `{list.inline.item:2\|a;b;c}` | b | pure | L2f |
| `list.inline.join:<sep>\|<a>;<b>` | `{list.inline.join: + \|a;b}` | a + b | pure | L2f |
| `list.count` | `{list.count}` | 7 (pick lists in the channel) | `IPickListService` | L2f |

#### 7.9 `music` — music and song requests (group 8, lane L2g)

Sources: `IMusicService` (`Application/Music/Services/IMusicService.cs`: `GetNowPlayingAsync` → `NowPlaying(TrackName,
Artist, Album, ImageUrl, DurationMs, ProgressMs, IsPlaying, Volume, RequestedBy, Provider, TrackUri, ShuffleEnabled,
RepeatMode…)`, `GetQueueAsync` → `MusicQueue(CurrentTrack, Queue)` with `MusicQueueItem(TrackName, Artist,
ImageUrl, DurationMs, RequestedBy, Cost, Code…)`, `SnapshotQueue` → `SongRequestQueueSnapshotItem(Title,
RequestedBy, DurationSec, Number, Code)`, `GetActiveProviderKeyAsync`); `IMusicHistoryReader`;
`IPlaybackStateReader` (`Domain/Music/Interfaces/`); `IMusicConfigService`. Freshness: Memory (the queue snapshot) or
Cached(5 s) for now-playing.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `music.now` | `{music.now}` | Song A by Artist A | `NowPlaying.TrackName` + `.Artist` | L2g |
| `music.now.title` | `{music.now.title}` | Song A | `NowPlaying.TrackName` | L2g |
| `music.now.artist` | `{music.now.artist}` | Artist A | `NowPlaying.Artist` | L2g |
| `music.now.album` | `{music.now.album}` | Album A | `NowPlaying.Album` | L2g |
| `music.now.cover` | `{music.now.cover}` | https://i.scdn.co/image/sample | `NowPlaying.ImageUrl` | L2g |
| `music.now.link` | `{music.now.link}` | https://open.spotify.com/track/sample | `NowPlaying.TrackUri` (provider link, pure) | L2g |
| `music.now.requester` | `{music.now.requester}` | ViewerTwo | `NowPlaying.RequestedBy` | L2g |
| `music.now.requester.mention` | `{music.now.requester.mention}` | @ViewerTwo | same | L2g |
| `music.now.duration` | `{music.now.duration}` | 3:30 | `NowPlaying.DurationMs` | L2g |
| `music.now.progress` | `{music.now.progress}` | 1:23 | `NowPlaying.ProgressMs` | L2g |
| `music.now.remaining` | `{music.now.remaining}` | 2:07 | `DurationMs - ProgressMs` | L2g |
| `music.now.percent` | `{music.now.percent}` | 40% | same | L2g |
| `music.now.bar` | `{music.now.bar}` | ▬▬▬▬🔘▬▬▬▬▬▬ 1:23 / 3:30 | same (pure bar) | L2g |
| `music.now.bar:<width>` | `{music.now.bar:5}` | ▬▬🔘▬▬ | same | L2g |
| `music.now.isPlaying` | `{if:{music.now.isPlaying}\|▶️\|⏸️}` | ▶️ | `NowPlaying.IsPlaying` | L2g |
| `music.now.status` | `{music.now.status}` | playing | `IPlaybackStateReader.StateOf` | L2g |
| `music.volume` | `{music.volume}` | 60% | `NowPlaying.Volume` | L2g |
| `music.shuffle` | `{music.shuffle}` | off | `NowPlaying.ShuffleEnabled` | L2g |
| `music.repeat` | `{music.repeat}` | off | `NowPlaying.RepeatMode` | L2g |
| `music.provider` | `{music.provider}` | Spotify | `IMusicService.GetActiveProviderKeyAsync` | L2g |
| `music.queue.length` | `{music.queue.length}` | 5 | `MusicQueue.Queue.Count` | L2g |
| `music.queue.duration` | `{music.queue.duration}` | 17m 20s | sum of `DurationMs` | L2g |
| `music.queue.next` | `{music.queue.next}` | Song B by Artist B | `Queue[0]` | L2g |
| `music.queue.next.requester` | `{music.queue.next.requester}` | ViewerThree | `Queue[0].RequestedBy` | L2g |
| `music.queue.item:<n>` | `{music.queue.item:2}` | Song C by Artist C | `Queue[n-1]` | L2g |
| `music.queue.list:<n>` | `{music.queue.list:3}` | 1. Song B, 2. Song C, 3. Song D | `Queue` | L2g |
| `music.queue.requesters` | `{music.queue.requesters}` | 4 | distinct `RequestedBy` | L2g |
| `music.queue.isEmpty` | `{if:{music.queue.isEmpty}\|queue is empty\|{music.queue.length} songs}` | 5 songs | `Queue.Count` | L2g |
| `music.queue.position` | `{music.queue.position}` | 3 (the user's next song) | `SnapshotQueue` (`RequestedBy`, `Number`) | L2g |
| `music.queue.position.ordinal` | `{music.queue.position.ordinal}` | 3rd | same | L2g |
| `music.queue.wait` | `{music.queue.wait}` | 7m 40s | remaining now-playing + `DurationSec` before the user's item | L2g |
| `music.queue.wait.at` | `{music.queue.wait.at}` | about 15:38 | same + clock + zone | L2g |
| `music.queue.mine.count` | `{music.queue.mine.count}` | 2 | `SnapshotQueue` by `RequestedBy` | L2g |
| `music.queue.mine.titles` | `{music.queue.mine.titles}` | Song C, Song E | same | L2g |
| `music.queue.mine.code` | `{music.queue.mine.code}` | K7QM | `SongRequestQueueSnapshotItem.Code` | L2g |
| `music.queue.mine.next` | `{music.queue.mine.next}` | Song C | same | L2g |
| `music.queue.target.count` | `{music.queue.target.count}` | 1 | `SnapshotQueue` by target | L2g |
| `music.queue.cost.total` | `{music.queue.cost.total}` | 1,500 | `MusicQueueItem.Cost` | L2g |
| `music.history.last` | `{music.history.last}` | Song Z by Artist Z | `IMusicHistoryReader` | L2g |
| `music.history.list:<n>` | `{music.history.list:3}` | Song Z, Song Y, Song X | `IMusicHistoryReader` | L2g |
| `music.history.count.stream` | `{music.history.count.stream}` | 21 | `IMusicHistoryReader` (since `WentLiveAt`) | L2g |
| `music.history.topRequester.stream` | `{music.history.topRequester.stream}` | ViewerTwo (4) | `IMusicHistoryReader` | L2g |
| `music.history.topArtist.stream` | `{music.history.topArtist.stream}` | Artist A | `IMusicHistoryReader` | L2g |
| `music.user.requests.total` | `{music.user.requests.total}` | 9 | `ViewerProfileDto.TotalSongRequests` | L2g |
| `music.user.requests.stream` | `{music.user.requests.stream}` | 2 | `IMusicHistoryReader` | L2g |
| `music.user.lastRequest` | `{music.user.lastRequest}` | Song C | `IMusicHistoryReader` / `SnapshotQueue` | L2g |
| `music.requests.open` | `{if:{music.requests.open}\|requests are open\|requests are closed}` | requests are open | `IMusicConfigService` (field: not checked) | L2g |
| `music.requests.cost` | `{music.requests.cost}` | 500 | `IMusicConfigService` (field: not checked) | L2g |
| `music.requests.maxPerUser` | `{music.requests.maxPerUser}` | 3 | `IMusicConfigService` (field: not checked) | L2g |
| `music.requests.maxDuration` | `{music.requests.maxDuration}` | 6:00 | `IMusicConfigService` (field: not checked) | L2g |
| `music.page` | `{music.page}` | https://nomnomz.bot/sr/samplechannel | song request page (`ISongRequestPageTokenService`; URL shape: not checked) | L2g |

#### 7.10 `poll`, `prediction`, `hypetrain`, `goal`, `charity` — live events (group 11, lane L2h)

These read the **current** state any time (a command `!poll`), unlike the as-built `event.poll.*` seeds that exist
only inside the event. Sources: `ITwitchPollsApi.GetPollsAsync`, `ITwitchPredictionsApi.GetPredictionsAsync`,
`ITwitchHypeTrainApi.GetHypeTrainStatusAsync`, `ITwitchGoalsApi.GetCreatorGoalsAsync`,
`ITwitchCharityApi.GetCharityCampaignAsync` (`Application/Contracts/Twitch/`); the bot's own chat polls
`IChatPollService` (`Application/Community/Services/IChatPollService.cs` → `ChatPollDto(Question, Options, Status,
TotalVotes, OpenedAt, ClosesAt…)`) and `ChannelContext.ActiveChatPoll`; history `IPollPredictionHistoryService`.
Freshness: Cached(10 s), refreshed by the EventSub begin/progress/end events.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `poll.question` | `{poll.question}` | Best snack? | `ITwitchPollsApi.GetPollsAsync` (active) | L2h |
| `poll.isActive` | `{if:{poll.isActive}\|vote now!\|no poll}` | vote now! | `GetPollsAsync` | L2h |
| `poll.options` | `{poll.options}` | chips, cookies | `GetPollsAsync` | L2h |
| `poll.options.numbered` | `{poll.options.numbered}` | 1. chips 2. cookies | `GetPollsAsync` | L2h |
| `poll.leading` | `{poll.leading}` | chips | `GetPollsAsync` (max votes) | L2h |
| `poll.leading.votes` | `{poll.leading.votes}` | 12 | `GetPollsAsync` | L2h |
| `poll.leading.percent` | `{poll.leading.percent}` | 60% | `GetPollsAsync` | L2h |
| `poll.votes.total` | `{poll.votes.total}` | 20 | `GetPollsAsync` | L2h |
| `poll.option:<n>` | `{poll.option:2}` | cookies | `GetPollsAsync` | L2h |
| `poll.option.votes:<n>` | `{poll.option.votes:2}` | 8 | `GetPollsAsync` | L2h |
| `poll.option.percent:<n>` | `{poll.option.percent:2}` | 40% | `GetPollsAsync` | L2h |
| `poll.results` (live) | `{poll.results}` | chips 60%, cookies 40% | `GetPollsAsync` | L2h |
| `poll.results.bars` | `{poll.results.bars}` | chips ██████░░░░ 60% · cookies ████░░░░░░ 40% | `GetPollsAsync` + meter | L2h |
| `poll.timeLeft` | `{poll.timeLeft}` | 1m 30s | `GetPollsAsync` (`started_at` + `duration`) | L2h |
| `poll.endsAt` | `{poll.endsAt}` | 15:32 | same + zone | L2h |
| `poll.isTie` | `{if:{poll.isTie}\|it's a tie\|{poll.leading} leads}` | chips leads | `GetPollsAsync` | L2h |
| `poll.last.winner` | `{poll.last.winner}` | chips | `IPollPredictionHistoryService.ListAsync` | L2h |
| `poll.last.question` | `{poll.last.question}` | Best snack? | `IPollPredictionHistoryService` | L2h |
| `chatpoll.question` | `{chatpoll.question}` | Next game? | `ChannelContext.ActiveChatPoll` / `IChatPollService.GetAsync` | L2h |
| `chatpoll.options` | `{chatpoll.options}` | 1 Minecraft, 2 Tetris | `ChatPollDto.Options` | L2h |
| `chatpoll.leading` | `{chatpoll.leading}` | Minecraft | `ChatPollDto.Options` | L2h |
| `chatpoll.leading.percent` | `{chatpoll.leading.percent}` | 55% | `ChatPollDto` | L2h |
| `chatpoll.votes.total` | `{chatpoll.votes.total}` | 22 | `ChatPollDto.TotalVotes` | L2h |
| `chatpoll.timeLeft` | `{chatpoll.timeLeft}` | 45s | `ChatPollDto.ClosesAt` | L2h |
| `chatpoll.howToVote` | `{chatpoll.howToVote}` | type 1 or 2 | `ChatPollDto.Options` (count) | L2h |
| `prediction.question` | `{prediction.question}` | Win? | `ITwitchPredictionsApi.GetPredictionsAsync` | L2h |
| `prediction.isActive` | `{if:{prediction.isActive}\|bet now\|}` | bet now | `GetPredictionsAsync` | L2h |
| `prediction.status.now` | `{prediction.status.now}` | open | `GetPredictionsAsync` | L2h |
| `prediction.outcomes.list` | `{prediction.outcomes.list}` | Yes, No | `GetPredictionsAsync` | L2h |
| `prediction.leading` | `{prediction.leading}` | Yes | `GetPredictionsAsync` (most points) | L2h |
| `prediction.leading.points` | `{prediction.leading.points}` | 3,000 | `GetPredictionsAsync` | L2h |
| `prediction.leading.percent` | `{prediction.leading.percent}` | 75% | `GetPredictionsAsync` | L2h |
| `prediction.points.total` | `{prediction.points.total}` | 4,000 | `GetPredictionsAsync` | L2h |
| `prediction.users.total` | `{prediction.users.total}` | 12 | `GetPredictionsAsync` (`users` per outcome) | L2h |
| `prediction.outcome:<n>` | `{prediction.outcome:2}` | No | `GetPredictionsAsync` | L2h |
| `prediction.outcome.points:<n>` | `{prediction.outcome.points:2}` | 1,000 | `GetPredictionsAsync` | L2h |
| `prediction.outcome.percent:<n>` | `{prediction.outcome.percent:2}` | 25% | `GetPredictionsAsync` | L2h |
| `prediction.outcome.odds:<n>` | `{prediction.outcome.odds:2}` | 1:4 | `GetPredictionsAsync` (pure ratio) | L2h |
| `prediction.topPredictor` | `{prediction.topPredictor}` | ViewerOne (1,000) | `GetPredictionsAsync` (`top_predictors`) | L2h |
| `prediction.timeLeft` | `{prediction.timeLeft}` | 45s | `GetPredictionsAsync` (`created_at` + window) | L2h |
| `prediction.last.winner` | `{prediction.last.winner}` | Yes | `IPollPredictionHistoryService` | L2h |
| `hypetrain.isActive` | `{if:{hypetrain.isActive}\|🚂 choo choo\|}` | 🚂 choo choo | `ITwitchHypeTrainApi.GetHypeTrainStatusAsync` | L2h |
| `hypetrain.level` | `{hypetrain.level}` | 3 | `GetHypeTrainStatusAsync` | L2h |
| `hypetrain.progress` | `{hypetrain.progress}` | 1,800 | `GetHypeTrainStatusAsync` | L2h |
| `hypetrain.goal` | `{hypetrain.goal}` | 3,000 | `GetHypeTrainStatusAsync` | L2h |
| `hypetrain.percent` | `{hypetrain.percent}` | 60% | progress / goal | L2h |
| `hypetrain.bar` | `{hypetrain.bar}` | ██████░░░░ 60% | same + meter | L2h |
| `hypetrain.remaining` | `{hypetrain.remaining}` | 1,200 | goal − progress | L2h |
| `hypetrain.timeLeft` | `{hypetrain.timeLeft}` | 4m 10s | `GetHypeTrainStatusAsync` (`expires_at`) | L2h |
| `hypetrain.total` | `{hypetrain.total}` | 5,400 | `GetHypeTrainStatusAsync` | L2h |
| `hypetrain.topContributor` | `{hypetrain.topContributor}` | ViewerOne | `GetHypeTrainStatusAsync` (`top_contributions`) | L2h |
| `hypetrain.record.level` | `{hypetrain.record.level}` | 5 | `GetHypeTrainStatusAsync` (all-time high) | L2h |
| `hypetrain.isGolden` | `{if:{hypetrain.isGolden}\|golden kappa!\|}` | (empty) | `GetHypeTrainStatusAsync` (`type`) | L2h |
| `hypetrain.isShared` | `{if:{hypetrain.isShared}\|shared train\|}` | (empty) | `GetHypeTrainStatusAsync` (`is_shared_train`) | L2h |
| `goal.followers.current` | `{goal.followers.current}` | 1,234 | `ITwitchGoalsApi.GetCreatorGoalsAsync` (type follower) | L2h |
| `goal.followers.target` | `{goal.followers.target}` | 1,500 | `GetCreatorGoalsAsync` | L2h |
| `goal.followers.percent` | `{goal.followers.percent}` | 82% | `GetCreatorGoalsAsync` | L2h |
| `goal.followers.remaining` | `{goal.followers.remaining}` | 266 | `GetCreatorGoalsAsync` | L2h |
| `goal.followers.bar` | `{goal.followers.bar}` | ████████░░ 82% | same + meter | L2h |
| `goal.followers.description` | `{goal.followers.description}` | Road to 1.5k | `GetCreatorGoalsAsync` | L2h |
| `goal.subs.current` | `{goal.subs.current}` | 80 | `GetCreatorGoalsAsync` (type subscription) | L2h |
| `goal.subs.target` | `{goal.subs.target}` | 100 | `GetCreatorGoalsAsync` | L2h |
| `goal.subs.percent` | `{goal.subs.percent}` | 80% | `GetCreatorGoalsAsync` | L2h |
| `goal.subs.remaining` | `{goal.subs.remaining}` | 20 | `GetCreatorGoalsAsync` | L2h |
| `goal.subs.bar` | `{goal.subs.bar}` | ████████░░ 80% | same + meter | L2h |
| `goal.newSubs.current` | `{goal.newSubs.current}` | 6 | `GetCreatorGoalsAsync` (type new_subscription) | L2h |
| `goal.newSubs.percent` | `{goal.newSubs.percent}` | 30% | `GetCreatorGoalsAsync` | L2h |
| `goal.newFollowers.current` | `{goal.newFollowers.current}` | 9 | `GetCreatorGoalsAsync` (type new_follower) | L2h |
| `goal.newFollowers.percent` | `{goal.newFollowers.percent}` | 45% | `GetCreatorGoalsAsync` | L2h |
| `goal.list` | `{goal.list}` | followers 82%, subs 80% | `GetCreatorGoalsAsync` | L2h |
| `goal.bot:<name>.current` | `{goal.bot:hugs.current}` | 40 | bot widget goals (`Infrastructure/Widgets/GoalSeedProvider.cs`) | L2h |
| `goal.bot:<name>.percent` | `{goal.bot:hugs.percent}` | 40% | `GoalSeedProvider.cs` | L2h |
| `charity.name` | `{charity.name}` | Sample Charity | `ITwitchCharityApi.GetCharityCampaignAsync` | L2h |
| `charity.raised` | `{charity.raised}` | €420.00 | `GetCharityCampaignAsync` (`current_amount`) | L2h |
| `charity.target` | `{charity.target}` | €1,000.00 | `GetCharityCampaignAsync` | L2h |
| `charity.percent` | `{charity.percent}` | 42% | `GetCharityCampaignAsync` | L2h |
| `charity.bar` | `{charity.bar}` | ████░░░░░░ 42% | same + meter | L2h |
| `charity.link` | `{charity.link}` | https://www.samplecharity.org | `GetCharityCampaignAsync` (`charity_website`) | L2h |
| `charity.donations.count` | `{charity.donations.count}` | 17 | `ITwitchCharityApi.GetCharityCampaignDonationsAsync` | L2h |
| `charity.donations.latest` | `{charity.donations.latest}` | ViewerOne (€10.00) | `GetCharityCampaignDonationsAsync` | L2h |
| `giveaway.isOpen` | `{if:{giveaway.isOpen}\|type !join\|no giveaway}` | type !join | `IGiveawayService` (`Application/Giveaways/Services/`) | L2h |
| `giveaway.title` | `{giveaway.title}` | Game key | `IGiveawayService` (`GiveawayDto`; field: not checked) | L2h |
| `giveaway.entries` | `{giveaway.entries}` | 37 | `IGiveawayService` | L2h |
| `giveaway.lastWinner` | `{giveaway.lastWinner}` | ViewerTwo | `IGiveawayService` | L2h |
| `giveaway.keyword` | `{giveaway.keyword}` | !join | `IGiveawayService` | L2h |

#### 7.11 `ad`, `schedule` — ads and schedule (group 12, lane L2i)

Sources: `ITwitchAdsApi.GetAdScheduleAsync` (`next_ad_at`, `last_ad_at`, `duration`, `preroll_free_time`,
`snooze_count`, `snooze_refresh_at`), already polled by `Infrastructure/Stream/AdBreak/AdScheduleWarner.cs`;
`ITwitchScheduleApi.GetScheduleAsync` (segments, vacation) with `ScheduleTimezone.cs`. Freshness: Cached(30 s) for
ads, Cached(10 min) for the schedule.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `ad.next.in` | `{ad.next.in}` | 12m | `GetAdScheduleAsync` (`next_ad_at`) | L2i |
| `ad.next.in.long` | `{ad.next.in.long}` | 12 minutes | same + Humanizer | L2i |
| `ad.next.at` | `{ad.next.at}` | 15:42 | same + zone | L2i |
| `ad.next.seconds` | `{ad.next.seconds}` | 720 | same | L2i |
| `ad.next.duration` | `{ad.next.duration}` | 1m 30s | `GetAdScheduleAsync` (`duration`) | L2i |
| `ad.last.ago` | `{ad.last.ago}` | 48m | `GetAdScheduleAsync` (`last_ad_at`) | L2i |
| `ad.last.at` | `{ad.last.at}` | 14:42 | same + zone | L2i |
| `ad.snoozes.left` | `{ad.snoozes.left}` | 2 | `GetAdScheduleAsync` (`snooze_count`) | L2i |
| `ad.snoozes.refreshIn` | `{ad.snoozes.refreshIn}` | 34m | `snooze_refresh_at` | L2i |
| `ad.prerollFree` | `{ad.prerollFree}` | 20m | `preroll_free_time` | L2i |
| `ad.isScheduled` | `{if:{ad.isScheduled}\|ad in {ad.next.in}\|no ad planned}` | ad in 12m | `next_ad_at` present | L2i |
| `ad.warning` | `{ad.warning}` | ad break in 12m, grab a snack | **CUT** (a ready-made sentence is the event response's text, not a value) | L2i |
| `schedule.next.at` | `{schedule.next.at}` | Friday 20:00 | `ITwitchScheduleApi.GetScheduleAsync` (first future segment) + zone | L2i |
| `schedule.next.date` | `{schedule.next.date}` | Friday 30 October | same | L2i |
| `schedule.next.in` | `{schedule.next.in}` | 4 days | same + Humanizer | L2i |
| `schedule.next.relative` | `{schedule.next.relative}` | in 4 days | same | L2i |
| `schedule.next.full` | `{schedule.next.full}` | next stream in 4 days, Friday 20:00 | same (Stoney's group 12 form) | L2i |
| `schedule.next.title` | `{schedule.next.title}` | Bot night | segment `title` | L2i |
| `schedule.next.game` | `{schedule.next.game}` | Software and Game Development | segment `category` | L2i |
| `schedule.next.duration` | `{schedule.next.duration}` | 3h | segment `end_time - start_time` | L2i |
| `schedule.next.isRecurring` | `{if:{schedule.next.isRecurring}\|weekly\|one-off}` | weekly | segment `is_recurring` | L2i |
| `schedule.next.viewerTime:<zone>` | `{schedule.next.viewerTime:America/New_York}` | Fri 15:00 | segment + zone conversion (NodaTime) | L2i |
| `schedule.list:<n>` | `{schedule.list:3}` | Fri 20:00 Bot night · Sun 14:00 Chill · Tue 20:00 Bot night | `GetScheduleAsync` | L2i |
| `schedule.week` | `{schedule.week}` | Fri, Sun | `GetScheduleAsync` (this week) | L2i |
| `schedule.today` | `{schedule.today}` | (empty: nothing today) | `GetScheduleAsync` (local day) | L2i |
| `schedule.vacation` | `{schedule.vacation}` | (empty: no break) | `GetScheduleAsync` (`vacation`) | L2i |
| `schedule.vacation.until` | `{schedule.vacation.until}` | (empty) | `vacation.end_time` | L2i |
| `schedule.link` | `{schedule.link}` | https://twitch.tv/samplechannel/schedule | pure (`ChannelName`) | L2i |
| `schedule.ical` | `{schedule.ical}` | https://api.twitch.tv/helix/schedule/icalendar?broadcaster_id=123456 | `ITwitchScheduleApi.GetICalendarAsync` (URL form) | L2i |

#### 7.12 `activity` — chat activity (group 13, lane L2i)

Sources: `ChannelContext.MessageCount`, `.SessionChatters`, `.LastActivityAt`; `IChatSearchService`
(`Application/Chat/Services/`); `ChatMetric.cs`, `TopChattersMetric.cs` (`Infrastructure/Dashboard/Stats/`);
`IChannelAnalyticsService.GetChatHoursAsync` → `ChannelChatHoursDto(TimeZone, Cells)`; `ITwitchChatAssetsApi.GetChattersAsync`.
Messages-per-minute needs a rolling window; L2i adds a small in-memory ring per channel beside `ChannelContext`
(not a database read on each render).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `activity.mpm` | `{activity.mpm}` | 18 | rolling 1-minute window (new ring, fed by `ChatMessageHandler.cs`) | L2i |
| `activity.mpm:<minutes>` | `{activity.mpm:5}` | 16 | same, 5-minute average | L2i |
| `activity.messages.stream` | `{activity.messages.stream}` | 2,430 | `ChatMetric.cs` | L2i |
| `activity.messages.today` | `{activity.messages.today}` | 2,610 | `IChatSearchService` (local day) | L2i |
| `activity.messages.hour` | `{activity.messages.hour}` | 1,080 | ring / `IChatSearchService` | L2i |
| `activity.chatters.unique` | `{activity.chatters.unique}` | 33 | `ChannelContext.SessionChatters.Count` | L2i |
| `activity.chatters.now` | `{activity.chatters.now}` | 51 | `ITwitchChatAssetsApi.GetChattersAsync` (total) | L2i |
| `activity.chatters.active:<minutes>` | `{activity.chatters.active:10}` | 12 | ring (distinct authors in window) | L2i |
| `activity.chatters.new` | `{activity.chatters.new}` | 4 | first-time chatters this stream (`ChannelContext.FirstChatChecked` + engagement events) | L2i |
| `activity.chatters.lurkers` | `{activity.chatters.lurkers}` | 18 | `GetChattersAsync` total − unique chatters | L2i |
| `activity.top.today` | `{activity.top.today}` | ViewerOne | `IChatSearchService` (local day) | L2i |
| `activity.top.today.count` | `{activity.top.today.count}` | 140 | same | L2i |
| `activity.top.stream` | `{activity.top.stream}` | ViewerOne (140) | `TopChattersMetric.cs` | L2i |
| `activity.top.list:<n>` | `{activity.top.list:3}` | ViewerOne 140, ViewerTwo 96, ViewerThree 40 | `TopChattersMetric.cs` | L2i |
| `activity.top.hour` | `{activity.top.hour}` | ViewerTwo | ring | L2i |
| `activity.random.weighted` | `{activity.random.weighted}` | ViewerOne (more messages, more likely) | `SessionChatters` + per-author counts this stream | L2i |
| `activity.random.recent:<minutes>` | `{activity.random.recent:5}` | ViewerTwo | ring | L2i |
| `activity.last.chatter` | `{activity.last.chatter}` | ViewerTwo | ring (last author before the trigger) | L2i |
| `activity.last.message.ago` | `{activity.last.message.ago}` | 4s | `ChannelContext.LastActivityAt` | L2i |
| `activity.busiestHour` | `{activity.busiestHour}` | 21:00 | `GetChatHoursAsync` | L2i |
| `activity.busiestDay` | `{activity.busiestDay}` | Friday | `GetChatHoursAsync` | L2i |
| `activity.commands.stream` | `{activity.commands.stream}` | 88 | `ChannelContext.CommandsUsed` | L2i |
| `activity.emotes.top.stream` | `{activity.emotes.top.stream}` | KEKW | chat messages this stream + `ChatEmoteCatalogue.cs` (count) | L2i |
| `activity.firstChatter.stream` | `{activity.firstChatter.stream}` | ViewerTwo | first message after `WentLiveAt` (`IChatSearchService`) | L2i |

#### 7.13 `emote` — emotes (group 14, lane L2j)

Sources: `ITwitchChatAssetsApi.GetChannelEmotesAsync`, `GetGlobalEmotesAsync`, `GetUserEmotesAsync`;
`IThirdPartyEmoteProviderRegistry` with `SevenTvEmoteProvider.cs`, `BttvEmoteProvider.cs`, `FfzEmoteProvider.cs`
(`Infrastructure/Chat/Providers/`); `ChatEmoteCatalogue.cs` and `Jobs/ChatTwitchEmoteCacheWarmer.cs` (cache);
`IFavoriteEmoteService`; chat messages for usage counts. Freshness: Cached(10 min) (the warmer keeps it hot).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `emote.random` | `{emote.random}` | sampleHype | `GetChannelEmotesAsync` | L2j |
| `emote.random.sub` | `{emote.random.sub}` | sampleLove | `GetChannelEmotesAsync` (`emote_type` subscriptions) | L2j |
| `emote.random.follower` | `{emote.random.follower}` | sampleWave | `GetChannelEmotesAsync` (follower) | L2j |
| `emote.random.bits` | `{emote.random.bits}` | sampleBits | `GetChannelEmotesAsync` (bitstier) | L2j |
| `emote.random.global` | `{emote.random.global}` | Kappa | `GetGlobalEmotesAsync` | L2j |
| `emote.random.7tv` | `{emote.random.7tv}` | catJAM | `SevenTvEmoteProvider.cs` | L2j |
| `emote.random.bttv` | `{emote.random.bttv}` | catJAM | `BttvEmoteProvider.cs` | L2j |
| `emote.random.ffz` | `{emote.random.ffz}` | monkaS | `FfzEmoteProvider.cs` | L2j |
| `emote.random.any` | `{emote.random.any}` | one emote of all providers | `ChatEmoteCatalogue.cs` | L2j |
| `emote.random.user` | `{emote.random.user}` | an emote the user can type | `GetUserEmotesAsync` (needs the user's token: the bot has it only for the operator; **user side not checked**) | L2j |
| `emote:<name>` | `{emote:catJAM}` | catJAM (only when it exists in the channel; else empty) | `ChatEmoteCatalogue.cs` | L2j |
| `emote:<name>\|<fallback>` | `{emote:catJAM\|:)}` | catJAM | `ChatEmoteCatalogue.cs` | L2j |
| `emote.repeat:<name>\|<n>` | `{emote.repeat:catJAM\|3}` | catJAM catJAM catJAM | `ChatEmoteCatalogue.cs` + pure | L2j |
| `emote.wall:<name>\|<rows>\|<cols>` | `{emote.wall:catJAM\|2\|2}` | catJAM catJAM / catJAM catJAM | same | L2j |
| `emote.list.channel` | `{emote.list.channel}` | sampleHype sampleLove sampleWave | `GetChannelEmotesAsync` | L2j |
| `emote.list.7tv` | `{emote.list.7tv}` | catJAM KEKW … | `SevenTvEmoteProvider.cs` | L2j |
| `emote.list.bttv` | `{emote.list.bttv}` | catJAM … | `BttvEmoteProvider.cs` | L2j |
| `emote.list.ffz` | `{emote.list.ffz}` | monkaS … | `FfzEmoteProvider.cs` | L2j |
| `emote.count.channel` | `{emote.count.channel}` | 12 | `GetChannelEmotesAsync` | L2j |
| `emote.count.7tv` | `{emote.count.7tv}` | 48 | `SevenTvEmoteProvider.cs` | L2j |
| `emote.count.bttv` | `{emote.count.bttv}` | 20 | `BttvEmoteProvider.cs` | L2j |
| `emote.count.ffz` | `{emote.count.ffz}` | 9 | `FfzEmoteProvider.cs` | L2j |
| `emote.user.top` | `{emote.user.top}` | KEKW | the user's chat messages + `ChatEmoteCatalogue.cs` (count) | L2j |
| `emote.user.top.count` | `{emote.user.top.count}` | 212 | same | L2j |
| `emote.user.favorite` | `{emote.user.favorite}` | catJAM | `IFavoriteEmoteService.ListAsync` (operator favorites; per-viewer: not checked) | L2j |
| `emote.channel.top` | `{emote.channel.top}` | KEKW | channel chat messages + catalogue (all time, Cached(1 h)) | L2j |
| `emote.channel.top.stream` | `{emote.channel.top.stream}` | catJAM | same, this stream | L2j |
| `emote.message.count` | `{emote.message.count}` | 3 | the trigger message + catalogue | L2j |
| `emote.message.first` | `{emote.message.first}` | KEKW | same | L2j |
| `emote.image:<name>` | `{emote.image:catJAM}` | https://cdn.7tv.app/emote/…/2x.webp | `ChatEmoteCatalogue.cs` (URL) | L2j |
| `emote.provider:<name>` | `{emote.provider:catJAM}` | 7TV | `ChatEmoteCatalogue.cs` | L2j |
| `emote.newest.7tv` | `{emote.newest.7tv}` | PepeLaugh | `SevenTvEmoteProvider.cs` (added date: not checked) | L2j |
| `emote.cheermote:<n>` | `{emote.cheermote:100}` | Cheer100 | `ITwitchBitsApi.GetCheermotesAsync` | L2j |

#### 7.14 `chat`, `tts`, `link` — chat and TTS formatting (group 9, lane L2j)

Pure in `Helpers/Chat/` unless named. The 500-character limit is Twitch's chat limit; Kick and YouTube limits are
read from the platform adapter (`IChatProvider`), so `chat.fit` uses the delivering platform's limit.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `chat.fit:<t>` | `{chat.fit:{music.queue.list:50}}` | the list cut at the platform limit with " …" | pure + `IChatProvider` limit | L2j |
| `chat.fit:<t>\|<end>` | `{chat.fit:{text}\|(more on the page)}` | text cut to fit, then "(more on the page)" | pure | L2j |
| `chat.fit.words:<t>` | `{chat.fit.words:{text}}` | cut at a word edge | pure | L2j |
| `chat.limit` | `{chat.limit}` | 500 | `IChatProvider` (delivering platform) | L2j |
| `chat.mention:<name>` | `{chat.mention:ViewerTwo}` | @ViewerTwo | pure (`ChatMentionName.cs` login rule for non-Latin names) | L2j |
| `chat.mention.off:<name>` | `{chat.mention.off:ViewerTwo}` | ViewerTwo (no @, no ping) | pure | L2j |
| `chat.mention.soft:<name>` | `{chat.mention.soft:ViewerTwo}` | V​iewerTwo (zero-width space: no ping) | pure | L2j |
| `chat.mention.user` | `{chat.mention.user}` | @ViewerOne | trigger seed + `ChatMentionName` | L2j |
| `chat.mention.reply` | `{chat.mention.reply}` | (empty on a threaded reply, @ViewerOne otherwise) | send mode seed (`SendReplyAction.cs`) | L2j |
| `chat.me:<t>` | `{chat.me:dances}` | /me dances (Twitch action line; plain text where unsupported) | `IChatProvider` | L2j |
| `chat.message` | `{chat.message}` | hello big world (the trigger message) | trigger seed | L2j |
| `chat.message.noCommand` | `{chat.message.noCommand}` | hello big world | the `message` seed (the chat line, seeded by `ChatMessageHandler.BuildInitialVariables`) minus its leading command word (a first word that starts with the channel's command prefix); a message without a command word stays whole | L2j |
| `chat.message.id` | `{chat.message.id}` | msg-1 | trigger seed | L2j |
| `chat.message.length` | `{chat.message.length}` | 15 | trigger seed | L2j |
| `chat.message.isAction` | `{if:{chat.message.isAction}\|/me\|}` | (empty) | trigger seed | L2j |
| `chat.message.bits` | `{chat.message.bits}` | 0 | trigger seed (`ChatMessage.BitsAmount`) | L2j |
| `chat.message.isFirst` | `{if:{chat.message.isFirst}\|first message!\|}` | (empty) | first-chat flag | L2j |
| `chat.isShared` | `{if:{chat.isShared}\|shared chat\|}` | (empty) | `ISharedChatSessionTracker` (`Infrastructure/Chat/`) | L2j |
| `chat.shared.channels` | `{chat.shared.channels}` | OtherStreamer | `ITwitchChatAssetsApi.GetSharedChatSessionAsync` | L2j |
| `chat.settings.slow` | `{chat.settings.slow}` | 3s | `ITwitchChatApi.GetChatSettingsAsync` | L2j |
| `chat.settings.followersOnly` | `{chat.settings.followersOnly}` | 10m | `GetChatSettingsAsync` | L2j |
| `chat.settings.subOnly` | `{if:{chat.settings.subOnly}\|sub-only\|open}` | open | `GetChatSettingsAsync` | L2j |
| `chat.settings.emoteOnly` | `{if:{chat.settings.emoteOnly}\|emote-only\|}` | (empty) | `GetChatSettingsAsync` | L2j |
| `chat.pinned` | `{chat.pinned}` | Welcome to the stream | `ITwitchChatApi.GetPinnedMessagesAsync` | L2j |
| `tts.plain:<t>` | `{tts.plain:hi @ViewerTwo KEKW https://a.b 𝐡𝐢}` | hi ViewerTwo hi | pure + `ChatEmoteCatalogue.cs` (drops emotes, links, @, folds fancy letters) | L2j |
| `tts.plain.keepEmotes:<t>` | `{tts.plain.keepEmotes:hi KEKW}` | hi KEKW | pure | L2j |
| `tts.numbers:<t>` | `{tts.numbers:I have 3 cats}` | I have three cats | Humanizer `ToWords` | L2j |
| `tts.lexicon:<t>` | `{tts.lexicon:gg}` | good game | `ITtsLexiconService` (channel pronunciation list) | L2j |
| `tts.voice` | — | **CUT** (section 12: no helper picks a voice) | — | L2j |
| `tts.queue.length` | `{tts.queue.length}` | 2 | `ITtsDispatchService` / `ITtsHistoryService` (queue read: not checked) | L2j |
| `tts.audioConnected` | `{if:{tts.audioConnected}\|TTS is on\|TTS page closed}` | TTS is on | as-built `ResolveAudioSourceConnected` | L2j |
| `link.x:<t>` | `{link.x:Watch {channel.url}}` | https://x.com/intent/post?text=Watch%20https%3A%2F%2Ftwitch.tv%2Fsamplechannel | pure (click-to-post, as Nightbot) | L2j |
| `link.bluesky:<t>` | `{link.bluesky:Live now}` | https://bsky.app/intent/compose?text=Live%20now | pure | L2j |
| `link.threads:<t>` | `{link.threads:Live now}` | https://www.threads.net/intent/post?text=Live%20now | pure | L2j |
| `link.mastodon:<instance>\|<t>` | `{link.mastodon:mastodon.social\|Live now}` | https://mastodon.social/share?text=Live%20now | pure | L2j |
| `link.short:<url>` | — | **CUT** (needs an outside shortener with an account) | — | L2j |

#### 7.15 `platform` — multi-platform (group 10, lane L2k)

Sources: trigger seed `user.provider`; `ChannelContext.ViewerCount` (Twitch); `IKickApiClient`
(`Application/Contracts/Kick/IKickApiClient.cs`; `KickApiClient.cs` reads `ViewerCount`); YouTube live viewers in
`Infrastructure/Chat/YouTube/YouTubeLiveChatPollWorker.cs` (`ViewerCount`); `IChannelAnalyticsService.GetPlatformSummaryAsync`
(per-platform totals); the channel's platform connections (user identities, `IUserIdentityService`).
Freshness: Cached(60 s) per platform. A platform that is not connected renders nothing (never 0 as if it were).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `platform.user` | `{platform.user}` | twitch | trigger seed | L2k |
| `platform.user.name` | `{platform.user.name}` | Twitch | trigger seed | L2k |
| `platform.user.icon` | `{platform.user.icon}` | 🟣 | trigger seed + fixed map (Twitch 🟣, Kick 🟢, YouTube 🔴) | L2k |
| `platform.event` | `{platform.event}` | twitch | event seed (as-built `provider`) | L2k |
| `platform.viewers.total` | `{platform.viewers.total}` | 60 | Twitch + Kick + YouTube counts | L2k |
| `platform.viewers.twitch` | `{platform.viewers.twitch}` | 42 | `ChannelContext.ViewerCount` | L2k |
| `platform.viewers.kick` | `{platform.viewers.kick}` | 10 | `IKickApiClient` (`KickApiClient.cs`) | L2k |
| `platform.viewers.youtube` | `{platform.viewers.youtube}` | 8 | `YouTubeLiveChatPollWorker.cs` | L2k |
| `platform.viewers.breakdown` | `{platform.viewers.breakdown}` | Twitch 42 · Kick 10 · YouTube 8 | the three above | L2k |
| `platform.viewers.share:<platform>` | `{platform.viewers.share:kick}` | 17% | same | L2k |
| `platform.live.list` | `{platform.live.list}` | Twitch, Kick, YouTube | live state per connection | L2k |
| `platform.live.count` | `{platform.live.count}` | 3 | same | L2k |
| `platform.isLive:<platform>` | `{if:{platform.isLive:youtube}\|on YouTube too\|}` | on YouTube too | YouTube live session (`IYouTubeLiveChatSessionRegistry`) | L2k |
| `platform.link.twitch` | `{platform.link.twitch}` | https://twitch.tv/samplechannel | channel connection (pure) | L2k |
| `platform.link.kick` | `{platform.link.kick}` | https://kick.com/samplechannel | Kick connection (`IKickApiClient` slug) | L2k |
| `platform.link.youtube` | `{platform.link.youtube}` | https://youtube.com/@samplechannel | YouTube connection (`IYouTubeOEmbedReader`/identity; handle field: not checked) | L2k |
| `platform.link.youtube.live` | `{platform.link.youtube.live}` | https://youtube.com/watch?v=sample | `IYouTubeLiveChatSessionRegistry` (video id) | L2k |
| `platform.links` | `{platform.links}` | twitch.tv/samplechannel · kick.com/samplechannel · youtube.com/@samplechannel | all connections | L2k |
| `platform.followers.twitch` | `{platform.followers.twitch}` | 1,234 | `GetChannelFollowerCountAsync` | L2k |
| `platform.followers.kick` | `{platform.followers.kick}` | 210 | `IKickApiClient` (followers field: not checked) | L2k |
| `platform.subscribers.youtube` | `{platform.subscribers.youtube}` | 3,400 | YouTube Data API channel statistics (client: not checked) | L2k |
| `platform.followers.total` | `{platform.followers.total}` | 4,844 | the three above | L2k |
| `platform.messages.stream:<platform>` | `{platform.messages.stream:kick}` | 120 | chat messages by provider this stream | L2k |
| `platform.chatters.stream:<platform>` | `{platform.chatters.stream:youtube}` | 6 | same, distinct authors | L2k |
| `platform.top` | `{platform.top}` | Twitch | `GetPlatformSummaryAsync` (most viewers) | L2k |
| `platform.connected` | `{platform.connected}` | Twitch, Kick, YouTube | channel connections | L2k |
| `platform.count` | `{platform.count}` | 3 | same | L2k |
| `platform.title:<platform>` | `{platform.title:youtube}` | Building a bot | YouTube live broadcast title (session registry; field: not checked) | L2k |
| `platform.uptime:<platform>` | `{platform.uptime:kick}` | 2h 14m | Kick livestream `created_at` (`IKickApiClient`; field: not checked) | L2k |

#### 7.16 `args` — command arguments (group 15, lane L2k)

Source: the command seed (`CommandInvoker.cs` builds `args`, `args.<n>`). The `args.<n>.user.*` rows are in 7.7.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `args.count` | `{args.count}` | 4 | command seed | L2k |
| `args.rest` | `{args.rest}` | hello big world (all after the first) | command seed | L2k |
| `args.<n>+` | `{args.2+}` | hello big world | command seed | L2k |
| `args.<a>-<b>` | `{args.2-3}` | hello big | command seed | L2k |
| `args.last` | `{args.last}` | world | command seed | L2k |
| `args.first` | `{args.first}` | @ViewerTwo | command seed | L2k |
| `args.<n>.clean` | `{args.1.clean}` | ViewerTwo (no @) | command seed | L2k |
| `args.<n>.number` | `{args.3.number}` | (empty: not a number) | command seed + pure parse | L2k |
| `args.<n>.number:<default>` | `{args.3.number:1}` | 1 | same | L2k |
| `args.<n>.isNumber` | `{if:{args.2.isNumber}\|n\|word}` | word | same | L2k |
| `args.<n>.isMention` | `{if:{args.1.isMention}\|mention\|text}` | mention | same | L2k |
| `args.<n>:<default>` | `{args.5:nobody}` | nobody | same | L2k |
| `args.<n>.upper` | `{args.2.upper}` | HELLO | same + text | L2k |
| `args.<n>.length` | `{args.2.length}` | 5 | same | L2k |
| `args.all.quoted` | `{args.all.quoted}` | "@ViewerTwo hello big world" | same | L2k |
| `args.all.urlEncoded` | `{args.all.urlEncoded}` | %40ViewerTwo%20hello%20big%20world | same (as Streamer.bot `rawInputUrlEncoded`) | L2k |
| `args.<n>.urlEncoded` | `{args.2.urlEncoded}` | hello | same | L2k |
| `args.isEmpty` | `{if:{args.isEmpty}\|usage: !cmd <name>\|ok}` | ok | same | L2k |
| `args.mentions` | `{args.mentions}` | @ViewerTwo | same (all @ words) | L2k |
| `args.mentions.count` | `{args.mentions.count}` | 1 | same | L2k |
| `args.numbers` | `{args.numbers}` | (empty) | same (all numeric words) | L2k |
| `args.duration:<n>` | `{args.duration:2}` (`!timer 5m`) | 5m → 300 | same + pure duration parse | L2k |
| `args.match:<n>` | `{args.match:1}` | the n-th regex capture of a regex-trigger command | trigger seed (regex triggers, `IChatTriggerService`; capture seeding: not checked) | L2k |
| `command.name` | `{command.name}` | cmd | command seed | L2k |
| `command.prefix` | `{command.prefix}` | ! | `ChannelContext.CommandPrefix` | L2k |
| `command.trigger` | `{command.trigger}` | !cmd | command seed | L2k |
| `command.alias` | `{command.alias}` | c (the alias used, else the name) | command seed | L2k |
| `command.uses` | `{command.uses}` | 31 | `IChannelAnalyticsService.GetTopCommandsAsync` (`Uses`) | L2k |
| `command.uses.user` | `{command.uses.user}` | 4 | command runs by this user (runs table; query: not checked) | L2k |
| `command.cooldown` | `{command.cooldown}` | 30s | `ChannelContext.Commands` (`CachedCommand`) | L2k |
| `command.cooldown.left` | `{command.cooldown.left}` | 12s | `ChannelContext.Cooldowns` | L2k |
| `command.level` | `{command.level}` | everyone | `CachedCommand` (permission, plain word; never a number) | L2k |

#### 7.17 `bot` — bot and system (group 18, lane L2l)

Sources: `TemplateResolver.GetBotNameAsync`; `AssemblyInformationalVersionAttribute` (`NomNomzBot.Api/Program.cs`
reads it); process start (`Environment.TickCount64` / `Process.StartTime`); `ChannelContext.Commands`,
`.LoadedAt`; `IBuiltinCommandService`, `ICommandService`, `ITimerManagementService`; the public command page route
(not checked; L2l checks the dashboard router for the viewer command list path).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `bot.name` | `{bot.name}` | SampleBot | `GetBotNameAsync` | L2l |
| `bot.mention` | `{bot.mention}` | @SampleBot | same | L2l |
| `bot.version` | `{bot.version}` | 1.42.0 | `AssemblyInformationalVersionAttribute` | L2l |
| `bot.uptime` | `{bot.uptime}` | 3d 4h | process start | L2l |
| `bot.uptime.long` | `{bot.uptime.long}` | 3 days, 4 hours | same + Humanizer | L2l |
| `bot.startedAt` | `{bot.startedAt}` | 2026-10-23 10:30 | process start + zone | L2l |
| `bot.channel.loadedAgo` | `{bot.channel.loadedAgo}` | 2h 20m | `ChannelContext.LoadedAt` | L2l |
| `bot.isMod` | `{if:{bot.isMod}\|I can moderate\|please /mod me}` | I can moderate | `IBotModeratorStatusReader` | L2l |
| `bot.prefix` | `{bot.prefix}` | ! | `ChannelContext.CommandPrefix` | L2l |
| `bot.commands.list` | `{bot.commands.list}` | !hug !lurk !so !uptime … | `ChannelContext.Commands` + enabled builtins (`DisabledBuiltins`) | L2l |
| `bot.commands.list.custom` | `{bot.commands.list.custom}` | !hug !lurk | `ChannelContext.Commands` | L2l |
| `bot.commands.list.builtin` | `{bot.commands.list.builtin}` | !so !uptime !sr | `IBuiltinCommandService` minus `DisabledBuiltins` | L2l |
| `bot.commands.list.forUser` | `{bot.commands.list.forUser}` | !hug !lurk !sr (what this user may run) | same + permission check | L2l |
| `bot.commands.count` | `{bot.commands.count}` | 24 | same | L2l |
| `bot.commands.link` | `{bot.commands.link}` | https://nomnomz.bot/c/samplechannel/commands | public viewer page (route: not checked) | L2l |
| `bot.commands.fit` | `{bot.commands.fit}` | the list cut to the chat limit, then the link | `chat.fit` + the two above | L2l |
| `bot.timers.count` | `{bot.timers.count}` | 5 | `ITimerManagementService` | L2l |
| `bot.timers.next` | `{bot.timers.next}` | !discord in 4m | `ITimerManagementService` (next run: not checked) | L2l |
| `bot.personality` | `{bot.personality}` | Informative | `ChannelContext.Personality` | L2l |
| `bot.language` | `{bot.language}` | en | `ChannelContext.Language` | L2l |
| `bot.dashboard` | `{bot.dashboard}` | https://nomnomz.bot/app/u/samplechannel | public origin (memory rule: public origin, not request scheme) | L2l |
| `bot.sourceCode` | `{bot.sourceCode}` | https://github.com/NoMercyLabs/nomnomzbot | fixed (public source link) | L2l |
| `bot.license` | `{bot.license}` | PolyForm-Noncommercial-1.0.0 | fixed | L2l |
| `bot.ping` | `{bot.ping}` | 42 ms | last EventSub/chat round-trip (source: not checked; L2l checks the WebSocket keepalive timing) | L2l |
| `bot.lastRestart.relative` | `{bot.lastRestart.relative}` | 3 days ago | process start | L2l |

#### 7.18 `fun` — fun (group 17, lane L2l)

Answer lists (8-ball, coin words) are **channel data with neutral defaults per personality tone**
(`ChannelContext.Personality`; memory rule parity-values-are-channel-data), stored as pick lists the streamer can
edit (`IPickListService`), seeded once per channel. Random rows run seeded in tests.

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `fun.8ball` | `{fun.8ball}` | one answer of the channel's 8-ball list in its tone | `IPickListService` list `8ball` + `ChannelContext.Personality` default seed | L2l |
| `fun.8ball.yes` | `{fun.8ball.yes}` | a positive answer | same list, positive part | L2l |
| `fun.8ball.no` | `{fun.8ball.no}` | a negative answer | same | L2l |
| `fun.coin` | `{fun.coin}` | heads or tails | pure (seeded) + channel words | L2l |
| `fun.coin.emoji` | `{fun.coin.emoji}` | 🪙 heads | pure | L2l |
| `fun.dice` | `{fun.dice}` | 1..6 | pure | L2l |
| `fun.dice:<sides>` | `{fun.dice:20}` | 1..20 | pure | L2l |
| `fun.dice:<n>d<sides>` | `{fun.dice:2d6}` | 2..12 | pure | L2l |
| `fun.dice.detail:<n>d<sides>` | `{fun.dice.detail:2d6}` | 3 + 5 = 8 | pure | L2l |
| `fun.dice.emoji` | `{fun.dice.emoji}` | ⚀..⚅ | pure | L2l |
| `fun.dice.emoji:<n>` | `{fun.dice.emoji:3}` | three die faces | pure | L2l |
| `fun.rps` | `{fun.rps}` | 🪨 rock, 📄 paper or ✂️ scissors | pure | L2l |
| `fun.rps.vs:<choice>` | `{fun.rps.vs:rock}` | paper — you lose | pure | L2l |
| `fun.card` | `{fun.card}` | Q♥ | pure (52-card deck) | L2l |
| `fun.slots` | `{fun.slots}` | 🍒 🍋 🍒 | pure | L2l |
| `fun.slots.win` | `{if:{fun.slots.win}\|jackpot\|try again}` | try again (reads the last `fun.slots` in this render) | render scope | L2l |
| `fun.love:<a>\|<b>` | `{fun.love:{user.display}\|{target.display}}` | 73% | pure, stable per pair and day (hash) | L2l |
| `fun.rate:<thing>` | `{fun.rate:pizza}` | 8/10 | pure, stable per thing and day | L2l |
| `fun.percent:<thing>` | `{fun.percent:luck}` | 64% | pure, stable per user and day | L2l |
| `fun.size` | `{fun.size}` | 42 cm | **CUT** (bully-data risk; memory rule viewer-pages-no-bully-data) | L2l |
| `fun.meter:<value>` | `{meter:{random.number:100}}` | ██████░░░░ 60% | pure (Stoney's group 17 form, = `meter`) | L2l |
| `fun.fact` | `{fun.fact}` | a random fact | `lookup` source uselessfacts (section 9) | L2m |
| `fun.fact:<lang>` | `{fun.fact:de}` | a German fact | same (`en`, `de` only) | L2m |
| `fun.dadjoke` | `{fun.dadjoke}` | a dad joke | icanhazdadjoke (section 9) | L2m |
| `fun.dadjoke.search:<term>` | `{fun.dadjoke.search:cat}` | a dad joke about cats | icanhazdadjoke `/search` (not checked) | L2m |
| `fun.random.emoji` | `{fun.random.emoji}` | 🎉 | pure (fixed safe set) | L2l |
| `fun.random.animal` | `{fun.random.animal}` | 🦊 fox | pure | L2l |
| `fun.random.food` | `{fun.random.food}` | 🍕 pizza | pure | L2l |
| `fun.random.color.name` | `{fun.random.color.name}` | teal | pure | L2l |
| `fun.countdown:<n>` | `{fun.countdown:3}` | 3… 2… 1… | pure | L2l |
| `fun.roulette` | `{fun.roulette}` | click (or bang 1 in 6) | pure | L2l |
| `fun.hug.count` | `{count.hugs.user:+1}` | alias, see 7.8 | `IViewerDataService` | L2f |
| `fun.ship:<a>\|<b>` | `{fun.ship:ViewerOne\|ViewerTwo}` | ViewerTwo + ViewerOne = ViewTwo | pure (name blend) | L2l |
| `fun.flip:<t>` | `{fun.flip:table}` | (╯°□°)╯︵ ǝlqɐʇ | pure (upside-down map) | L2l |
| `fun.unflip` | `{fun.unflip}` | ┬─┬ノ( º _ ºノ) | pure | L2l |
| `fun.shrug` | `{fun.shrug}` | ¯\\\_(ツ)\_/¯ | pure | L2l |
| `fun.lenny` | `{fun.lenny}` | ( ͡° ͜ʖ ͡°) | pure | L2l |

#### 7.19 `lookup` — outside lookups (group 7, lane L2m)

Every source is in section 9 with URL, limits, cache and fallback. A lookup never blocks chat longer than its
timeout; on failure it renders the row's fallback (channel-language string `template_helper_lookup_*_failed`).
Twitch user lookups use the bot's own Helix client (no outside source).

| Name | Example | Output | Real data source | Lane |
|---|---|---|---|---|
| `lookup.twitch:<login>.game` | `{lookup.twitch:{args.1}.game}` | Minecraft | `ITwitchChannelsApi.GetChannelInformationByTwitchIdsAsync` | L2m |
| `lookup.twitch:<login>.title` | `{lookup.twitch:viewertwo.title}` | Building castles | same | L2m |
| `lookup.twitch:<login>.isLive` | `{if:{lookup.twitch:viewertwo.isLive}\|live\|offline}` | offline | `ITwitchStreamsApi.GetStreamsAsync` | L2m |
| `lookup.twitch:<login>.viewers` | `{lookup.twitch:viewertwo.viewers}` | (empty: offline) | `GetStreamsAsync` | L2m |
| `lookup.twitch:<login>.followers` | `{lookup.twitch:viewertwo.followers}` | 950 | `GetChannelFollowerCountAsync` | L2m |
| `lookup.twitch:<login>.display` | `{lookup.twitch:viewertwo.display}` | ViewerTwo | `ITwitchUsersApi.GetUsersByLoginsAsync` | L2m |
| `lookup.twitch:<login>.avatar` | `{lookup.twitch:viewertwo.avatar}` | https://static-cdn.jtvnw.net/…/viewertwo.png | `GetUsersByLoginsAsync` | L2m |
| `lookup.twitch:<login>.createdAt` | `{lookup.twitch:viewertwo.createdAt}` | 2019-05-02 | `GetUsersByLoginsAsync` | L2m |
| `lookup.twitch:<login>.uptime` | `{lookup.twitch:viewertwo.uptime}` | (empty: offline) | `GetStreamsAsync` (`started_at`) | L2m |
| `lookup.twitch:<login>.lastGame` | `{lookup.twitch:viewertwo.lastGame}` | Minecraft | `GetChannelInformationByTwitchIdsAsync` | L2m |
| `lookup.twitch:<login>.url` | `{lookup.twitch:viewertwo.url}` | https://twitch.tv/viewertwo | pure | L2m |
| `lookup.twitch:<login>.followage:<channel>` | `{lookup.twitch:viewertwo.followage:samplechannel}` | 9 months | `ITwitchChannelsApi.GetChannelFollowerAsync` | L2m |
| `lookup.game:<name>.boxart` | `{lookup.game:Minecraft.boxart}` | https://static-cdn.jtvnw.net/ttv-boxart/27471-285x380.jpg | `ITwitchGamesApi.GetGamesAsync` | L2m |
| `lookup.game.top` | `{lookup.game.top}` | Just Chatting | `ITwitchGamesApi.GetTopGamesAsync` | L2m |
| `lookup.weather:<city>` | `{lookup.weather:Amsterdam}` | Amsterdam: 12 °C, light rain | Open-Meteo geocoding + forecast | L2m |
| `lookup.weather:<city>.temp` | `{lookup.weather:Amsterdam.temp}` | 12 °C | Open-Meteo | L2m |
| `lookup.weather:<city>.temp.f` | `{lookup.weather:Amsterdam.temp.f}` | 54 °F | Open-Meteo (`temperature_unit=fahrenheit`) | L2m |
| `lookup.weather:<city>.feels` | `{lookup.weather:Amsterdam.feels}` | 10 °C | Open-Meteo `apparent_temperature` | L2m |
| `lookup.weather:<city>.condition` | `{lookup.weather:Amsterdam.condition}` | light rain | Open-Meteo `weather_code` (WMO table, channel language) | L2m |
| `lookup.weather:<city>.emoji` | `{lookup.weather:Amsterdam.emoji}` | 🌧️ | `weather_code` | L2m |
| `lookup.weather:<city>.wind` | `{lookup.weather:Amsterdam.wind}` | 18 km/h SW | Open-Meteo `wind_speed_10m`, `wind_direction_10m` | L2m |
| `lookup.weather:<city>.humidity` | `{lookup.weather:Amsterdam.humidity}` | 81% | Open-Meteo `relative_humidity_2m` | L2m |
| `lookup.weather:<city>.tomorrow` | `{lookup.weather:Amsterdam.tomorrow}` | 9–14 °C, showers | Open-Meteo daily | L2m |
| `lookup.time:<city>` | `{lookup.time:Tokyo}` | 23:30 | Open-Meteo geocoding (`timezone`) + NodaTime | L2m |
| `lookup.time:<city>.date` | `{lookup.time:Tokyo.date}` | Monday 26 October | same | L2m |
| `lookup.time:<city>.offset` | `{lookup.time:Tokyo.offset}` | +8h from here | same + channel zone | L2m |
| `lookup.currency:<n>\|<from>\|<to>` | `{lookup.currency:10\|EUR\|USD}` | 10 EUR = 11.62 USD (rate of the fixture) | Frankfurter `/v2/rate/eur/usd` | L2m |
| `lookup.currency.rate:<from>\|<to>` | `{lookup.currency.rate:EUR\|USD}` | 1.162 | Frankfurter | L2m |
| `lookup.currency.date` | `{lookup.currency.date}` | 2026-10-26 | Frankfurter (rate date) | L2m |
| `lookup.define:<word>` | `{lookup.define:bot}` | bot (noun): a program that does a task automatically | Free Dictionary API | L2m |
| `lookup.define:<word>.all` | `{lookup.define:run.all}` | the meanings joined, cut to the chat limit | same | L2m |
| `lookup.define:<word>.phonetic` | `{lookup.define:bot.phonetic}` | /bɒt/ | same | L2m |
| `lookup.define:<word>.synonyms` | `{lookup.define:happy.synonyms}` | glad, joyful | same | L2m |
| `lookup.define:<word>.example` | `{lookup.define:bot.example}` | the first usage example | same | L2m |
| `lookup.translate:<lang>\|<t>` | `{lookup.translate:nl\|good morning}` | goedemorgen (Dutch output) | MyMemory `/get` | L2m |
| `lookup.translate:<from>\|<to>\|<t>` | `{lookup.translate:de\|en\|guten Morgen}` | good morning | MyMemory | L2m |
| `lookup.translate.chat:<lang>` | `{lookup.translate.chat:en}` | the trigger message in English | MyMemory + trigger seed | L2m |
| `lookup.fact` | `{lookup.fact}` | alias of `fun.fact` | uselessfacts | L2m |
| `lookup.dadjoke` | `{lookup.dadjoke}` | alias of `fun.dadjoke` | icanhazdadjoke | L2m |
| `custom.<source>.<field>` | `{custom.weather.temp}` | 21.5 | as-built custom data (`ICustomDataPollService`): the streamer's own URL source, which covers "urlfetch"/"customapi" | L1 |

#### 7.20 Cut table — forms that are not built

Each cut has a reason. A cut row that has a real source later moves into the catalog; nothing here is silently
dropped. "Seen in" names the products whose docs list the form (section 10 has the URLs).

| Form | Seen in | Reason for the cut | Where the need is met instead |
|---|---|---|---|
| `stream.marker` | none (Twitch Helix `Create Stream Marker`) | An action that writes to Twitch, not a read. A template must stay free of side effects. | A pipeline action `CreateStreamMarker` (every-action-reachable-everywhere: also in the SDK). |
| `user.shoutoutLine` | none | A shout-out text is the builtin's own reply, not a value. | The shout-out builtin and its template. |
| `ad.warning` | none | A ready-made sentence belongs to the event response's text. | `{ad.nextIn}` and `{if:…}` inside the response. |
| `tts.voice` | none | Rule bot-speaks-in-one-voice: no helper picks a voice. See section 12. | The TTS action keeps the channel's one bot voice. |
| `link.short:<url>` | none | Needs an outside shortener with an account and a key. | None. A streamer pastes a short link. |
| `fun.size` | none | Bully-data risk (rule viewer-pages-no-bully-data). | None. |
| last host / `host.*` | none | Twitch removed hosting. Not checked against the live Helix reference in this lane; L2d confirms before it adds any `host` row. | Raid rows (`event.viewers`). |
| `eval` / inline JavaScript | Nightbot `eval`, Fossabot `eval` | Runs user code inside a chat template: a security surface. | The scripts SDK (section 11) with its sandbox. |
| `stockprice` | StreamElements | Every free stock API needs a key and has a licence limit. Not checked which. | None. |
| League of Legends, TFT, PUBG, Valorant, Steam lookups | Nightbot, StreamElements, Fossabot | Each needs a game-company key and is off the Twitch scope. | `custom.<source>.<field>` (the streamer's own URL source). |
| `lastfm` | Nightbot, Fossabot | Needs a key per streamer. | `{music.*}` rows (Spotify and the song queue). |
| `ai` / chatgpt | StreamElements | An AI model in a template is not an approved source. | None. |
| TikTok / YouTube latest video | Fossabot | No client for it in this repo. | None. |
| `setgame` / `settitle` | StreamElements, Fossabot | Actions, not reads. | Pipeline actions `SetStreamGame`, `SetStreamTitle`. |
| `redeem` | StreamElements | An action. | Pipeline reward actions. |
| random DJ Khaled quote / Rainwave | Nightbot | No real value for a stream; no maintained source. | None. |
| `urlfetch` / `customapi` as a free URL | Nightbot, StreamElements, Fossabot | Fetching any URL typed in a template is a request-forgery risk. | `custom.<source>.<field>`: the streamer registers the URL once, and the poller fetches it (as-built). |

### 8. Lanes

L1 owns every shared file. The other lanes add only inside their own folders, so they run in parallel with no merge
conflict. At most 2 lanes build or test at the same time (machine load cap).

| Lane | Owns (folder `Helpers/<X>/`, strings file, test folder) | Catalog rows | Rows |
|---|---|---|---|
| **L1 core** | `TemplateParser`, `ITemplateHelperProvider`, the registry aggregate, reflection DI, coverage tests, i18n move, `TemplateHelperTypeScript` writer, `date` wrapper, `POST templates/render`, the SDK `render` call. Owns **all** shared files: `TemplateResolver.cs`, `TemplateHelperRegistry.cs`, `TemplateHelperValidator.cs`, `TemplatesController.cs`, `SdkRuntimeSurface.cs`, `DependencyInjection.cs`. | 7.1, 7.2, 7.19 last row, `{{` | 188 |
| L2a | `Helpers/Text/`, `strings_template_text.xml` | 7.3 | 108 |
| L2b | `Helpers/Numbers/` (`num`, `math`, `meter`) | 7.4 | 76 |
| L2c | `Helpers/Logic/` (`if`, `switch`, `default`, `chance`, `pick`, `set`, `var`, `include`, `random`, `roll`, `quote`) | 7.5 | 61 |
| L2d | `Helpers/Stream/` (`stream`, `channel`, `clip`) | 7.6 | 92 |
| L2e | `Helpers/People/` (`user`, `target`, `viewer`) | 7.7 | 94 |
| L2f | `Helpers/Counters/` (`count`, `list`) | 7.8 | 36 |
| L2g | `Helpers/Music/` | 7.9 | 51 |
| L2h | `Helpers/LiveEvents/` (`poll`, `prediction`, `hypetrain`, `goal`, `charity`, `giveaway`) | 7.10 | 85 |
| L2i | `Helpers/Ads/`, `Helpers/Activity/` (`ad`, `schedule`, `activity`) | 7.11, 7.12 | 52 |
| L2j | `Helpers/Emotes/`, `Helpers/Chat/` (`emote`, `chat`, `tts`, `link`) | 7.13, 7.14 | 67 |
| L2k | `Helpers/Platforms/`, `Helpers/Arguments/` (`platform`, `args`, `command`) | 7.15, 7.16 | 61 |
| L2l | `Helpers/Bot/`, `Helpers/Fun/` | 7.17, 7.18 | 56 |
| L2m | `Helpers/Lookups/` + one client per outside source | 7.19 | 43 |

(The Rows column is the count of the lane column in the catalog; the command is in section 13. L1 holds 188 because
it also owns the 14 date rows and 3 L1 rows listed under other sections: `{{`/`}}`, `\{`/`\}` and `custom.<source>.<field>`.)

Rules for every lane brief (checked by `brief-check`):

1. Order: L1 first (parser, provider interface, registry, writer, tests). L2 lanes start when L1's interface is on
   `master`. L2 lanes run in parallel, at most 2 building at a time.
2. A lane touches no shared file. A row that needs a shared change goes to L1 as a request in the lane's handoff.
3. Each lane ships: provider class(es) of one namespace each, `strings_template_<ns>.xml` in `values` and `values-nl`,
   tests that render every row against the section 5 fixture and assert the Output cell (state, not "returned
   non-null"), and a `Sample` on every entry.
4. C# briefs state: explicit types, never `var` (only for anonymous types); the license header on each new file;
   `Result<T>` over exceptions; run `scripts/slice-check.ps1`; names are `NomNomzBot.*`.
5. A helper with a per-streamer word list or value reads it as channel data with a neutral default
   (parity-values-are-channel-data), never a constant.
6. One item per builder: a lane with more than 60 rows splits into sub-slices (for example L2a: case and trim, then
   pad and wrap, then split and join), each its own commit.

### 9. Outside lookups

Fetched or opened on 2026-10-26 in this lane (status code and the first bytes read). Limits are quoted from the
provider's page; "not stated" means the page gave none, and L2m checks again before shipping.

| Source | URL | Key | Limits and terms | Fetched today | Cache | Timeout | Fallback string | Rows |
|---|---|---|---|---|---|---|---|---|
| Open-Meteo geocoding | `https://geocoding-api.open-meteo.com/v1/search?name=&count=&language=` | none | Free tier: 600 per minute, 5,000 per hour, 10,000 per day; **non-commercial use only**, CC-BY 4.0 (`https://open-meteo.com/en/terms`). | 200, JSON with `timezone` `Europe/Amsterdam` | city to place: 30 d | 2 s | `template_helper_lookup_weather_failed` | `lookup.weather`, `lookup.time` |
| Open-Meteo forecast | `https://api.open-meteo.com/v1/forecast?latitude=&longitude=&current=…&daily=…&timezone=auto` | none | same as above | 200, `current` and `daily` blocks returned | 10 min | 2 s | `template_helper_lookup_weather_failed` | `lookup.weather.*` |
| Frankfurter | `https://api.frankfurter.dev/v2/rate/eur/usd` | none | No key, no quota; an abuse rate limit (page text read in part 1). Daily rates. | 200, `{"date","base","quote","rate"}` | 6 h | 2 s | `template_helper_lookup_currency_failed` | `lookup.currency.*` |
| Free Dictionary API | `https://api.dictionaryapi.dev/api/v2/entries/en/<word>` | none | Key and limits **not stated** (not checked). | 200 for `bot`; an unknown word returns a "No Definitions Found" JSON body | 7 d | 2 s | `template_helper_lookup_define_failed` | `lookup.define.*` |
| icanhazdadjoke | `https://icanhazdadjoke.com/` (`Accept: application/json`) | none | A custom `User-Agent` is requested; limits **not stated**. | 200, `{"id","joke","status"}` | none; a pool of 20 jokes is prefetched and served in turn | 2 s | the pool's last joke, or `template_helper_lookup_joke_failed` | `fun.dadjoke`, `lookup.dadjoke` |
| uselessfacts | `https://uselessfacts.jsph.pl/api/v2/facts/random?language=en` | none stated | Limits **not stated**. | 200, `{"id","text","source","language"}` | none; pool of 20 prefetched | 2 s | `template_helper_lookup_fact_failed` | `fun.fact`, `lookup.fact` |
| MyMemory | `https://api.mymemory.translated.net/get?q=&langpair=en\|nl` | none | 5,000 characters per day anonymous, 50,000 with `de=<email>`; `q` at most 500 bytes (part 1). | 200, `responseData.translatedText` returned | 1 d per text and pair | 3 s | `template_helper_lookup_translate_failed` | `lookup.translate.*` |
| Twitch Helix (user, stream, game, follower) | the bot's own client (`ITwitchUsersApi`, `ITwitchStreamsApi`, `ITwitchChannelsApi`, `ITwitchGamesApi`) | the bot's token | Helix rate limit through the existing client | not fetched (needs a live token; not run in this lane) | 60 s | 2 s | `template_helper_lookup_twitch_failed` | `lookup.twitch.*`, `lookup.game.*` |

Rules for all lookups:

1. A lookup never blocks chat longer than its timeout; it renders its fallback string (channel language) instead.
2. Every provider sits behind one interface in `Helpers/Lookups/` (for example `IWeatherClient`); a test stubs the
   `HttpMessageHandler` with the lookup fixture of section 5. No test calls a live service.
3. A client sends `User-Agent: NomNomzBot/<version>`; the Cached rows use `HybridCache` keyed by source and query.
4. The poller limits per source are enforced per process, not per channel, so 1,000 channels cannot exceed the
   provider limit. Open-Meteo's 600 per minute is the tightest: the 10-minute cache keeps a busy bot far below it.

**OPEN DECISION D3 (Stoney): Open-Meteo is free for non-commercial use only.** NomNomzBot is PolyForm Noncommercial and self-hosted
bots are free, but the project also has a hosted option (`saas` mode, run by NoMercy Labs only; nobody else may earn money with NomNomzBot).
A hosted, paid use is commercial under the Open-Meteo terms quoted above. Options: (a) ship weather and local time
on Open-Meteo for self-hosted bots only and switch the two weather rows off in `saas` mode; (b) buy the Open-Meteo
commercial plan (cost and terms **not checked**); (c) pick another source after a new benchmark. Until he picks, L2m
builds the weather client behind `IWeatherClient` so the source can change without touching a template, and builds
(a): the rows render the fallback string when the bot runs in `saas` mode.

### 10. Benchmark

Products: Streamer.bot, Nightbot, StreamElements, Fossabot. Sources were opened on 2026-10-26: a plain fetch worked
for all four (Streamer.bot redirects `/guide/variables` to `/guide/core/variables`; Fossabot was read in a real
browser in part 1, and part 2 found its page also loads by plain fetch). A feature below is in the table only
because the product's page names it; the rows were counted again in part 2 by searching each page's text for the
form's name. Forms read only in part 1 and not re-found are marked "part 1".

| Source | URL |
|---|---|
| Streamer.bot | `https://docs.streamer.bot/guide/core/variables` |
| Nightbot | `https://docs.nightbot.tv/variables` |
| StreamElements | `https://docs.streamelements.com/chatbot/variables` |
| Fossabot | `https://fossabot.com/docs/variables` |

Status: **have** = on `master`; **partial** = part is on `master`; **missing** = a planned catalog row; **not-doing** =
in the Cut table with a reason.

| Feature | Seen in | Source | Ours | Status | Slice |
|---|---|---|---|---|---|
| Date and time in the channel zone | Nightbot `time`, StreamElements `time`, Fossabot `time` | all three pages | `{time.now}`, `{date:now\|…}` (7.2) | have | L1 |
| Date arithmetic and formats | none of the four lists a date calculator | pages above | `{date:<source>\|+1d\|format:…}` | have (we lead) | L1 |
| Count up to and down to a date | Nightbot `countdown`, `countup`; Fossabot `countdown`, `countup` | Nightbot, Fossabot | `{date:…\|until:days}`, `{date:…\|since}` | have | L1 |
| Named counters (read) | Nightbot `count`; StreamElements `count`, `getcount`; Fossabot `count` | all three | `{count.deaths}` | have | L2f |
| Counter next to the stream, per viewer | Streamer.bot `userCounter` (part 1) | Streamer.bot | `{count.deaths.stream}`, `{count.hugs.user}` (7.8) | missing | L2f |
| Random number in a range | Fossabot `randint`; StreamElements `random` | Fossabot, StreamElements | `{random.number:5\|50\|5}` | have | L1 |
| Random phrase from a list | Fossabot `rngphrase` | Fossabot | `{pick:a\|b\|c}`, `{list.pick:snacks}` | have | L1 |
| Math in a template | StreamElements `math`; Fossabot `math`; Streamer.bot `$math()$` | all three pages | `{math:…}` (7.4) | missing | L2b |
| Text length, parse | Streamer.bot `$length()$`, `$parse()$` | Streamer.bot | `{text.length:…}`, `{num.parse:…}` (7.3, 7.4; both names checked in the catalog) | missing | L2a, L2b |
| Repeat text n times | StreamElements `repeat`; Fossabot `repeat` | both | `{text.repeat:3\|ha}` | missing | L2a |
| URL encode and decode | StreamElements `pathescape`, `queryescape`; Fossabot `urlencode`, `urldecode`, `pathencode`, `pathdecode` | both | `{text.url.encode:…}`, `{text.url.decode:…}`, `{text.path.encode:…}` (7.3) | missing | L2a |
| Conditional output | StreamElements `if` | StreamElements | `{if:…\|a\|b}`, `{switch:…}` (7.5) | missing | L2c |
| Command arguments, query, query string | Nightbot `arguments`, `query`, `querystring`; StreamElements `args`; Fossabot `query`, `querystring`, `index`, `fromindex`, `start:end` | all three | `{args.1}`, `{args.all}`, `{args.2+}`, `{args.2-3}` (7.16) | partial | L2k |
| Raw and escaped input | Streamer.bot `rawInput` | Streamer.bot | `{event.rawMessage}`, `{args.all.urlEncoded}` (7.1, 7.16) | partial | L2k |
| Message id | StreamElements `msgid`; Fossabot `msgid` | both | `{chat.message.id}` (7.14) | missing | L2j |
| Sender and target user | Nightbot `user`, `touser`; StreamElements `sender`, `touser`, `user`; Fossabot `sender`, `user` | all three | `{user.display}`, `{target.display}` | have | L1 |
| User level or rank | Nightbot `userlevel`; StreamElements `user` (points, rank) | both | `{user.role}`, `{user.rank:<board>}` (7.7) | missing | L2e |
| Points name and balance | StreamElements `pointsname`, `user` | StreamElements | `{user.points}`, `{user.points.name}` (7.7) | missing | L2e, L2d |
| Channel, game and title | Nightbot `channel`, `twitch`; StreamElements `channel`, `game`, `title`; Fossabot `channel`, `game`, `title` | all three | `{channel.display}`, `{stream.game}`, `{stream.title}` | have | L1 |
| Uptime and downtime | StreamElements `uptime`; Fossabot `uptime`, `downtime` | both | `{stream.uptime}`, `{stream.last.since}` (7.6) | partial | L2d |
| Follow age and account age | Fossabot `followage`, `accountage` | Fossabot | `{user.followAge}`, `{user.accountAge}` | have | L1 |
| Chatters list or count | Fossabot `chatters` | Fossabot | `{activity.*}` (7.12), `{random.chatter}` | partial | L2i |
| Games played in a stream | Fossabot `gamesplayed` | Fossabot | `{stream.games.thisStream}` (7.6) | missing | L2d |
| Charity progress | Fossabot `charity` | Fossabot | `{charity.*}` (7.10) | missing | L2h |
| Bits and Twitch reward fields | Fossabot `bits`, `twitchreward` | Fossabot | `{event.bits}`, `{event.reward}` | have | L1 |
| Third-party emotes (7TV, BTTV, FFZ, Twitch) | StreamElements, Fossabot `7tvemotes`, `bttvemotes`, `ffzemotes`, `twitchemotes` | both | `{emote.*}` (7.13) | missing | L2j |
| Bot uptime | Fossabot `botuptime` | Fossabot | `{bot.uptime}` (7.17) | missing | L2l |
| Weather | Nightbot `weather`; StreamElements `weather`; Fossabot `weather` | all three | `{lookup.weather:Amsterdam}` (7.19, D3) | missing | L2m |
| Quote of the channel | StreamElements `quote`; Fossabot `quote`, `references` | both | `{random.quote}`, `{quote:12}` (7.5) | missing | L2c |
| Fetch a streamer-owned URL | Nightbot `urlfetch`; StreamElements `customapi`; Fossabot `customapi` | all three | `{custom.<source>.<field>}` (as-built, safer) | have | L1 |
| Global variables and persisted values | Streamer.bot `~name~` globals | Streamer.bot | `{var.<name>}`, `{set:x=5}` (7.5; per-render only, no persistence yet: the persisted form is the counters, 7.8) | partial | L2c |
| Click-to-post social links | Nightbot `x`, `bluesky`, `threads`; Fossabot `x`, `mastodon` | Nightbot, Fossabot | `{link.x:…}`, `{link.bluesky:…}`, `{link.mastodon:…}` (7.14) | missing | L2j |
| Game stats (LoL, TFT, PUBG, Valorant, Steam) | Nightbot, StreamElements, Fossabot | all three | none | not-doing (key and scope, 7.20) | none |
| Last.fm | Nightbot, Fossabot | both | none | not-doing (key per streamer, 7.20) | none |
| `eval` in a template | Nightbot, Fossabot | both | none | not-doing (code in a template; scripts SDK covers it) | none |
| AI answer in a template | StreamElements `ai` | StreamElements | none | not-doing (not an approved source) | none |
| Stock price | StreamElements `stockprice` | StreamElements | none | not-doing (key) | none |
| Set game or title from a template | StreamElements, Fossabot `setgame`, `settitle` | both | pipeline actions | not-doing (an action, not a read) | none |
| Currency conversion, dictionary, translation, joke, fact | none of the four lists them | pages above | `lookup.*`, `fun.*` (7.19, 7.18) | missing (we lead) | L2m |
| Literal braces / escape | Streamer.bot `\` escapes (part 1) | Streamer.bot | `\{`, `{{` (D1) | missing | L1 |

That is 40 rows. Rows marked "(we lead)" are forms none of the four products lists in the pages read; they come
from Stoney's 18 groups, not from the benchmark. Every **missing** and **partial** row names its lane; every
**not-doing** row has its reason.

### 11. SDK and surfaces

Rule one-parameterized-read-not-many-endpoints: a family of reads is one endpoint and one typed SDK call, never one
per item. Helpers are template forms. The 1,069 rows add **no** REST route and **no** SDK method per helper.

**One SDK call.** Today the SDK has `format(template, values)` only (a plain `{name}` fill,
`SdkRuntimeSurface.cs:665-667`). L1 adds

```ts
NomNomz.template.render(template: string, values?: Partial<NnzTemplateValues>): Promise<string>
```

`NnzTemplateKey` is a union written by a `TemplateHelperTypeScript` writer that reflects the registry (the
`StreamMetricTypeScript` pattern), and `NnzTemplateValues` maps a seed key to its value type. A new helper is a new
registry row; it never adds a method. `format` stays for plain fills.

**One automation call.** `POST api/v1/templates/render` with `{ template, context?, values? }` returns `{ text }`.
It runs under the channel's own scope and the same limits (depth 8, 4 KB). `GET api/v1/templates/helpers?context=`
(as-built, `TemplatesController.cs:46`) lists the rows.

**Surfaces.** Every place where a user writes a template resolves it through the one resolver. The list was found
by searching `server/src` for `TemplateResolver` and `ITemplateResolver`.

| Surface | File | Today | Plan |
|---|---|---|---|
| Command reply | `Commands/CommandInvoker.cs` | resolver | same resolver, new parser |
| Builtin reply | `Commands/Builtins/BuiltinResponseComposer.cs` | resolver | same |
| Event response | `Platform/Eventing/EventResponseExecutor.cs` | resolver | same |
| Timer | `Commands/Jobs/TimerService.cs` | resolver | same |
| Pipeline engine and actions | `Platform/Pipeline/PipelineEngine.cs`; `Chat/PipelineActions/SendMessageAction.cs`, `SendReplyAction.cs`, `AnnounceAction.cs`; `Tts/PipelineActions/PlayTtsAction.cs`, `TtsSynthesizeAction.cs`; `Discord/PipelineActions/SendDiscordNotificationAction.cs`; `Stream/PipelineActions/ShoutoutAction.cs`; `Music/PipelineActions/PlaylistAddAction.cs`; `PickLists/PipelineActions/PickFromListAction.cs`; `MediaShare/PipelineActions/*` | resolver | same |
| Discord notification | `Discord/DiscordNotificationDispatcher.cs`, `DiscordEmbedMapper.cs` | resolver | same |
| Webhook body | `Webhooks/WebhookBodyTemplateRenderer.cs` | resolver | same |
| Preview | `Platform/Templating/TemplateSampleRenderer.cs` | sample values | uses `Sample` from the registry (section 4) |
| Save-time check | `Platform/Templating/TemplateHelperValidator.cs` | one-level regex | the new parser |
| Scripts SDK | `CustomCode/ScriptHostBridge.cs`, `DevPlatform/SdkRuntimeSurface.cs` | `format` only | add `NomNomz.template.render` |
| Overlay and widget SDK | `Api/Controllers/OverlaySdkController.cs` | not checked | add `NomNomz.template.render` (same typed call) |
| Automation API | `Api/Controllers/V1/TemplatesController.cs` | list only (no render route found by `grep -n render`) | add `POST templates/render` |
| Dashboard | the template editors | helper list | grouped by namespace with search (shadcn `Command`); no UI is written in this lane |

**Parity test (every-action-reachable-everywhere).** A test fails when (1) the keys of the registry differ from the
keys in the written `NnzTemplateKey` union; (2) a surface in the table calls anything other than the one resolver
(a source scan like `TemplateHelperCoverageTests` does today); (3) a seed key a surface provides is missing from
`NnzTemplateValues`.

#### 11.1 Viewer text (a viewer's own words)

A viewer's own text is a reward input (TTS or text) and the `{args}` of a command. It renders through
`TemplateResolver.ResolveViewerAsync`, never through the full resolver. The channel turns it on with the feature
`ViewerTemplateCapabilities.FeatureKey`, and the viewer needs the permission action. Text with no `{` before a `}`
skips every check.

**What a viewer can use.** Only the seeds `user`, `user.name` and `user.id` (the viewer's own name and id), plus
every helper whose row is `TemplateHelperContexts.StandardAndViewer`. A helper qualifies when it writes nothing,
reads nothing private and has a bounded cost. The live list is `GET api/v1/templates/helpers?context=Viewer`: 242
helpers on the box on 2026-10-31 (commit `e5e1be720`), up from 124 before the logic, number and fun groups opened.

| Group | Open to viewers | Closed, and why |
|---|---|---|
| Channel and stream fields, `user.*`, `text.*` | yes | |
| Logic (`if`, `switch`, `chance`, `coalesce`, `default`, `literal`, `chars.*`, `pick*`, `random.number/decimal/percent/bool/letter/color`) | yes | `if.<path>.matches`: it compiles the viewer's regex, and each use can cost the full 250 ms timeout |
| Numbers (`num.*`, `math.*`, `meter*`) | yes | |
| Fun (`fun.*`) | yes | `fun.8ball`: it reads the channel's private pick list |
| `random.quote`, `random.chatter*` | no | they read channel data |
| `include`, `set`, `count`, `custom`, `viewer.data` | no | they write state or read private data |

A closed helper, also inside an open `if` branch, prints as the viewer wrote it and never runs. Viewer `pick` draws
keep no no-repeat memory, so viewer text cannot grow a shared list.

**Limits** (`ViewerTemplateLimits.WithOutputCap`, `IViewerTemplateResolver.cs`):

| Limit | Value | What happens past it |
|---|---|---|
| Nesting depth | 3 (a lone token is depth 1) | refused: `too_deep` |
| Copies, pad width, dice, emoji, countdown start, meter width | 20 | cut to 20 (the broadcaster keeps the larger caps) |
| Output length | TTS: the channel's TTS character cap; text: 500 characters | refused: `too_long` |

**What a viewer gets on a refusal.** A refused text (`too_deep`, `too_long`, or `no_permission`) is used exactly as
the viewer typed it, braces included. Chat shows it and TTS speaks it. The bot logs "Viewer template text left
literal" and, when the reward audits, publishes `ViewerTemplateRefusedEvent` with the reason and the input length.

### 12. Voice

Helpers render **text only**. Whatever speaks the text (chat, announce, TTS, Discord) keeps the channel's one bot
voice (rule bot-speaks-in-one-voice). A viewer's own voice is used only when the spoken text is that viewer's own
words (a TTS reward, reading their message); the TTS action decides that, never a helper. For that reason `tts.voice`
is cut (7.20), and the `tts.*` rows in 7.14 are read-only state such as `tts.audioConnected`. No helper takes a voice
argument, and no helper chooses a voice from a requester id.

### 13. Row count

Command (run 2026-10-26 on this file):

```
grep -E '^\| `.*\| L[0-9a-z]+ \|$' .claude/docs/design/spec/template-helpers-catalog.md | grep -vc CUT
```

| Section | Namespaces | Rows |
|---|---|---|
| 7.1 | as-built keys (aliases) | 171 |
| 7.2 | `date` | 14 |
| 7.3 | `text` | 108 |
| 7.4 | `num`, `math`, `meter` | 76 |
| 7.5 | `if`, `switch`, `default`, `chance`, `pick`, `set`, `var`, `include`, `random`, `roll`, `quote` | 62 |
| 7.6 | `stream`, `channel`, `clip` | 92 |
| 7.7 | `user`, `target`, `viewer` | 94 |
| 7.8 | `count`, `list` | 35 |
| 7.9 | `music` | 51 |
| 7.10 | `poll`, `prediction`, `hypetrain`, `goal`, `charity`, `giveaway` | 85 |
| 7.11 | `ad`, `schedule` | 28 |
| 7.12 | `activity` | 24 |
| 7.13 | `emote` | 33 |
| 7.14 | `chat`, `tts`, `link` | 34 |
| 7.15 | `platform` | 29 |
| 7.16 | `args`, `command` | 32 |
| 7.17 | `bot` | 25 |
| 7.18 | `fun` | 36 |
| 7.19 | `lookup`, `custom` | 40 |
| **Total** | | **1069** |

Of the 1,069 rows, 171 are as-built keys (kept as aliases), 14 are as-built date forms and 884 are new forms. The
target of 1,000 or more counts every form a template can use, as-built and new; the new forms alone are 884. The
Cut table (7.20) lists 17 forms that are not counted (6 of them also appear as CUT rows inside 7.6 to 7.18). Three decisions were open; Arc decided them on 2026-10-27 (Stoney can overrule):

- **D1 decided:** keep `{{key}}` output as built (`{{user}}` renders `{ViewerOne}`); `\{` is the literal-brace escape.
- **D2 decided:** `num.currency` always takes an explicit currency code; the form without a code stays cut.
- **D3 decided:** weather uses Open-Meteo behind an interface, on for self-host, off in saas mode (saas mode is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs; running it for yourself, your friends and your community is always free).
- **L2d decided:** `stream.game.short` and `text.lines.wrap` keep what the lanes built (`" / "` joiner for wrap).

#### Parked helper decisions, answered by Stoney on 2026-10-27

Stoney answered the five parked template-helper questions on 2026-10-27. His answers, as given:

- `activity.level`: "Channel sets levels (Recommended)". Each channel picks its own message-count steps in settings; the bot ships defaults the channel can change. Stoney was asked about it as "how active a viewer is (for example 'regular')", so it is a per-viewer level and not the chat messages-per-minute level. Built as `{user.activity.level}` and `{target.activity.level}` (7.7; `{args.<n>.user.activity.level}` follows from the user rows). The channel settings `ViewerCasualFrom` (default 10), `ViewerRegularFrom` (default 100) and `ViewerVeteranFrom` (default 500) are message counts, read and written with the other channel basics. The level is `new`, `casual`, `regular` or `veteran` from the viewer's real message count in the channel. The chat messages-per-minute level was dropped: `{activity.mpm}` stays.
- `include.builtin`: "Keep it (Recommended)". Built as `{include.builtin:<key>}` in 7.5.
- `chat.message.noCommand`: "Keep it (Recommended)". Built as in 7.14.
- `command.*` against `include.command`: "Both, rename include (Recommended)". `{command.*}` keeps the running-command info (7.16). Including another command is `{include.cmd:name}`. The short form `{command.<name>}` is gone, and a data migration (`RewriteIncludeCommandKey`, both migration sets) rewrites every saved `{include.command:...}` to `{include.cmd:...}`. No alias stays.
- X Live helpers: "Park until X Live exists (Recommended)". **Parked.** The catalog has no X Live row and no code reads X Live. When X Live is a platform connection (SHORTCOMINGS-EXECUTION-PLAN S031), the `platform.*` rows in 7.15 get their X Live forms in the same slice.

## 2026-06-16-custom-command-execution

Status: **directionally decided**. Red-team verdict: **NEEDS-WORK** (must-fix list below).
Authoring language: **TypeScript** — DECIDED 2026-06-16 (DX preserved via tsserver/Monaco; safely sandboxable in both modes; keeps the No-Roslyn rule).

### Decisions

1. **Capability ladder (3 tiers).** Each tier absorbs a slice of demand so the tier above never grows unbounded.
   - **T1 Template commands** — string templates over the 90+ template vars (`VariableResolver`), zero logic. Default "new command" UX. ~80% of commands.
   - **T2 Visual pipeline** — ordered typed action blocks + conditions/branch, rendered from the action registry. The heart of the product.
   - **T3 Code escape hatch** — a single sandboxed `RunCode` block droppable inside a T2 pipeline. The pressure valve that caps block sprawl. **T3 is a block *within* T2, not a separate authoring surface.**

2. **Execution runtime — split by deployment mode, behind one `IScriptExecutor`.**
   - **SaaS (multi-tenant):** JS-in-WASM via **Wasmtime** (`wasmtime-dotnet`). The only memory-safe, deny-by-default, in-process boundary on .NET 10 (CAS/AppDomain sandboxing is gone). WIT host API = the capability allowlist; tokens injected host-side, never in the sandbox.
   - **Self-hosted (single-user):** **Jint** (managed JS interpreter). Threat model inverts — optimise DX + resource-safety, not isolation.
   - **Language: TypeScript/JavaScript, NOT C#.** Untrusted C# cannot be sandboxed on .NET 10 (full host trust); this also keeps the **"No Roslyn" rule intact**. Author in TypeScript for full type-safety + autocomplete; executes as JS in both runtimes. *(DECIDED: TypeScript — confirmed 2026-06-16. C# was rejected: unsandboxable multi-tenant, and self-host-only C# would split into two languages.)*

3. **Visual blocks — EXTEND the existing pipeline engine, do NOT build node-RED.** `CommandActionRegistry` already *is* the node registry; `ICommandAction` is self-describing (`Type`/`Category`/`Description`/`ExecuteAsync`). ~18 blocks for 80% coverage; `RunCode` + `HttpRequest` absorb the long tail. Stay linear-with-branch, not free-form DAG (YAGNI).

4. **Trust boundary = capability broker (not the process edge).** User logic names an *intent* bound to a resource owner it already controls — never a credential, URL, or another tenant. Per-tenant pre-authorized client injection (`SpotifyClient` bound to `ctx.BroadcasterId`, token injected host-side). `SongRequestAction` already does this — make it an enforced invariant (save-time schema validator + architecture test forbidding tenant/credential/url params on any `ICommandAction`).

5. **Token storage — one `IIntegrationTokenVault`, two impls, DI-selected by mode.** SaaS = envelope encryption (per-tenant DEK in AES-256-GCM wrapped by KMS/HSM KEK; AAD = tenant+provider+keyVersion; crypto-shred = GDPR erasure in O(1)). Self-host = local AEAD key (AES-256-GCM + HKDF). The vault is the only decryptor; tokens never leave the client factory.

6. **DX (Streamer.bot-grade) preserved:** one typed `bot` facade (`bot.chat.send`, `bot.music.queue`, `bot.vars`, `bot.args`); editor types generated from the same source the engine validates against (zero drift); validate-on-save (fail at save, never mid-stream); per-unit cache swap keyed by `tenant+version` for no-restart hot reload.

### Red-Team findings — resolved and open

The original verdict was NEEDS-WORK. Status of each finding against current code:

#### Resolved
1. **Cross-tenant IDOR.** `TenantResolutionMiddleware` now verifies the authenticated caller may act as the requested channel (`IChannelAccessService.CanResolveTenantAsync`). A mismatch fails closed with 403. Anonymous callers select a channel for public endpoints only, and suspended tenants are refused.
2. **Tenant query filter (app-level half).** `ITenantScoped` entities get a global query filter bound to `ICurrentTenantService` (`ModelBuilderExtensions`), next to the `DeletedAt` soft-delete filter.
3. **Transplantable token crypto.** The AES-CBC `IEncryptionService` is replaced by `IFieldCipher` (`AesGcmFieldCipher`, AES-256-GCM) with AAD = `CipherAad` (tenant + provider + key version).
4. **Fail-closed engine semantics.** `PipelineEngine` blocks the step on an unknown condition type, unknown action type and unknown block kind.
6. **Egress.** `HttpEgressAllowlist` (per-channel destinations), `EgressAddressGuard` (loopback, RFC-1918, link-local incl. 169.254.169.254, IPv4-mapped IPv6) and `EgressHttpClient` (redirects off).
9. **GDPR erasure.** `ErasureService` anonymizes the profile and hard-deletes chat messages, with an `ErasureRequest` pipeline and preview.

#### Open
- **Postgres RLS (second half of #2).** `SET app.tenant_id` per connection plus RLS policies are not built. Tracked under the RLS owner question.
- **#5 WIT host-import contract.** A fuzz release gate for every host import does not exist yet.
- **#7 Aggregate DoS controls.** Per-execution host-call budget, fuel and epoch interruption exist (`JintScriptExecutor`, `WasmtimeScriptExecutor`). Global (cross-channel) concurrency and admission control, per-tenant rate limits on side-effecting imports, and a cumulative `Wait` cap need a re-check.
- **#8 Interim OS-confined worker + Jint.** Still rejected as a multi-tenant boundary unless it is one confined process per tenant per execution.

#### Key files
`Api/Middleware/TenantResolutionMiddleware.cs` (#1), `Infrastructure/Platform/Auth/CurrentTenantService.cs` (#1), `Infrastructure/Platform/Persistence/Extensions/ModelBuilderExtensions.cs` (#2), `Infrastructure/Platform/Security/AesGcmFieldCipher.cs` (#3), `Infrastructure/Platform/Pipeline/PipelineEngine.cs` (#4/#7), `Infrastructure/CustomCode/` (`JintScriptExecutor`, `WasmtimeScriptExecutor`; #5/#7), `Infrastructure/Sandbox/` (`EgressAddressGuard`, `EgressHttpClient`; #6), `Infrastructure/Identity/ErasureService.cs` (#9), `Infrastructure/Music/PipelineActions/SongRequestAction.cs` (correct broker pattern, only as safe as `ctx.BroadcasterId`).
