# Interface Specification — `broadcaster-liveops` subsystem

**Scope:** the **write side** of the broadcaster's live-ops controls: Polls, Predictions, Raids, Ads/Commercials, Stream Schedule, Stream Markers, Clips. The read-side ingest (`PollBeganEvent`, `PollEndedEvent`, `PredictionBeganEvent`/`LockedEvent`/`EndedEvent`, `RaidEvent`) is owned by `twitch-eventsub.md` §2.

**As built:** ONE controller, `LiveOpsController`, calls the Helix category sub-clients (`ITwitchPollsApi`, `ITwitchPredictionsApi`, `ITwitchRaidsApi`, `ITwitchAdsApi`, `ITwitchClipsApi`, `ITwitchScheduleApi`, `ITwitchStreamsApi`) **directly**. Helix is the only store.

**Decided: no service layer, no local mirror.** There is no `IPollService` … `IClipService`, no `ActivePolls`/`ActivePredictions` tables, no `ILiveOpsReconciler`, no write-side `*ManagedEvent` domain events and no `Application/Contracts/LiveOps` folder (git grep IPollService, ActivePolls, start_poll, start_commercial, create_marker in `server/src`: no hits). A poll or prediction started in the Twitch UI is visible the same as one started here. Errors are Twitch's, returned through `TwitchResultResponse`. A live-ops write is recorded only by Helix and by the request log. Scopes are progressive and checked at the Helix sub-client layer (decision 3).

**Conventions:** namespace `NomNomzBot.*`; `Result<T>`; responses `StatusResponseDto<T>`; Helix calls go through the `twitch-helix.md` sub-clients, never raw requests.

---

## 1. Controller endpoints

**One controller:** `LiveOpsController` in `NomNomzBot.Api/Controllers/V1/`, `[ApiVersion("1.0")]`, `[Route("api/v{version:apiVersion}/channels/{channelId}/live-ops")]`, `[Authorize]`, `[Tags("LiveOps")]`, inherits `BaseController`. Each action parses `{channelId}` with `Guid.TryParse` (an unparsable id is a `400` `Invalid channel id.`) and passes it to the Helix sub-client as the broadcaster id. Success returns `StatusResponseDto<T>` (creates return `201`); a Helix failure returns through `TwitchResultResponse` with the Twitch error.

**Role gate.** All routes are **management plane**. **Gate-1** = `[Authorize]` + tenant resolution (pure entry). **Gate-2** = `[RequireAction("<key>")]` → `IActionAuthorizationService.AuthorizeActionAsync(userId, broadcasterId, actionKey)` enforces the per-route floor (403 `FORBIDDEN` below it). Keys are `live-ops:<resource>:<verb>`. Effective level = `MAX(community standing, management role, active permit grant)`.

### 1.1 Route table

Routes are relative to `/api/v1/channels/{channelId}/live-ops`. Request bodies are the nested `record`s on the controller.

