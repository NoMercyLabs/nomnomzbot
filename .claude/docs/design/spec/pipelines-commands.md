# Pipelines and Commands

Command and pipeline engine, tree model and editor, custom events, automation API, template helpers. Each H2 is one former spec; its name is the old file name.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

## commands-pipelines

**Status:** as-built reference + design intent. Text marked **unbuilt** is design intent that no code implements, and its build-or-cut call belongs to the owner. Data source of truth: the locked DB schema `.claude/docs/design/spec/data-schema.md` (G.2, G.2a, G.3, G.4, H.1–H.7, I.1, I.2, M.5). Conventions: `Result<T>` over exceptions; app JSON = Newtonsoft.Json; `Guid` ids (`Guid.CreateVersion7()`); tenant key `BroadcasterId : Guid`; soft delete via `IsDeleted` + `DeletedAt` filter.

**Owns:** authored `Commands` (T1 template / T2 pipeline / T3 code), built-in enable and override (`ChannelBuiltinCommands`), the pipeline model (`Pipelines` / `PipelineSteps` / `PipelineStepConditions`), the engine, `ICommandAction` blocks, condition evaluators, template variables, per-command cooldowns, `Timers`, `EventResponses` and run telemetry (`PipelineExecutions`).
**Consumes, does not redefine:** the T3 sandbox (`IScriptExecutor`, see `code-execution`), chat send and moderation (`IChatProvider`), music, tenant resolution, the event bus, the HTTP egress client and the token vault.

Action catalogue (the source of truth): `GET channels/{channelId}/pipelines/actions`. Tree model: `pipeline-control-flow` and `pipeline-tree-and-editor` below.

### 1. Entities

Entity classes live in `Domain/Commands/Entities/` (`Command`, `ChannelBuiltinCommand`, `CommandCooldownState`, `NamedCounter`, `Pipeline`, `PipelineStep`, `PipelineStepCondition`, `PipelineExecution`, `Timer`, `EventResponse`, `CommandUsage`, `ChatTrigger`, `VoiceTrigger`, `PipelineTrigger`, `PipelineRunState`, `ScheduledPipelineTask`, `PlatformBuiltinReplyDefault`, `PlatformEventResponseDefault`). Columns: the entity files and `data-schema.md`. Facts the code does not make obvious:

- `ConfigSchemaVersion : int` (default 1) on every app-JSON config table is the per-row upcast anchor.
- `PipelineStep.ConfigJson` MUST NOT carry tenant, credential or URL keys (`ICommandConfigValidator` enforces it). `CodeScriptId` is set only when `ActionType = "run_code"`. An unknown `ActionType` fails the save. `PipelineStepCondition.ConditionType` unknown fails closed.
- `Pipeline.GraphJsonCache` is a cache only; the step rows are truth (but 174 live pipelines had a graph and no step rows on 2026-10-19, so the cache is the working source for flat command pipelines).
- `PipelineExecution` and `CommandUsage` are append-only. `CommandUsage` has no writer; `UseCount` and `LastUsedAt` fold from `CommandExecutedEvent` via `CommandUseCountHandler`.
- `CommandCooldownState` has an entity and a `DbSet` but nothing reads or writes it; cooldowns are in memory (§3.11).
- `Command` adds `PresetKey` (the fun-command preset; `POST commands/{commandName}/reset-to-preset` restores it). `ChannelBuiltinCommand.OverridesJson` is a plain `string?` blob (shape in §11).
- `HttpEgressAllowlist` (H.7) is owned here as config; the `http_request` client is the sandbox's. Per row: `MaxResponseBytes`, `MaxRequestBytes` (default 8192; reject, never truncate), `AllowRequestBody` (default false), `AllowedMethods` CSV (default `GET`), optional `PathPrefix`.
- `MinPermissionLevel` is persisted as the ladder value; the DTOs expose the rung name (`Everyone`, `Subscriber`, `Vip`, `Artist`, `Moderator`, `LeadModerator`, `Editor`, `Broadcaster`), never a number.

### 2. Domain events

Built: `CommandExecutedEvent` (`Succeeded = false` on a failed run) and `VoiceTriggerFiredEvent`, in `Domain/Commands/Events/`. The engine records runs in `PipelineExecution` rows instead of events.