| Verb | Route | Request | Response | Floor · Gate-2 action key |
|---|---|---|---|---|
| GET | `/polls` | — | `StatusResponseDto<IReadOnlyList<TwitchPoll>>` (first page, 10) | Moderator · `live-ops:polls:read` |
| POST | `/polls` | `CreatePollDto(Title, Choices, DurationSeconds, ChannelPointsVotingEnabled = false, ChannelPointsPerVote = 0)` | `StatusResponseDto<TwitchPoll>` (201) | Moderator · `live-ops:polls:write` |
| PATCH | `/polls/{pollId}/end` | `EndPollDto(Status)` — `TERMINATED` (end, stay visible) \| `ARCHIVED` (end, hide) | `StatusResponseDto<TwitchPoll>` | Moderator · `live-ops:polls:write` |
| GET | `/predictions` | — | `StatusResponseDto<IReadOnlyList<TwitchPrediction>>` (first page, 10) | Moderator · `live-ops:predictions:read` |
| POST | `/predictions` | `CreatePredictionDto(Title, Outcomes, PredictionWindowSeconds)` (`Outcomes` = list of titles) | `StatusResponseDto<TwitchPrediction>` (201) | Editor · `live-ops:predictions:write` |
| PATCH | `/predictions/{predictionId}/end` | `EndPredictionDto(Status, WinningOutcomeId?)` — `LOCKED` \| `RESOLVED` (needs `WinningOutcomeId`) \| `CANCELED` | `StatusResponseDto<TwitchPrediction>` | Editor · `live-ops:predictions:write` |
| POST | `/raids` | `StartRaidDto(TargetTwitchBroadcasterId)` (numeric id; a login is resolved only by the `start_raid` pipeline action, §2) | `StatusResponseDto<TwitchRaid>` (201) | Editor · `live-ops:raids:write` |
| DELETE | `/raids` | — | 204 | Editor · `live-ops:raids:write` |
| GET | `/raids/scoring-rules` | — | `StatusResponseDto<RaidScoringRules>` (this channel's own rules; `Neutral` when none were saved) | Moderator · `live-ops:raids:read` |
| PUT | `/raids/scoring-rules` | `RaidScoringRules` (the full set; a rule that breaks a limit is refused with `VALIDATION_FAILED` and nothing is stored) | `StatusResponseDto<RaidScoringRules>` | Editor · `live-ops:raids:write` |
| GET | `/ads/schedule` | — | `StatusResponseDto<TwitchAdSchedule>` | Moderator · `live-ops:ads:read` |
| POST | `/ads/commercial` | `StartCommercialDto(LengthSeconds)` (30/60/90/120/150/180) | `StatusResponseDto<TwitchCommercial>` | Editor · `live-ops:ads:write` |
| POST | `/ads/snooze` | — | `StatusResponseDto<TwitchAdSnooze>` | Editor · `live-ops:ads:write` |
| POST | `/clips` | — (created without delay) | `StatusResponseDto<TwitchClipStub>` (201) | Moderator · `live-ops:clips:write` |
| GET | `/schedule` | `?after=&pageSize=` (default page 100) | `StatusResponseDto<TwitchSchedule>` | Moderator · `live-ops:schedule:read` |
| GET | `/schedule/icalendar` | — | `text/calendar` (RFC 5545 snapshot) | Moderator · `live-ops:schedule:read` |
| GET | `/schedule/icalendar/subscribe` | `?token=` | `text/calendar` (public webcal feed) | **Anonymous** — authorized by the channel's `OverlayToken` query param, which must belong to the channel in the route |
| POST | `/schedule/segment` | `CreateScheduleSegmentRequest` | `StatusResponseDto<TwitchSchedule>` | Editor · `live-ops:schedule:write` |
| PATCH | `/schedule/segment/{segmentId}` | `UpdateScheduleSegmentRequest` | `StatusResponseDto<TwitchSchedule>` | Editor · `live-ops:schedule:write` |
| DELETE | `/schedule/segment/{segmentId}` | — | `StatusResponseDto<bool>` | Editor · `live-ops:schedule:write` |
| PUT | `/schedule/settings` | `UpdateScheduleSettingsDto(IsVacationEnabled?, VacationStartTime?, VacationEndTime?, Timezone?)` — the vacation toggle + window | `StatusResponseDto<bool>` | Editor · `live-ops:schedule:write` |
| POST | `/markers` | `CreateMarkerDto(Description?)` | `StatusResponseDto<TwitchStreamMarker>` (201) | Moderator · `live-ops:marker:create` |

> **False-friend disambiguation (load-bearing).** The key **`stream:schedule:write`** (Editor(30)/Low) gates the **internal metadata queue** of `stream-admin.md` (`ScheduledStreamChanges`, deferred title/game/tags edits). It is unrelated to Twitch's `/schedule` broadcast calendar, which uses the distinct key **`live-ops:schedule:write`**. Never merge them: a channel that delegates metadata deferral must not delegate calendar publishing.

### 1.2 `ActionDefinitions` seed (`ActionDefinitionSeeder`, mirrored in `roles-permissions.md` §7.1)

`Plane = management`, seeded idempotently on the `ActionKey` unique index; `DefaultLevel = FloorLevel`; all are `Low` tier and grantable. A broadcaster may raise a floor via `ChannelActionOverride`, never lower it below the seeded `FloorLevel`.

| Action key | Floor | Used by |
|---|---|---|
| `live-ops:polls:read` | Moderator | `GET /polls` |
| `live-ops:polls:write` | Moderator (owner policy: moderators may run polls by default) | `POST /polls`, `PATCH /polls/{pollId}/end` |
| `live-ops:predictions:read` | Moderator | `GET /predictions` |
| `live-ops:predictions:write` | Editor | `POST /predictions`, `PATCH /predictions/{predictionId}/end` |
| `live-ops:raids:read` | Moderator | `GET /raids/scoring-rules` |
| `live-ops:raids:write` | Editor | `POST /raids`, `DELETE /raids`, `PUT /raids/scoring-rules` |
| `live-ops:ads:read` | Moderator | `GET /ads/schedule` |
| `live-ops:ads:write` | Editor | `POST /ads/commercial`, `POST /ads/snooze` |
| `live-ops:schedule:read` | Moderator | `GET /schedule`, `GET /schedule/icalendar` |
| `live-ops:schedule:write` | Editor | segment create/update/delete, `PUT /schedule/settings` |
| `live-ops:marker:create` | Moderator | `POST /markers` |
| `live-ops:clips:write` | Moderator | `POST /clips` |

The dashboard live-events hub maps its `liveops` event class to the read key `live-ops:polls:read` (`DashboardEventClasses`).

---

## 2. Pipeline actions

**Built: one action, `start_raid`.** `StartRaidAction` lives in `NomNomzBot.Infrastructure/Stream/PipelineActions/StartRaidAction.cs`. It implements `ICommandAction` (`NomNomzBot.Application/Abstractions/Pipeline/ICommandAction.cs`: `ActionType`, `Category`, `Description`, `Fields`, `ResolvesOwnTemplates`, `ExecuteAsync(PipelineExecutionContext, ActionDefinition)`). Actions are auto-registered by the `AddImplementationsOf<ICommandAction>` scan. Event triggers run with broadcaster authority, so the Gate-2 floor passes.

| Action class | `ActionType` | Parameters (`Fields`) | Behavior |
|---|---|---|---|
| `StartRaidAction` | `start_raid` | `target` (required, `TwitchUser` picker — a login **or numeric user id**; a leading `@` is tolerated; a `{variable}` reference such as `{args.1}` is resolved from `ctx.Variables`), `delay_seconds` (0-90, wait AFTER the raid has fired), `raid_window_seconds` (30-300, the tunable Twitch server-side auto-fire window; default 116) | Resolves a login to an id via `ITwitchUsersApi.GetUsersByLoginsAsync`; best-effort live check on the target (a **confirmed-offline** target fails the step, a failed check never blocks); calls `ITwitchRaidsApi.StartRaidAsync(ctx.BroadcasterId, targetId)` immediately. Twitch `409 Conflict` (a raid already in flight) is **tolerated as success**. Missing `channel:manage:raids` scope → a re-grant failure message. On success publishes `RaidSentEvent` and records `raid.fires_at_utc_ticks` in `ctx.Variables` for the companion `wait_until_raid_fires` action, then honors `delay_seconds`. |

`wait_until_raid_fires` (`WaitUntilRaidFiresAction`) is the companion step that waits out the remainder of the raid window.

Poll, prediction, commercial and marker creation have no pipeline action (dashboard/API only). Prediction resolve, schedule CRUD, ad snooze and clip create are human-decision or out-of-band operations, not automation primitives.

Security: live-ops actions are broadcast-effecting. The engine's tainted-variable rule (`commands-pipelines.md` §4.4) applies: an attacker-authored token feeding a raid target is fail-closed before `ExecuteAsync` runs.

---

## 3. Dependencies

`LiveOpsController` constructor-injects the Helix sub-clients (registered by the Twitch integration) and `IChannelService`. There is no live-ops-specific DI registration.

### 3.1 Helix sub-client methods consumed

There is no `ITwitchLiveOpsApi`; the calls are split across the category sub-clients (`twitch-helix.md` §3.4a).

| Method (sub-client) | Helix endpoint | Scope |
|---|---|---|
| `Polls.CreatePollAsync` | `POST /polls` | `channel:manage:polls` |
| `Polls.EndPollAsync` | `PATCH /polls` | `channel:manage:polls` |
| `Predictions.CreatePredictionAsync` | `POST /predictions` | `channel:manage:predictions` |
| `Predictions.EndPredictionAsync` (lock/resolve/cancel) | `PATCH /predictions` | `channel:manage:predictions` |
| `Raids.StartRaidAsync` | `POST /raids` | `channel:manage:raids` |
| `Raids.CancelRaidAsync` | `DELETE /raids` | `channel:manage:raids` |
| `Ads.StartCommercialAsync` | `POST /channels/commercial` | `channel:edit:commercial` |
| `Ads.SnoozeNextAdAsync` | `POST /channels/ads/schedule/snooze` | `channel:manage:ads` |
| `Ads.GetAdScheduleAsync` | `GET /channels/ads` | `channel:read:ads` |
| `Polls.GetPollsAsync` / `Predictions.GetPredictionsAsync` | `GET /polls` / `GET /predictions` | `channel:read:polls` / `channel:read:predictions` |
| `Schedule.GetScheduleAsync` | `GET /schedule` | (read) |
| `Schedule.GetICalendarAsync` | `GET /schedule/icalendar` | (read; served as text/calendar) |
| `Schedule.CreateSegmentAsync` | `POST /schedule/segment` | `channel:manage:schedule` |
| `Schedule.UpdateSegmentAsync` | `PATCH /schedule/segment` | `channel:manage:schedule` |
| `Schedule.DeleteSegmentAsync` | `DELETE /schedule/segment` | `channel:manage:schedule` |
| `Schedule.UpdateScheduleSettingsAsync` (vacation) | `PATCH /schedule/settings` | `channel:manage:schedule` |
| `Streams.CreateStreamMarkerAsync` | `POST /streams/markers` | `channel:manage:broadcast` |
| `Clips.CreateClipAsync` | `POST /clips` | `clips:edit` |

Request/response records are the hand-written per-category records in `NomNomzBot.Application/Contracts/Twitch/Dtos/` (`twitch-helix.md` §4, no codegen).

---

## 4. Decisions

1. **Stream schedule is Helix read-through, no local table.** The broadcast calendar lives on Twitch; the bot is a thin CRUD proxy. A local cache would add a second source of truth with no benefit.
2. **Floors come from the seed (`ActionDefinitionSeeder`), spelled `live-ops:*`.** Reads and the capture/run-the-poll actions (`marker:create`, `clips:write`, `polls:write` by owner policy) floor at Moderator. `predictions:write`, `raids:write`, `ads:write`, `schedule:write` floor at Editor.
3. **All Twitch scopes are progressive.** None is requested at login; each is requested the first time its feature is used. The Helix sub-client's scope pre-check raises `TwitchHelixReauthRequiredEvent` and returns `TwitchErrorCodes.MissingScope`; the controller surfaces it via `TwitchResultResponse`, and `start_raid` maps it to a re-grant message.