**Unbuilt (design intent, build-or-cut is the owner's call):** `BeforeCommandExecutedEvent`, `AfterCommandExecutedEvent`, `PipelineExecutionStartedEvent`, `PipelineExecutionCompletedEvent`, `PipelineStepFailedEvent`, `PipelineExecutionDeniedEvent` (deny reasons `concurrency`, `rate_limit`, `host_call_budget`, `step_cap`, `disabled`, `unknown_action`, `unknown_condition`), `CommandCooldownBlockedEvent`, `TimerFiredEvent`, `BuiltinCommandToggledEvent`, `EventResponseTriggeredEvent`. Each would be a `sealed` record inheriting `DomainEventBase` with payload fields only.

### 3. Services

Interfaces: `Application/Commands/Services/` and `Application/Abstractions/`. The services take `string broadcasterId` (parsed to a `Guid` inside; a bad id fails `VALIDATION_FAILED`). `Guid broadcasterId` is design intent.

#### 3.1 `ICommandService`

CRUD for authored commands, keyed by name. Runtime resolution is not here: the chat handler resolves from the in-memory `ChannelRegistry` cache.
- `CreateAsync` normalizes and validates the name, prefix, templates and helpers, enforces `NameNormalized` uniqueness, checks the `custom_commands` and response-variation quotas, validates the pipeline binding, persists, and invalidates the registry cache. `UpdateAsync` re-validates the same way.
- `DeleteAsync` writes an audit `Record` (`command_deleted`) before the soft delete, invalidates the cache and publishes a config-changed event. No entity holds a foreign key to `Command.Id`.
- `ExecuteAsync` is the partial non-chat path that §12 replaces with `ICommandInvoker`.

#### 3.2 Command dispatch

`ICommandDispatcher` does not exist. The single entry is `ChatMessageHandler` (`Infrastructure/Chat/EventHandlers/ChatMessageHandler.cs`), an `IEventHandler<ChatMessageReceivedEvent>` on the hot path. Order:
1. Read the prefix (`ChannelContext.CommandPrefix`, default `!`); resolve an authored command from the registry cache (`ResolveAuthoredCommand`), else a built-in from `IBuiltinCommandCatalog`. No database hit.
2. Check the caller's rung against `MinPermissionLevel`; a refusal sends a notice.
3. Check global and per-user cooldowns through `ICooldownManager`.
4. Execute: `template` renders through `ITemplateResolver`; `pipeline` or `code` builds a `PipelineRequest` for `IPipelineEngine.ExecuteAsync`; a built-in runs `IBuiltinCommand.ExecuteAsync` and replies through `IBuiltinResponseComposer` (§11).
5. Set the cooldown and publish `CommandExecutedEvent`.

The same handler fires chat triggers, sound triggers, passive clip links and poll votes.

**Prefix and match rules** (`ChannelRegistry` cache; `PrefixMode` `Default` / `Custom` / `None`; `MatchMode` `StartsWith` / `Exact` / `Contains` / `Regex`):
- Effective prefix: `Default` = channel prefix, `Custom` = `CustomPrefix`, `None` = empty.
- `StartsWith`: message starts with prefix + trigger, then end or whitespace. `Exact`: whole message equals it. `Contains`: it appears as a whitespace-delimited keyword. `Regex`: the message matches `MatchPattern`, with no prefix prepended.
- Precedence: reserved data-rights commands (`!forgetme`, `!gdpr`) resolve first and cannot be shadowed or disabled; then authored commands before built-ins; `StartsWith` / `Exact` before `Contains`; the longest trigger wins among equal modes. Matching is case-insensitive on `NameNormalized`. No match is not an error.
- A `Regex` pattern compiles once per cache load (`IgnoreCase`, 100 ms timeout; backtracking, not `NonBacktracking`); an invalid pattern is skipped with a warning (§6.4).
- `command.prefix` renders the firing command's effective prefix; `bot.prefix` renders the channel prefix.

#### 3.3 `IPipelineEngine` (`Application/Abstractions/Pipeline/IPipelineEngine.cs`, impl `Infrastructure/Platform/Pipeline/PipelineEngine.cs`)

- `ExecuteAsync` loads the pipeline, seeds variables and runs the step tree **fail-closed**: an unknown `ActionType` or `ConditionType` aborts; an action exception or failed result stops the run (`Failed`); a step with `ContinueOnError` survives a failed result; a `try` block catches a failure in its body. It enforces the global and per-channel concurrency gates, the total-action, iteration, recursion and runtime caps, and writes one `PipelineExecution` row with bounded step logs.
- `ResumeAsync`, `ResumeSuspendedRunsForEventAsync` and `ResumeTimedOutWaitsAsync` back `wait_for_event` (`EventResponseExecutor` and `WaitForEventTimeoutSweepWorker` drive them). `CancelAllForChannelAsync` cancels active and suspended runs on stream-offline.
- `PipelineOutcome`: `Completed`, `Stopped`, `Failed`, `PartiallyFailed`, `TimedOut`, `Cancelled`, `AbortedBudget`, `Suspended`.

**Unbuilt: non-user (system-actor) triggers.** A `webhook` or `manual` run has no `Users` row. Design: a reserved `WebhookSystemActor.UserId = Guid.Empty` passed as `TriggeredByUserId`; the engine never dereferences it as a FK and skips per-user permission and cooldown gates, while concurrency admission still applies. No constant or engine branch exists today.

#### 3.4 `IPipelineService`

- `Create/UpdateAsync` accept the editor graph JSON, validate through `ICommandConfigValidator`, normalize into `Pipeline` + `PipelineStep` + `PipelineStepCondition` rows, refresh `GraphJsonCache`, publish a config-changed event and invalidate caches.
- `GetBlastRadiusAsync` counts the commands, chat triggers, timers and event responses that point at a pipeline (`GET pipelines/{id}/blast-radius`); the dashboard shows it before a delete.
- `DeleteAsync` is a soft delete that does not fail when the pipeline is in use: it first clears `PipelineId` on every referencing row, so the previewed blast radius is the real one. (A `pipeline_in_use` rejection was not built.)
- Dry validation is `POST pipelines/validate`; a dry run is `POST pipelines/{id}/test-run` (`IPipelineTestRunService`).

#### 3.5 Compiler and registries: unbuilt

No `IPipelineCompiler` or action/condition registry exists. The engine loads persisted steps (or the cached graph from `PipelineGraphBuilder`) and resolves `IEnumerable<ICommandAction>` / `IEnumerable<ICommandCondition>`, multi-bound by assembly scan (`AddImplementationsOf<…>`, transient). Dropping a class in registers it. Hot reload comes from `IChannelRegistry` cache invalidation on save.

#### 3.6 `ICommandConfigValidator` (`Infrastructure/Platform/Pipeline/CommandConfigValidator.cs`)

Save-time, fail-closed; the capability-broker invariant lives here. Rejects `MISSING_ACTION_TYPE`, `UNKNOWN_ACTION_TYPE`, `STEP_COUNT_EXCEEDED` (over 100), `BANNED_CONFIG_KEY` (`url`, `secret`, `webhook_url`, `api_key`, `token`, `password`, `credential`, `authorization`, `bearer`), `URL_IN_CONFIG`, `UNKNOWN_TEMPLATE_HELPER`, `INVALID_RESOURCE_ID`. `NormalizeResourceIdFields` rewrites a picker's ULID to the owned `Guid`.

**Unbuilt (design intent):**
- `ValidateCommand`: `PrefixMode=Custom` needs a non-empty `CustomPrefix` of at most 8 chars; `Default` / `None` need it empty; `Regex` needs a non-empty `MatchPattern` of at most 200 chars that compiles; other modes need it empty. Today the fields are stored as sent.
- Tainted-payload guard: for `TriggerKind=webhook`, a security-sensitive action parameter (`ban` / `timeout` `UserRef`, `shoutout` `TargetChannel`, `http_request` `Fqdn` / `Path` / `Method`, `send_webhook` endpoint id) that binds a `payload.*` token fails closed (`tainted_payload_in_sensitive_param`). `payload.*` is attacker-authored: it may drive a display branch, never a moderation or egress target. No `TaintedVariables` bag exists.

#### 3.7 Timers

CRUD is `ITimerManagementService`; scheduling is `TimerService` (`Infrastructure/Commands/Jobs/TimerService.cs`, `BackgroundService`). It ticks every 30 s under an `IRunOnceGuard` lease. An enabled timer fires when `IntervalMinutes` elapsed and enough chat messages arrived (`MinChatActivity`, in memory). It sends `Messages[NextMessageIndex]` through `ITemplateResolver`, or dispatches `PipelineId` with `{timer.message}`, advances the index, and sets `LastFiredAt`. `FireOnce` timers disable after the first fire.

#### 3.8 `IEventResponseService`

- `UpsertAsync`: `ResponseType="pipeline"` needs a valid `PipelineId`; one row per `(BroadcasterId, EventType)`. `ResetToDefaultAsync` resets the row in place (`POST .../event-responses/{eventType}/reset`, 204) and never removes it.
- Runtime is `IEventResponseExecutor.ExecuteAsync` (chat message, overlay and/or pipeline, TTS when `SpeakWithTts`; also wakes `wait_for_event` runs). `ReplayAsync` re-runs the full response.

**Decision: an `EventResponse` row is a seeded catalogue entry, never user-created or deleted (S-EVENTRESPONSE-NO-CREATE, 2026-08-28).** `EventResponseDefaultsSeeder` seeds one disabled row per `EventResponsePresetCatalog` type per channel. The dashboard only toggles, edits and resets. `event_responses` has no `[CountedResource]` and no `LimitedResourceRegistry` entry (a cap on a fixed-size set would be decorative).

**Decision: tone-aware defaults (2026-09-30).** A row with `FollowsPlatformDefault = true` speaks in the channel's personality tone (`Channel.Personality`, five tones, Informative default). Precedence, same as built-in replies (§11): the platform admin's `PlatformEventResponseDefault.Message` when not null, then one random line from `EventResponseToneCatalog` for `(eventType, tone)` with an Informative fallback, then nothing. A null admin `Message` means use the tone catalogue; an admin edit wins for every tone. A row with its own text never changes with the tone. `EventResponseDto.ToneLines` shows the lines the bot picks from; the first edit of a following row copies the first line into `Message` (`AdoptPlatformDefaultAsync`). Changing the tone shows how many rows change voice and how many keep their text. Rejected: LLM-generated lines at send time (burst latency and cost, no preview, a moderation risk).

#### 3.9 `IBuiltinCommandService`

Per-channel enable and overrides for code-defined built-ins (G.2a). Built-ins are catalogue-defined, never seeded rows, so a fresh channel always lists them. `SetEnabledAsync` upserts the toggle row (absent = enabled with catalogue defaults). `SetSpeakWithTtsAsync` and `UpdateSettingsAsync` merge into `OverridesJson` without dropping other fields. `ResetAsync` clears the cooldown and permission overrides. Reply texts go through `IBuiltinReplyService` (§11).

#### 3.10 Built-in catalogue

`IBuiltinCommandCatalog` is a static registry of code-defined built-ins, one class each in `Infrastructure/Commands/Builtins/`. `IBuiltinCommand` carries `BuiltinKey`, cooldown and permission defaults, `IsReserved` (data-rights built-ins cannot be overridden) and `ExecuteAsync(BuiltinCommandContext)`. A built-in reads what it needs from injected services and replies through `IBuiltinResponseComposer`. `stats` (alias `profile`) composes `IViewerAnalyticsService.GetProfileAsync`, `ICurrencyAccountService` and `IEconomyLeaderboardService`.

#### 3.11 `ICooldownManager`

Synchronous and in memory (`CooldownManager`, singleton, keyed by channel and command name). Cooldowns do not survive a restart and are not shared across instances. **Unbuilt:** an async `Guid commandId` interface written through `CommandCooldownState`, and a Redis variant for multi-node.

#### 3.12 Actions and conditions

`ICommandAction` is self-describing for the editor (snake_case `ActionType`, `Category`, `Description`, typed `Fields`, `ExecuteAsync`); `ICommandCondition` has `ConditionType` and `EvaluateAsync`. Files: `Application/Abstractions/Pipeline/`.

#### 3.13 Tier authoring-count enforcement (consumer-side wiring; owner `monetization-billing`)

`ICommandService` and `ITimerManagementService` read `IBillingTierService.GetEntitlementAsync` and compare `LimitValue` to the live count before persisting. Keys: `custom_commands`, `timers`, `response_variations_per_trigger` (`-1` = unlimited). At the limit: `Result.Failure("tier_limit_reached", new { LimitKey, Limit, CurrentTier, Current })`, mapped to 403 beside `BILLING_LIMIT`. Self-host resolves every key to `-1`. Downgrade grandfathers existing content and blocks only additions. Only volume is tiered, never template expressiveness. Not re-verified against the as-built services.

### 4. DTOs

`Application/Commands/Dtos/` (`CommandDtos.cs`, `PipelineDtos.cs`, `TimerDtos.cs`, `EventResponseDtos.cs`); engine types in `Application/Abstractions/Pipeline/`. `Tier`, `PrefixMode` and `MatchMode` are plain strings on the wire. The pipeline graph is one JSON document (`graph`) of `PipelineStepDefinition` (`condition`, `action`, `stop_on_match`, `continue_on_error`, `id`, `parent_step_id`, `branch`, `block_kind`, `block_config`, `order`). A deliberate stop is `ShouldStop` (set by the `stop` action). Action config keys are snake_case.

### 5. Endpoints

Controllers extend `BaseController`, `[ApiVersion("1.0")]`, `[Authorize]`, per channel under `api/v{version}/channels/{channelId}/...`. The channel must be owned by the caller (`IChannelAccessService`); a mismatch is 403. Routes and DTOs: `Api/Controllers/V1/` (`CommandsController`, `BuiltinsController`, `PipelinesController`, `PipelineExecutionsController`, `TimersController`, `EventResponsesController`) and `server/openapi/v1.json`. There is no `DELETE event-responses/{eventType}` and no public controller for the engine or cooldowns.

**Role gate.** `[RequireAction("<key>")]` runs `IActionAuthorizationService` against seeded `ActionDefinitions` (`ActionDefinitionSeeder`). `*:read` keys (`commands:read`, `pipelines:read`, `pipelines:validate`, `eventresponses:read`, `timers:read`) default to Moderator and may be lowered to Vip. `*:write` keys default to Moderator and cannot be lowered; a broadcaster may raise any floor through `ChannelActionOverride`. Blast-radius, test-run and platform-default restore need `pipelines:write`. `BuiltinsController` gates on `commands:read` / `commands:write`.

#### 5.1 Per-channel edit and reset-to-default

The rule: every system-provided thing is editable per channel and can be put back on the platform default. Editing never touches the platform copy.

| Thing | Edit | Reset |
|---|---|---|
| Built-in command | `PUT builtins/{key}/settings`, `PATCH builtins/{key}`, `PUT builtins/{key}/tts` | `DELETE builtins/{key}/settings` |
| Built-in reply | `PUT builtins/{key}/replies/{slot}` | `DELETE builtins/{key}/replies/{slot}` |
| Fun-command preset | `PUT commands/{name}` | `POST commands/{name}/reset-to-preset` (`GET command-presets` previews) |
| Platform-template timer | `PUT timers/{id}` | `POST timers/{id}/platform-default/restore` |
| Platform-template pipeline | `PUT pipelines/{id}` | `POST pipelines/{id}/platform-default/restore` |
| Event response | `PUT event-responses/{eventType}` | `POST event-responses/{eventType}/reset` |
| Economy game | `PUT economy/games` | `POST economy/games/{gameType}/reset` |
| TTS config | `PUT tts/config` | `POST tts/config/reset` |
| System widget | `WidgetsController` | no reset route re-verified |

Platform admins edit the defaults through the `*DefaultsAdminController` family; a channel that has not overridden a field follows the new default.

### 6. Actions, conditions, template variables

#### 6.1 Actions

The registry is the source of truth: `GET pipelines/actions` lists over 100 action types with category, description and typed fields. Do not duplicate the list here. Rules for all actions: fail-closed (unknown type rejected at save and at run), no tenant, credential or URL config keys, `BroadcasterId` from `PipelineExecutionContext`.

Facts the registry does not show:
- `wait` is the shipped delay type (there is no `delay`). `counter` actions are tenant-scoped atomic upserts and return the new value as `Output`. `run_code` takes only a `CodeScriptId` Guid (no inline source) and resolves `CurrentVersionId` for `IScriptExecutor`. `send_webhook` takes only an opaque `OutboundWebhookEndpointId` Guid; the URL, secret and SSRF boundary live on the endpoint and its egress row.
- `run_pipeline` (inline shares and merges the variable bag, detached is independent, depth-capped), `break` and `continue` belong to `pipeline-control-flow`. `schedule_pipeline` is §10.
- **Unbuilt:** `random_response` (pick one message, send it), `http_request` (egress only to an enabled `HttpEgressAllowlist` row: FQDN-pinned, no redirects, method in `AllowedMethods`, body only when `AllowRequestBody` and under `MaxRequestBytes`, path under `PathPrefix`, result into `ResultVariable`) and `send_whisper` (would call `ITwitchWhispersApi.SendWhisperAsync` on the bot identity's own user token, gated by `chat:whisper:send` (not seeded; seed it with the action), rate-limited per tenant).

#### 6.2 Conditions

Built (`Infrastructure/Platform/Pipeline/`): `user_role` (param `min_role` or `role`, a rung name; true when the user's rung is at or above it; fail-closed on an unknown name), `random` (param `chance` or `percent`), `comparison` (left / operator / right, rendered values). `Negate` inverts. Unknown `ConditionType` aborts the run, never treats as true.

**Unbuilt:** `var_compare` and `cooldown` conditions, and a shared `IValuePredicate` (operators `contains`, `equals`, `iequals`, `startswith`, `endswith`, `matches`, `gt`, `lt`, `gte`, `lte`; `gt`/`lt` numeric, false when a side is non-numeric). The template `if` helper has its own `ValuePredicate` (`Helpers/Logic/ValuePredicate.cs`).

#### 6.3 Template variables

The shipped grammar is single-brace, parsed by `TemplateParser` (`Infrastructure/Platform/Templating/Parsing/`) and resolved by `TemplateResolver`. The helper list is `GET api/v1/templates/helpers`; the design is the `template-helpers-catalog` section below. The earlier `{{ … }}` design (balanced-brace walker, `ITemplateEngine`, `{{if.all(…)}}` composites, taint threading, a `{{user.level}}` number) is superseded and not built; users see rung names, never numbers (`{user.role}`). Unknown tokens render as written.

**Decision: a token whose value is a duration or instant uses one central formatter** (not per token). Durations: no argument = the 2 most significant non-zero units; `:N` = N units; `:unit:unit` = exactly those units (`y mo w d h m s`; `m` is minutes, `mo` is months); `:short` = compact. Instants: no argument = month name plus 24 h time in the channel zone with a zone label (never locale-numeric, which is ambiguous); presets `:iso` (UTC), `:date`, `:time`, `:datetime`, `:shortdate`, `:longdate`, `:relative`. The data layer stays ISO 8601 UTC.

**Inbound webhook namespace.** A verified inbound webhook run is pre-seeded by the dispatcher with `webhook.provider`, `webhook.event`, `webhook.id` and every body field as `payload.<field>`. The resolver stays I/O-free; heavy tokens (Helix, economy, music) are pre-seeded the same way.

**Boolean tokens are never printed.** A state such as `user.isSub` is a value for `if`, `switch` and pipeline conditions. Where a fixed word reads naturally, a word token exists (`stream.status` is `live` or `offline`).

##### Date expressions `{date:…}` (as-built, code `Infrastructure/Platform/Templating/Dates/`)

Stoney, 2026-10-26: "i think i have asked for date options in templates before but there is only time and date and the formatting options are very lacking. i like ALL possible combinations possible and also have calculations possible with many combinations"

Syntax: `{date:<source>|<step>|…|<output>}`. Steps run left to right; the output step is optional and last; keywords are not case-sensitive. NodaTime does zones and calendar math; Humanizer does relative text and ordinals.
- **Sources:** `now` (channel zone, UTC when unset), `utc`, a date or date-time without offset (read as channel local), an instant with offset, or any `{variable}` holding one (`{stream.startedAt}`, `{followed_at}`, `{viewer.firstseen}`).
- **Calculation:** `+1y -2mo +3w -4d +5h -6m +7s` (chain: `+1y-2mo+3d`); `start:` / `end:` of `day`, `week` (Monday), `month`, `year`; `next:<weekday>` / `prev:<weekday>` (strict); `tz:<IANA or Windows zone>`; `lang:<language>` (default channel language, else English). Years, months, weeks, days move the wall clock (Jan 31 + 1 month = last day of February); hours, minutes, seconds move real time.
- **Output:** none = `yyyy-MM-dd HH:mm`; `format:<pattern>` (.NET custom or standard letter; `[o]` = ordinal day); `relative`; `ordinal`; `until[:unit]`; `since[:unit]`; `diff:<date>[:unit]`. Units: `years` … `seconds` (whole totals), `breakdown` (calendar parts), `human` (default, 2 largest parts).
- An invalid expression renders as written and logs one warning; it never throws into chat.
- The API needs real culture data (`InvariantGlobalization` false) and the `en` and `nl` satellite resources for Dutch names. Every form is registered in `TemplateHelperRegistry` (prefix `date:`) with help text `template_helper_date_expr_*`.

##### Conditional helper (`if`)

Built as `Helpers/Logic/IfTemplateHelpers.cs`. Decided shape: one form `{if:<condition>|<then>|<else>}`; branches are lazy and may nest `{…}` and `if`; an empty else is allowed. The rendered output is always the author's branch text, never the tested value, so a predicate may read a tainted `payload.*` value without emitting it. Full syntax: `template-helpers-catalog` §3 and the `GET api/v1/templates/helpers` list.

##### Pronoun helpers

The triggering user's `Users.PronounId` (+ `Pronouns` row R.1) drives one stateful left-to-right pass (`nameIntroduced`, `lastSubjectSingular`). These tokens are the one documented exception to "resolution is pure per token": they are order-dependent inside one template, in document order, also through nested branches.
- **Explicit mode** (a grammatical pronoun is set): every reference renders the same pronoun from the R.1 columns (`subject`, `object`, `possessive`, `possessivepronoun`, `reflexive`); agreement from `IsSingular`.
- **Smart-alternation mode** (none set, or `any` / `other`): the first subject or possessive reference renders the name (singular agreement, `Name's` for the possessive); every later one is they/them/their (plural agreement).
- `{user.verb:SING|PLUR}` picks by agreement; `presenttense`, `pasttense`, `tense` (needs `isLive`, else left intact), `status`, `genderedterm` (dude, dudette, friend); `pronouns` is a display-only badge (`She/They`, `He/Him`, default `they/them`) that does not advance the state and ignores the alt slot for grammar (`pronouns.md` D4). `target.*` mirrors every `user.*` key.
- Capitalization follows the key (`subject` gives "they", `Subject` gives "They"). A `usernamePronunciation` override replaces the name for TTS. Unset or scrubbed pronouns fall back to smart alternation, so rendering never needs a stored pronoun.

**Decisions on tokens (catalog scope).**
- `channel.views`: stays catalogued until re-verified against the live Helix docs (full-coverage rule: never drop an external-API item on a "deprecated" claim without checking).
- Economy rank-tier, daily and streak tokens depend on `economy.md` modeling them; they join the `economy.*` helpers then. No change to the resolver.

#### 6.4 `IRegexMatcher` (unbuilt design)

No `IRegexMatcher` exists (grep of `server/src`, 0 hits). `ChannelRegistry` compiles command and chat-trigger patterns itself (100 ms timeout, backtracking; a timeout counts as no match; no save-time validation). The design for when it is built: one shared matcher behind `MatchMode=Regex`, the `if` `matches` operator and `var_compare`; `RegexOptions.NonBacktracking | Compiled` (linear time, so ReDoS is impossible by construction); `ValidateAndCompile` rejects patterns over 200 chars (`invalid_match_pattern`) and constructs NonBacktracking cannot compile (backreferences, lookaround, atomic groups; `unsupported_regex_construct`); a defense-in-depth 50 ms timeout that returns no-match and logs; compiled patterns cached in a bounded LRU.

### 7. DI and dependencies

`Infrastructure/DependencyInjection.cs` (`AddInfrastructure`): the `I<X>Service` convention scan, explicit lines for the engine, validator, catalogue and cooldown manager, assembly scans for actions and conditions (transient). Workers: `TimerService`, `ScheduledPipelineExpiryService`, `WaitForEventTimeoutSweepWorker`. `IRunOnceGuard` is `NoOpRunOnceGuard` (single node) or `PostgresRunOnceGuard`. Open: the pipeline JSON code still uses System.Text.Json although Newtonsoft.Json is the binding convention.

### 9. Decisions (resolved)

1. `run_code` boundary: the sandbox and `IScriptExecutor` belong to `code-execution`; this spec owns only the `run_code` action surface and the broker invariant in `ICommandConfigValidator`.
2. JSON library is Newtonsoft.Json (binding convention, overrides the stack doc).
3. `BuiltinKey` identity is code-defined by `IBuiltinCommand` classes; no seeded rows, no migration.

### 10. Deferred one-shot pipeline execution (as-built)

"Run pipeline P once, T seconds from now, with these variables", durable across restarts. Not the `wait` action (holds a concurrency slot and hits the 5-minute timeout), not a `Timer` (recurring), not a `RedemptionTimer` (reward-scoped).

- **Entity `ScheduledPipelineTask`** (tenant-scoped, no soft delete): `PipelineId` (resolved at schedule time), `PipelineName` (display fallback), `DueAt`, `VariablesJson`, the triggering user, `Status` (`pending` / `fired` / `cancelled` / `expired`), `DedupeKey`, `FiredAt`. Index `(Status, DueAt)`; partial unique `(BroadcasterId, DedupeKey) WHERE Status = 'pending'`, so rescheduling with a key replaces the one live run. Lifecycle is a status machine, not a delete, so a fired row can never fire twice.
- **`IScheduledPipelineService`**: `ScheduleAsync` and `ScheduleByNameAsync` (case-insensitive, enabled pipelines only) clamp the delay to [1 s, 24 h] and update the live pending row in place when a dedupe key matches; `CancelAsync`, `CancelByDedupeKeyAsync`, `ListPendingAsync`; `FireDueAsync` marks a due task terminal before dispatch (crash-safe), and a task more than 10 minutes late is `expired`.
- **Sweeper `ScheduledPipelineExpiryService`**: a 5-second tick, cross-tenant; the first tick after boot is the startup sweep.
- **Surfaces:** action `schedule_pipeline` (`pipeline`, `delay_seconds`, optional `dedupe_key`; captures the current variables) and script capability `schedule.pipeline` (`NomNomz.api.schedule.pipeline(name, delaySeconds, variables?, dedupeKey?)`, `custom_code` feature-gated).
- **REST:** no channel-level `pipelines/scheduled` routes. Only the platform-admin queue exists on `AdminController` (policy `IamManage`): `GET admin/jobs` (all tenants, newest first) and `POST admin/jobs/{taskId}/retry` (writes a new due-now row; refused for succeeded, queued, cancelled or orphaned jobs; audited and rate-limited).

### 11. Built-in reply catalogue (every reply editable per channel)

Stoney, 2026-09-29 (directive): the streamer edits every reply of every built-in from the dashboard, with the same control as the system overlay editor: see the default, edit, preview, reset. No built-in reply stays hardcoded. This supersedes the single `CustomResponseTemplate` field.

- **Slots.** A reply slot is one reply case of one built-in, keyed `(builtinKey, slot)` (for example `(sr, added)`, `(sr, notconfigured)`). Every sentence a built-in or the chat handler can send is a slot. Each is declared once in `ToneTemplateCatalog` with five tones (Informative first, its first line is the shipped default) and its declared variables. Constants: `BuiltinResponseSlots`. Services return a typed error code plus data, never reply text. Non-command groups: `system` and `botstatus`.
- **Precedence (`IBuiltinResponseComposer`):** the channel override for `(builtinKey, slot)`; the platform admin's reply (`PlatformBuiltinReplyDefault`); a random variation of the channel's tone (Informative if none); the built-in's neutral fallback. The composer reads overrides itself (`IChannelBuiltinReplyOverrides`), so no slot is forgotten and none leaks into another.
- **Storage.** `ChannelBuiltinCommand.OverridesJson` = `{ responses: { slot: template }, speakWithTts, cooldownSeconds, minPermissionLevel }` (codec `BuiltinOverridesJson`; permission floor stored as the ladder value, converted to a rung name at the edge; absent field = inherit). The legacy `responseTemplate` is still read for the built-in's legacy slots and rewritten into `responses` on the next write.
- **Locked slots.** A reserved data-rights built-in cannot be overridden (`isLocked: true`), except `forgetme/done`; its mandatory re-entry clause is appended in code.
- **Validation.** `ITemplateHelperValidator.Validate(template, TemplateHelperContext.Command, declaredVariables)`: each placeholder is a declared slot variable or a registered helper valid in the Command context; unknown gives `VALIDATION_FAILED` with a did-you-mean; max 500 chars; blank = reset.
- **API** (`BuiltinsController`, `api/v1/channels/{channelId}/builtins`): `GET /replies` (`commands:read`), `PUT /{builtinKey}/replies/{slot}` and `DELETE …` (`commands:write`). DTOs `BuiltinReplyGroupDto`, `BuiltinReplyDto`, `BuiltinReplyVariableDto` (`Source` = `channel` | `platform` | `tone`; `DefaultTemplate`, `ToneVariations`, `EffectiveTemplate`, `IsOverridden`, `IsLocked`, `SampleValue` per variable). i18n keys `builtin.reply.<key>.<slot>.label|.description` and `builtin.reply.var.<name>`, in `server/i18n/schema-i18n-keys.manifest.json`.
- **Dashboard.** Each built-in row has **Edit replies** (outline); one card per slot with label, effective text and an Overridden badge; inline edit with variable chips and a live preview; **Save** is the one primary action; **Reset to default** is destructive-ghost, shown only when overridden, with confirmation. Locked slots are read-only. `system` and `botstatus` sit behind a **Bot replies** row.

### 12. Binding targets: a command or a pipeline

Stoney, 2026-10-19: "Oh and why can't I select a command directly instead of a pipeline that calls a single command? Quite useless cpu cycles"

Related rule (`action-reach.md`, Stoney 2026-10-13): "every action must be reachable form any place if the user desires this, that is why we have an SDK, it must all be exposed everywhere a user can create actions and reactions".

**Decision (built: `ICommandInvoker`, `BindingTarget`, `TargetPicker`, automation `AllowedTargets`, the wrapper migration).** Every place that says "what runs" holds one `BindingTarget` `{ kind: command | pipeline | action, id }`: one shared type on the server, one shared picker in the dashboard. A command target runs the command directly, with no wrapper pipeline.

- **Synthetic invocation context** for a run outside chat: `who` = the user the trigger names, else the channel's bot identity with the broadcaster role (Automation API: the token); `args` = the surface's text; `trigger.source` = `reward`, `timer`, `event`, `chat_trigger`, `automation` or `schedule`; `user.role` resolved as chat does; permission and cooldown skipped; `send_reply` falls back to `send_message`. One runner, `ICommandInvoker` (`Commands/CommandInvoker.cs`), replaces the unused `CommandService.ExecuteAsync`; no surface re-implements the chat path.
- **Wrapper migration.** A wrapper is a one-step pipeline bound by a surface, not customized (`PlatformSourceHash` equals the seeded hash, or an auto-made Stream Deck pipeline named by its action type) and unreferenced (`PipelineStepReferenceScanner`). The `kind` column was added first with default `pipeline`, in both migration sets. Safe wrappers are rebound; customized ones keep `{ kind: pipeline }` and the dashboard offers "Run the command directly" with a preview. The job reports N of M and never deletes a pipeline row.
- **Decided by Stoney (2026-10-19):** a direct run skips cooldown and permission; three target kinds so single-action wrappers also go; a reply-text command sends in the bot voice and honors its TTS flag; one allowed-targets list on automation tokens, existing tokens migrated in place.
- **Decided by Arc, not overruled by Stoney:** a trigger with no human runs as the bot identity with the broadcaster role; built-ins are selectable targets; deleting or disabling a bound command is blocked with a blast-radius list.
- `AutomationTargetDto` stays a thin adapter over `BindingTarget` (`Kind` as a string; other surfaces use an integer; a string-enum converter everywhere would be a wire migration, not done). Scheduled tasks reach a direct target through `schedule_pipeline`; the Timer DTO carries `target`. No hotkey binding exists in the domain or application layer.

## pipeline-control-flow

Pipelines were linear with per-step conditions. This adds multi-case `switch`, loops, calling another pipeline and weighted random by making `PipelineStep` a tree, bounded so any combination terminates. Built (`PipelineEngine`, `PipelineStep.BlockKind` / `BlockConfigJson`).

### Decisions (binding)

| # | Decision |
|---|---|
| D1 | `PipelineStep` is a tree: `ParentStepId` is the edge, `BlockKind` (`if`, `switch`, `switch_case`, `loop`, `random_branch`, `random_case`) marks a block, null is a leaf action. The legacy `Branch` (`then` / `else`) is the slot a child takes under an `if` block; there is one nesting model. `Order` is order within the parent. `BlockConfigJson` holds block params. |
| D2 | `if` carries its condition in `BlockConfigJson`. `switch` evaluates a value against ordered `switch_case` children (match value + the §6.2 operators) plus an optional default; the first match runs, then control leaves. |
| D3 | `loop` modes: `foreach` (CSV or JSON array; binds `loop.item`, `loop.index`, `loop.count`), `repeat` (fixed count), `while` (condition re-evaluated). Capped by `MaxIterations`. `break` and `continue` act on the enclosing loop (no-op outside). |
| D4 | `run_pipeline`: `inline` (shares the bag, merged on return) or `detached` (own run, optional `Wait`). `PipelineEngine.MaxRecursionDepth` is 8; a self-calling pipeline fails `max_recursion_depth_exceeded` at run time. There is no static cycle detection and no save-time check of block child kinds or `run_pipeline` targets. |
| D5 | `random_branch`: `random_case` children carry a `Weight` (auto-normalized); one case runs, chosen with `Random.Shared` (injectable for tests). |
| D6 | Every run has `MaxTotalActions`, `MaxRecursionDepth`, `MaxIterations` (per loop) and `MaxRuntime` (tier-scaled, `PipelineExecutionLimits`). A breach aborts cleanly with outcome `AbortedBudget`, journaled with the cap that tripped. |
| D7 | Schema delta is `PipelineStep` columns only. New actions `run_pipeline`, `break`, `continue`. No new table, endpoint, domain event or role key (editing the tree is `pipelines:write`). Loop counters are in memory per run. `loop.*` is scoped to the enclosing loop; there is no `switch.value` seed. |

Behavior the tests must prove: a `switch` runs only the first matching case (default when none); `foreach` over 3 items runs 3 times with `loop.index` 0, 1, 2, and `break` / `continue` work; a never-false `while` hard-stops at `MaxIterations`; `repeat N` runs exactly N times; weights 1/1/2 pick case C about 50% over seeded runs; `inline` merges variables and `detached` does not; a self-calling pipeline saves and aborts at the depth cap; exceeding `MaxTotalActions` aborts mid-run and journals the cap.

## pipeline-tree-and-editor

**Status:** design spec, as-built status in the table at the end of §3.0. Extends `pipeline-control-flow` (D1-D7) and `commands-pipelines`. It adds condition trees, N triggers per pipeline, wait-for-event, sub-pipeline args and return, and the block-list editor.

### 0. Decisions (binding)

| # | Decision |
|---|---|
| E1 | N triggers per pipeline: child table `PipelineTrigger` (`command`, `event`, `timer`, `manual`, `webhook`). |
| E2 | Boolean condition tree: `PipelineStepCondition.ParentConditionId` + `GroupOp` (`and`/`or`) on groups, `Negate` on leaves. |
| E3 | `wait_for_event` suspends a run; state persists in `PipelineRunState` and survives restart. |
| E4 | `run_pipeline` gets named args (`Pipeline.ParameterNamesJson`) and a return value (`return_value` action, `{{call.result}}`). |
| E5 | `MaxRecursionDepth` default 8; static-cycle validation also walks suspended call graphs. |
| E6 | Loops get `{{loop.previous_item}}` and a tighter `MaxLoopRuntimeSeconds`; a breach aborts the run (`loop_runtime_exceeded`). |
| E7 | The primitive set closes the 22 old-bot gaps by composition. No bespoke block. |
| E8 | Editor is a nested block list (drag reorder, drag into and out of branches, condition-tree sub-editor, blast-radius panel). It is not a node graph. |
| E9 | Flat legacy pipelines upcast at read time (`IPipelineTreeCompatibilityService`) and become native tree rows on first save. |

### 1. Data model rules still to hold

- `try` (body = `then` slot, catch = `else` slot) and `detached_step` (one leaf action, fire-and-forget, its failures never fail the run) are block kinds. Both are built in the engine.
- Condition node is a leaf (`ConditionType` set) or a group (`GroupOp` set, 1..N children). `Negate` on a group gives `NOT (...)`. Evaluation is post-order. Tree depth over 6 is rejected as `condition_tree_too_deep` (unbuilt).
- `Pipeline.TriggerKind` stays as a denormalized list-view summary (`command` or `mixed`). `PipelineTrigger` rows are truth.
- A pipeline wrapped by a `Command` keeps its trigger on the `Command`. A bare multi-trigger pipeline uses `Kind=command` trigger rows. Both on one pipeline is rejected as `ambiguous_trigger_ownership` (unbuilt).
- A run that never suspends never gets a `PipelineRunState` row. `PipelineExecution` stays the append-only audit log, one terminal row per run.
- All three schema changes are additive. No column is removed or retyped.

### 2. Execution semantics still to hold

- Variable scopes: Run (`ActionContext.Variables`, shared by `inline` calls, fresh for `detached`), User (`ViewerDatum`), Channel (`NamedCounter`, `{{count.<name>}}`). There is deliberately no Global scope (tenant isolation).
- Suspend resolves `MatchOn` templates once, at suspend time, then releases the concurrency slot. Resume goes through the normal admission gate. The suspend row is written before any resume lookup, so there is no fast path.
- Stream-offline cancel marks suspended rows `cancelled` (built).
- `MaxTotalActions` and `MaxRuntime` persist across suspend and resume. Suspended time does not count against `MaxRuntime`. Only active execution time counts.
- A `detached` call never fills `{{call.result}}`. `{{call.result}}` is bound only for the step right after the `run_pipeline` step.
- `return_value` also stops the pipeline.

### 3.0 Build status (checked 2026-09-30)

Built: `PipelineTrigger` (`Domain/Commands/Entities/PipelineTrigger.cs`), condition tree and `EvaluateConditionTreeAsync`, `PipelineRunState` + `wait_for_event` (shape: `event_name` + `timeout_seconds`, no `MatchOn`; resume via `IPipelineEngine.ResumeSuspendedRunsForEventAsync`; timeout via `WaitForEventTimeoutSweepWorker`, the run continues with `event.timed_out=true`, no `OnTimeout` abort), `ParameterNamesJson`, `return_value`, `call.result`, `MaxRecursionDepth`=8, `loop.previous_item`, `MaxLoopRuntimeSeconds`, `try`, `detached_step` (the editor authors `try` only).

Unbuilt, owner decides build or cut:

| Primitive | Note |
|---|---|
| `ambiguous_trigger_ownership`, `condition_tree_too_deep`, `stale_client_tree_payload` | save-time validations |
| `PipelineRunResumeListener`, `PipelineRunTimeoutService` | replaced by the engine call and sweep worker above |
| `wait_until` | only `wait_until_raid_fires` exists |
| `wait` `SecondsExpr` and arithmetic duration | `wait` already templates `seconds`/`milliseconds` |
| `update_reward` (`RewardRef`, title, cost, prompt, `IsPaused`) | gap #9 |
| `record_add`/`record_list`/`record_update`/`record_remove`, `ViewerRecordList` | gap #8; per-user or channel list of records, unique `(BroadcasterId, ViewerUserId, ListKey)` |
| `list_find` | gap #19; `pick_from_list` is a different action |
| Template fns `{{json.*}}`, `{{expr:}}`, `{{random.from:}}`, `{{random.weighted:}}`, `{{str.*}}`, `{{commands.list:}}`, `{{commands.describe:}}` | gaps #5, #6, #4, #15, #20; fail-closed (empty) on bad input |
| `FailureCode` on `ActionResult`, `{{last.failurecode}}` | engine seeds `last.success/output/error` today |
| `DryRun` flag | `POST pipelines/{id}/test-run` exists (captures side effects of a saved pipeline) |
| `GET pipelines/{id}/usages` | built route is `GET pipelines/{id}/blast-radius` |
| `DELETE pipelines/runs/{runStateId}` | manual live-run kill |

Gap #18 (multiple named placeholders) is already satisfied by `set_variable` + `random_response`.

### 3.1 Specced primitives (unbuilt ones in §3.0)

- Record actions: `record_add` (returns the 0-based index), `record_list` (into a JSON-array variable, optional filter), `record_update` (merge fields at `Index`), `record_remove` (removes and compacts, so later indexes shift down). One list primitive covers Todo, Voice history, Lurk id-set, song-request history and the banned-song list.
- Typed failure: every provider action fills a declared `FailureCode` enum (for example `raid`: `AlreadyRaiding`, `TargetNotFound`, `SelfRaid`, `RateLimited`, `Unknown`). Authors branch on `{{last.failurecode}}`, never on `ErrorMessage` text. This binds every provider-action spec.
- Debounce latch: no new primitive. Recipe: `if {{count.<key>}} equals 0` then `set_counter <key> 1` then start the timed chain. The editor palette ships it as a documented recipe.
- All 26 old-bot behaviors compose from existing primitives, with no bespoke block. A behavior is authorable once its primitives from §3.0 are built.

### 4. The editor (nested block list)

Code: `dashboard/src/views/dashboard/pipelines/`. Which of §4.1-4.6 the Vue editor meets is not checked; this is the target.

- **Canvas:** a vertical indented list (an outline, not a node canvas). Indent = tree depth. A block step has a header row (kind + config summary), indented children and a collapsible footer cap. N triggers render as a chip strip above the tree, never as steps.
- **Add:** `+` at the end of any child list opens a palette grouped by category (flow, chat, data, moderation, music, provider). The new step opens its inspector in a right-side panel, not a modal.
- **Remove:** row overflow menu. Deleting a block deletes its subtree. The confirm names the descendant count.
- **Reorder:** drag the grip. Drop between siblings reorders. Drop on a block header moves the step in. Drop at the left indent guide moves it out one level. The drop highlight shows the resulting indent live. Undo makes it reversible. `switch_case` and `random_case` rows only reorder among siblings or delete.
- **Condition sub-editor:** inline expandable panel under the step inspector. Group rows have an `AND`/`OR` chip. Leaf rows show type and operands plus a `NOT` toggle. Grouping is two explicit commands (Group, Ungroup), not drag-to-nest, because depth is at most 6. A live plain-language summary shows above ("runs when: (A and B) or (C and not D)").
- **Depth readability:** per-block collapse (local UI state, a fresh load starts expanded), indent guides colored by depth modulo a small palette, an `N / cap` step counter against `MaxStepCount`/`MaxTotalActions`, and an inspector breadcrumb of the ancestor chain.
- **Keyboard:** up/down moves focus, left/right collapses or expands, `Enter` opens the inspector, `Delete` deletes (same confirm), `Ctrl+Up/Down` reorders among siblings only, `Tab`/`Shift+Tab` nests or un-nests, `Ctrl+D` duplicates with subtree, `Ctrl+Z`/`Ctrl+Shift+Z` undo and redo (every structural or field edit is one step, cleared on save), `Ctrl+F` searches steps and expands ancestors.
- **Consequence visibility:** each step row shows a generated plain-language line, never a bare enum. A save that changes a trigger, a referenced Run variable or a referenced `ListKey`/counter key calls validate plus the usages query (built as `GET pipelines/{id}/blast-radius`, see §3.0). The dialog names each dependent command, timer and event response, and flags suspended runs. Decision: a resumed run loads the current step tree, never a frozen snapshot. Disabled palette items show the reason and the upgrade path (`tier_limit_reached`). Validate runs on every structural edit (debounced) and flags errors inline. A "run once, dry" button executes against a synthetic context with every side-effecting action simulated through a `DryRun` flag on `ActionContext` (unbuilt; `test-run` exists, §3.0).

### 5. Failure and safety

- Default is fail-closed: unknown action or condition aborts, an action exception stops with `Status=failed`. Two opt-ins: a `try` block catches failures in its body and the run continues, and `PipelineStep.ContinueOnError` (`continue_on_error`, default false) lets a failed `ActionResult` carry on to the next step. `last.success`/`last.output`/`last.error` are seeded either way. An unhandled exception still aborts.
- A suspended run's position is visible through `PipelineExecution.StepsExecuted`/`StepsSkipped` and `PipelineRunState.SuspendedAtStepId`.
- Decision: no automatic retry and no `retry N` block. Retrying a side-effecting action risks duplicates. Bounded retry composes as `loop repeat N` over `try`/`catch` (owner/CTO, 2026-08-25).
- Decision: `MaxRecursionDepth` is 8, matching the other 8 ceilings in the spec family (2026-08-25).
- Decision: suspended wall-clock does not count against `MaxRuntime`. The budget measures work, not waiting (2026-08-25).

| Guard | Scope | Value |
|---|---|---|
| `MaxTotalActions` | whole run | tier-scaled |
| `MaxRecursionDepth` | inline call chain | 8 |
| `MaxIterations` | per loop | tier-scaled |
| `MaxRuntime` | whole run, active time only | tier-scaled |
| `MaxLoopRuntimeSeconds` | per loop | author-set, default inherit `MaxRuntime` |
| `ResumeDeadline` clamp | `wait_for_event` | 1s to 24h |
| Concurrency admission | per-channel active runs | existing; a suspended run holds no slot |
| `detached_step` isolation | one action | its exception never aborts the parent |

### 6. Migration and compatibility

- Flat pipelines upcast at read time and keep working with no backfill. `Pipeline.TriggerKind` plus the wrapping `Command` synthesize one in-memory `PipelineTrigger` (authoritative until first editor save). Flat `PipelineStepCondition` rows (`ParentConditionId=null`) read as an implicit root `and` group, identical to today's evaluation. Zero conditions still means always true. A legacy pipeline never gets `PipelineRunState` until an author adds `wait_for_event`.
- The 26 old-bot behaviors were hand-written C#, so no rows exist to migrate. They get freshly authored trees from the primitives above.
- Older clients: tree columns are nullable or additive, so an old client can read and can write flat pipelines. A `PUT` whose `PipelineGraphDto` omits existing tree structure is rejected as `stale_client_tree_payload` (unbuilt, §3.0), never silently downgraded (E9).

## custom-events

**Status:** `poll` and `socket` ingress are built (`server/src/NomNomzBot.Infrastructure/CustomEvents/`). **Unbuilt (S-CUSTOMDATA-PUSH):** the `CustomData` webhook adapter. No adapter resolves a source by `InboundWebhookEndpointId` and calls `IngestAsync`, so `SourceKind=push` is accepted by the API and receives nothing.

A streamer defines a named custom data source. Each datum becomes a normalized `custom.<name>` event. Heart rate (Pulsoid, HypeRate) is a preset, not a subsystem.

### Decisions (binding)

| # | Decision |
|---|---|
| D1 | One generic mechanism. Each event fires the `custom.<name>` `event` trigger (no new `TriggerKind`), exposes `{{custom.<name>.<field>}}`, `.raw` and `.at`, and updates the source's latest value for overlays. |
| D2 | Three ingress kinds (`SourceKind`): `push` (inbound webhook through a `CustomData` adapter on the `webhooks` pipeline, unbuilt), `poll` (interval HTTP fetch limited by the tenant `HttpEgressAllowlist`, one runner per source via `IRunOnceGuard`), `socket` (outbound WS or Socket.IO client, one connection per source). |
| D3 | Arbitrary payload. A JSON-path field map per source (`bpm <- $.data.heartRate`) extracts named fields. The bounded raw payload stays available. |
| D4 | The latest value lives in `ICacheService` key `customdata:{broadcasterId}:{name}`. Events are journaled by the event bus decorator. No event or snapshot table. The dispatcher seeds `custom.*` latest values into `InitialVariables` (one cache read), so a `!heartrate` command reads them and the resolver stays I/O-free. |
| D5 | Overlay feed: the first-party "Custom Data" widget binds a source name and rides `IOverlayClient`/`widget_event`. |
| D6 | Presets are auto-discovered `ICustomDataSourcePreset` descriptors. Pulsoid and HypeRate ship as `socket` presets. A new preset is a new descriptor, no engine edit. |
| D7 | `CustomDataReceivedEvent` carries `[Event("Custom.<name>", Public)]` and reaches the Automation API as `Custom.*`. |
| D8 | Safe and opt-in. Auth secrets are AEAD via `IFieldCipher`. Ingest is rate limited per source (tier-scaled). Sources are disabled until configured. |

### Model and surface

- Entity `CustomDataSource` (G.13, tenant-scoped, soft-delete, unique `(BroadcasterId, Name)`): name, `SourceKind`, `PresetKey`, `EndpointUrl`, `AuthSecretCipher`, `FieldMapJson`, `PollIntervalSeconds`, `InboundWebhookEndpointId` (push), `IsEnabled` (default false), and health fields (`LastReceivedAt`, `LastAttemptAt`, `LastError`, `ConsecutiveFailureCount`, `LastFieldErrorsJson`, `NextRetryAt`, `DisabledAt`/`DisabledReason` after auto-disable). Code: `Domain` entity plus `AppDbContext`.
- Service contracts: `ICustomDataSourceService` (CRUD, search, `TestAsync` from a sample payload, `ListPresetsAsync`, `TestFetchAsync` returning the body plus flattened `$.foo.bar` key paths, `GetDeleteBlastRadiusAsync` as a minimum count because template text and scripts cannot be read), `ICustomDataIngestService.IngestAsync` (the single ingest path: extract fields, publish `CustomDataReceivedEvent`, update the cache), `CustomEventTriggerSource` (dispatches bound pipelines with the event fields as variables).
- REST: `CustomDataSourcesController`, `api/v{version}/custom-data-sources`: list, `search`, get, create, update, delete, `blast-radius`, `test`, `test-fetch`, `presets`. Read routes need `customdata:read` (Moderator 10). Write routes need `customdata:write` (Editor 30).
- No new pipeline actions. Responses use existing actions.
- Tests to hold: ingest extracts mapped fields, publishes one event, updates the cache, stamps `LastReceivedAt`; a non-triggered pipeline reads the cached latest; poll rejects a non-allowlisted FQDN at save; a disabled source starts no runner; rate-limit denial drops the datum; presets resolve to a `socket` template; the Automation API gets `Custom.<name>` with the PII-safe projection.

## automation-api

**Status:** the descriptor-based registry ships. `IAutomationEventRegistry` is fed by hand-written `IAutomationEventDescriptor` implementations in `server/src/NomNomzBot.Infrastructure/AutomationApi/Events/`; only events with a descriptor are on the stream. The expose-all, attribute-driven stream in D6 (`[Event]`/`[NotExposed]`/`[Pii]` over the unified event catalog) is the target, slice S-AUTOMATION-EXPOSE-ALL. The data-plane REST in §3 is built.

A documented plain WebSocket + REST API, authed by per-channel scoped tokens, drives pipelines and streams events to any tool (Stream Deck, Touch Portal, Companion, scripts). The SignalR hubs stay internal.

### Decisions (binding)

| # | Decision |
|---|---|
| D1 | Plain WebSocket + REST, not SignalR, so third-party tools are language-agnostic. Message shape: `op`/`id` request, correlated `response`, pushed `event` (Streamer.bot shape, so existing clients port). |
| D2 | Per-channel scoped tokens (channel credential, not an IAM principal). Opaque secret stored hashed (`TokenHash`), shown once, identified later by `TokenPrefix`. Scopes `invoke`, `read`, `events`, `chat` (default-deny) plus an optional `AllowedPipelineIds` allowlist. Auth is always required, even on localhost self-host. |
| D3 | Auth by `Authorization: Bearer` header, or for browsers a first `{ "op":"authenticate", "token":"..." }` message within `authTimeoutSeconds`, else the socket closes. Never a query parameter. |
| D4 | Two planes. Management (token CRUD) under `api/v1/channels/{channelId}/automation/*`, JWT plus Gate-2 `automation:tokens:read` (Editor 30) and `automation:tokens:write` (Broadcaster 40, `Critical`). Data plane under `/automation/v1/*` and WS `/automation/v1/stream`, authed by `IAutomationTokenAuthenticator` through `ApiTokenAuthenticationHandler`. |
| D5 | Invocation is `TriggerKind=manual` through `IPipelineEngine.ExecuteAsync` with a synthetic automation actor (`TriggeredByDisplayName` = token name, `{{trigger.source}}` = `automation`). `Accepted=true` once enqueued. |
| D6 | Target: every `IEventBus` event is exposed under its catalog wire name, with an attribute-generated projection (`[NotExposed]` never leaves the server, `[Pii]` only for Broadcaster+ tiers). `Visibility=Internal` events (token created and revoked) are never sent. Cluster-wide because the bus is. |
| D7 | Same routes, protocol and auth on every profile. Only bind and exposure (`ExposureModel`) differ. |
| D8 | Per-token `IRateLimiter` bucket (tier-scaled, `429` with `Retry-After`). Token create, rotate and revoke are journaled. |
| D9 | Schema delta P.17 `AutomationApiToken` (tenant-scoped, soft-delete, unique `(BroadcasterId, Name)`). WS sessions are in-memory per node, no table. `webhooks` is passive adapters. This is active command, query and subscribe. |

### Surface

- Code: `AutomationApiTokenService`, `AutomationTokenAuthenticator`, `AutomationCommandService`, `AutomationPairingService`, `Stream/`, `StreamDeckActions.cs` under `server/src/NomNomzBot.Infrastructure/AutomationApi/`.
- Data-plane REST (`/automation/v1`, `StatusResponseDto` envelope): `info`, `pipelines`, `commands`, `invoke` (`invoke`), `chat` (`chat`), `music/now-playing|devices|playlists`, `obs/scenes|inputs|scene-items|scene-transitions|source-filters|state` (all `read`), anonymous pairing (`pair`, `pair/device/init`, `pair/device/poll`; the approve step is JWT-authed), `refresh`, and `stream` (WebSocket, scope `events`).
- WebSocket frames: `hello` on connect, then `authenticate`, `subscribe` (names or wildcards like `Custom.*`, `*`), `invoke`, `sendChat`. Replies are `response` frames with `status` and an `error.code` such as `scope_denied`. Pushed frames are `event` with `type`, `broadcasterId`, `occurredAt`, `data`. Unauthenticated sockets accept only `authenticate`. Each op enforces its scope. The server sends only the token's own `BroadcasterId` events.
- Management REST: `GET|POST /tokens`, `POST /tokens/{id}/rotate`, `DELETE /tokens/{id}`, `GET /events/catalog`.
- Tests to hold: the secret appears once and only the hash persists; expired, revoked or soft-deleted tokens are rejected; a token without `invoke` or outside its allowlist enqueues nothing; a token without `chat` sends nothing; the bridge delivers an event only to sessions that subscribed and hold `events`, with the PII-safe projection; rate-limit denial has no side effect; rotate and revoke emit audit events and kill the old secret.

## template-helpers-catalog

Scope: 1000+ useful, organized template helper forms in 18 groups (owner words in `owner-words.md`, 2026-10-26). The per-row catalog (as-built keys, `date`, `text`, `num`/`math`, logic, stream, viewer, counters, music, live events, ads, activity, emotes, chat, platform, args, bot, fun, lookup; 1069 rows in the original) is cut here. The built registry is the source of truth: `server/src/NomNomzBot.Application/Abstractions/Templating/` and `server/src/NomNomzBot.Infrastructure/Platform/Templating/Helpers/<Namespace>/`. List it live with `GET api/v1/templates/helpers?context=`.

### Built shape (checked 2026-12-13)

- One provider per namespace (`ITemplateHelperProvider`), a parser in `Platform/Templating/Parsing/`, an aggregate registry (`TemplateHelperRegistryAggregate.cs`), reflection DI (`TemplateHelperServiceCollectionExtensions.cs`) and the resolver (`TemplateResolver.cs`). Each entry declares its keys, aliases, typed arguments, contexts, data source, freshness (`Pure`, `Seed`, `Memory`, `Cached(ttl)`, `Live`), scope, a fixed sample and a description key. Each render parses once, plans fetches by data source, and renders a failed source as its fallback text.
- i18n: each provider owns `strings_template_<namespace>.xml` in `values` and `values-nl`, key `template_helper_<namespace>_<key>`.
- Tests render every entry's `Sample` against one fixed fixture, check that aliases match their canonical key, that no two providers claim a key, and that every entry has English and Dutch text.

### Naming rules

1. `{namespace.key}` reads a value. `{namespace.key:args}` calls a helper. A namespace may own one root form (`{if:...}`, `{math:...}`, `{date:...}`).
2. Namespaces are lowercase, one word. Keys are `camelCase` after the first dot. Lookup is case-insensitive. A capital first letter on a text-valued key capitalizes the value.
3. `user.*` is the person who triggered the template. `target.*` is the first `@mention`. `viewer.*` is a stats view of `user`.
4. Decision: renamed keys are migrated, not aliased. `RewriteRetiredTemplateKeys` rewrites saved templates once and the registry holds canonical keys only (Stoney, 2026-10-27, `owner-words.md`). The same applies to `{include.command:...}`, rewritten to `{include.cmd:...}` by `RewriteIncludeCommandKey` in both migration sets.
5. Booleans are never printed. They are values for `if`, `switch` and conditions. The as-built `stream.isLive`, `target.known` and `tts.audioconnected` keep printing `true` or `false`.

### Argument syntax

| Rule | Form |
|---|---|
| Arguments | the first `:` after the key starts them; `\|` at brace depth 0 separates them |
| Nesting | any `{...}` inside an argument is a full placeholder, resolved inside out. Depth 8, output 4 KB, a cycle stops with the token as written |
| Lazy branches | `if`, `switch`, `default`, `chance` resolve only the branch they pick |
| Optional / named | `[...]` marks optional; `name=value` for helpers with more than 2 optional arguments |
| Escape | `\|` `\:` `\{` `\}` `\\` print the character; in any argument `\s` prints a space and `\n` a new line |
| Whitespace | Spaces are kept exactly as written and never trimmed. A helper that prints its argument prints the spaces. A helper that reads its argument (number, count, mode, name, key, condition) ignores them. `{text.repeat:3\|ha }` is `ha ha ha `; `{text.repeat: 3 \|ha}` is `hahaha` (Stoney, 2026-10-30, `owner-words.md`) |
| Unknown or invalid | renders the token as written and logs one warning |

Decision D1: `{{key}}` output stays as built (`{{user}}` renders `{ViewerOne}`), and `\{` is the literal-brace escape (Arc, 2026-10-27, Stoney can overrule). Decision D2: `num.currency` always takes an explicit currency code. Decision: `stream.game.short` and `text.lines.wrap` keep what the lanes built (`" / "` joiner for wrap).

### Cut table (forms not built)

| Form | Reason | Where the need is met |
|---|---|---|
| `stream.marker`, `setgame`/`settitle`, `redeem` | an action, not a read; templates stay side-effect free | pipeline actions (`CreateStreamMarker`, `SetStreamGame`, `SetStreamTitle`, reward actions) |
| `user.shoutoutLine`, `ad.warning` | ready-made sentences belong to the builtin or event response text | the shoutout builtin; `{ad.nextIn}` with `{if:...}` |
| `tts.voice` | bot-speaks-in-one-voice: no helper picks a voice (Voice below) | the TTS action |
| `link.short:<url>`, `stockprice`, `lastfm`, game lookups (LoL, TFT, PUBG, Valorant, Steam) | needs an outside account or key per streamer, or is off the Twitch scope | `custom.<source>.<field>`, `{music.*}` |
| `fun.size` | bully-data risk | none |
| `host.*` | Twitch removed hosting; not checked against live Helix docs, so confirm before adding a row | raid rows (`event.viewers`) |
| `eval` / inline JavaScript | code in a template is a security surface | the scripts SDK sandbox |
| `ai`, TikTok/YouTube latest video, DJ Khaled/Rainwave | not an approved source, no client, no maintained source | none |
| `urlfetch` / `customapi` as a free URL | request-forgery risk | `custom.<source>.<field>` (streamer registers the URL once) |

### Outside lookups

Sources (Open-Meteo geocoding and forecast, Frankfurter, Free Dictionary, icanhazdadjoke, uselessfacts, MyMemory, Twitch Helix through the bot's own client) sit behind one interface each in `Helpers/Lookups/`. Code: `LookupTemplateHelpers.cs`. Rules:

1. A lookup never blocks chat longer than its timeout (2 s, MyMemory 3 s). It renders a channel-language fallback string (`template_helper_lookup_<x>_failed`).
2. Tests stub the `HttpMessageHandler`. No test calls a live service.
3. Clients send `User-Agent: NomNomzBot/<version>`. Cache with `HybridCache` keyed by source and query (weather 10 min, currency 6 h, dictionary 7 d, translate 1 d, Twitch 60 s). Limits are enforced per process, not per channel.
4. Open (not checked): limits for Free Dictionary, icanhazdadjoke and uselessfacts are not stated by their pages. Re-check before relying on them.

Decision D3: weather uses Open-Meteo behind `IWeatherClient`. It is on for self-host and renders the fallback string in `saas` mode, because Open-Meteo's free tier is non-commercial only (Arc, 2026-10-27, Stoney can overrule). `saas` mode is RESTRICTED: you may not earn money with NomNomzBot, and that right is reserved to NoMercy Labs. Running it for yourself, your friends and your community is always free. Open: the Open-Meteo commercial plan cost and terms are not checked.

### SDK and surfaces

Rule: one parameterized read, not many endpoints. The helpers add no REST route and no SDK method per helper.

- Target: SDK `NomNomz.template.render(template, values?)` with `NnzTemplateKey` and `NnzTemplateValues` written from the registry (the `StreamMetricTypeScript` pattern), and `POST api/v1/templates/render` with `{ template, context?, values? }` returning `{ text }` under the channel's own scope and limits. Today the SDK has `format(template, values)` only (`SdkRuntimeSurface.cs`) and `TemplatesController` lists helpers only. Not rechecked after the 2026-10-26 read; confirm before building.
- Every surface that renders a user template goes through the one resolver: command reply, builtin reply, event response, timer, pipeline actions, Discord notification, webhook body, preview (`TemplateSampleRenderer`), save-time check (`TemplateHelperValidator`), scripts SDK, overlay SDK. Target parity test: registry keys equal the `NnzTemplateKey` union, and no surface calls anything but the one resolver.

#### Viewer text (a viewer's own words)

A viewer's text (a TTS or text reward input, a command's `{args}`) renders through `TemplateResolver.ResolveViewerAsync`, never the full resolver. The channel enables it with `ViewerTemplateCapabilities.FeatureKey` and the viewer needs the permission action. Text with no `{` before a `}` skips every check.

- Open to viewers: seeds `user`, `user.name`, `user.id`, plus every helper marked `TemplateHelperContexts.StandardAndViewer` (writes nothing, reads nothing private, bounded cost). Channel and stream fields, `user.*`, `text.*`, logic (`if`, `switch`, `chance`, `coalesce`, `default`, `literal`, `chars.*`, `pick*`, `random.number/decimal/percent/bool/letter/color`), numbers and `fun.*`. Live list: `GET api/v1/templates/helpers?context=Viewer`.
- Closed: `if.<path>.matches` (viewer regex costs up to the 250 ms timeout), `fun.8ball` (reads a private list), `random.quote`, `random.chatter*`, `include`, `set`, `count`, `custom`, `viewer.data` (write state or read private data). A closed helper, even inside an open `if` branch, prints as written. Viewer `pick` keeps no no-repeat memory.
- Limits (`ViewerTemplateLimits.WithOutputCap`, `IViewerTemplateResolver.cs`): nesting depth 3 (refused `too_deep`); copies, pad width, dice, emoji, countdown start and meter width capped at 20; output length is the channel TTS cap for TTS, else 500 characters (refused `too_long`).
- A refused text (`too_deep`, `too_long`, `no_permission`) is used exactly as typed. The bot logs "Viewer template text left literal" and, when the reward audits, publishes `ViewerTemplateRefusedEvent` with the reason and input length.

### Voice

Helpers render text only. Whatever speaks it keeps the channel's one bot voice. A viewer's own voice is used only when the spoken text is that viewer's own words, and the TTS action decides that, never a helper. No helper takes a voice argument or picks a voice from a requester id. `tts.*` rows are read-only state such as `tts.audioConnected`.

### Parked helper decisions (Stoney, 2026-10-27, answers in `owner-words.md`)

- Decision: `{user.activity.level}` and `{target.activity.level}` give `new`, `casual`, `regular` or `veteran` from the viewer's real message count. Each channel sets the steps (`ViewerCasualFrom` default 10, `ViewerRegularFrom` 100, `ViewerVeteranFrom` 500). `{activity.mpm}` stays; the chat messages-per-minute level was dropped.
- Decision: keep `{include.builtin:<key>}` and `chat.message.noCommand`. `{command.*}` keeps the running-command info and `{include.cmd:name}` includes another command.
- Parked: X Live helpers. No `platform.*` X Live rows and no code reads X Live. They land in the same slice that makes X Live a platform connection (SHORTCOMINGS-EXECUTION-PLAN S031).

## 2026-06-16-custom-command-execution

Status: directionally decided. Authoring language: TypeScript (decided 2026-06-16).

### Decisions

1. Capability ladder. T1 template commands (string templates, about 80% of commands). T2 visual pipeline (typed action blocks, conditions, branches). T3 a sandboxed `RunCode` block inside a T2 pipeline, not a separate authoring surface.
2. One `IScriptExecutor`, runtime split by mode. SaaS: JS in WASM via Wasmtime (memory-safe, deny-by-default, WIT host API as the capability allowlist, tokens injected host-side). Self-host: Jint (optimize DX and resource safety, not isolation). TypeScript or JavaScript, not C#: untrusted C# cannot be sandboxed on .NET 10, and it keeps the No-Roslyn rule.
3. Extend the pipeline engine. `CommandActionRegistry` is the node registry. About 18 blocks cover 80%, `RunCode` and `HttpRequest` the tail. Linear with branches, not a free-form DAG.
4. Trust boundary is a capability broker. User logic names an intent bound to a resource owner it already controls, never a credential, URL or tenant. Target: a save-time schema validator and an architecture test forbidding tenant, credential or url parameters on any `ICommandAction`. `SongRequestAction` is the correct pattern.
5. One `IIntegrationTokenVault`, two implementations by mode. SaaS: envelope encryption (per-tenant DEK in AES-256-GCM wrapped by a KMS/HSM KEK, AAD = tenant+provider+keyVersion, crypto-shred for erasure). Self-host: local AEAD key (AES-256-GCM + HKDF).
6. DX: one typed `bot` facade, editor types generated from the engine's own source, validate on save, per-unit cache swap keyed by tenant+version for hot reload.

### Red-team findings still open

Resolved findings (tenant IDOR, tenant query filter app-level half, `AesGcmFieldCipher`, fail-closed engine, egress guard, GDPR erasure) are cut as proven in code (`TenantResolutionMiddleware`, `ModelBuilderExtensions`, `AesGcmFieldCipher`, `PipelineEngine`, `Sandbox/EgressAddressGuard`, `ErasureService`).

- Postgres RLS (second half of the tenant filter): `SET app.tenant_id` per connection plus RLS policies are not built. Tracked under the RLS owner question.
- WIT host-import contract: no fuzz release gate exists for host imports.
- Aggregate DoS controls: per-execution host-call budget, fuel and epoch interruption exist (`JintScriptExecutor`, `WasmtimeScriptExecutor`). Global concurrency and admission control, per-tenant rate limits on side-effecting imports and a cumulative `Wait` cap need a re-check.
- Interim OS-confined worker plus Jint: rejected as a multi-tenant boundary unless it is one confined process per tenant per execution.


