# Command / event / timer reliability audit — open findings

Scope: reply mentions, `IsEnabled` round-trip, command/event/timer input and output, config write-path validation, webhooks, moderation, TTS, sandbox, economy. Open findings only (re-checked in code 2026-12-13); fixed ones (`85e7e3ee`, `de582e91`, `f707dce4`) are deleted. Order = fix order.

Runtime findings from the usability audit that belong here: its §B7 (EventSub reconnect, revoked events, no-backoff workers, SQLite WAL, OAuth refresh lock, SignalR backplane), §B4 and §A1.

| # | Sev | Where | Problem | Fix |
|---|---|---|---|---|
| F5 | MED-HIGH | `Commands/Jobs/TimerService.cs:216-218` (`if (!fired) return;` before `LastFiredAt = now`), `FireMessageAsync` returns false at `:~300` | A failed send or blank text never stamps `LastFiredAt`: the timer retries on every 30 s tick, with no operator signal | Stamp `LastFiredAt` whatever the outcome (keep the round-robin advance tied to a real send). Auto-pause (`IsEnabled=false` + dashboard notice) after N consecutive failures |
| F15 | MED | `Tts/TtsDispatchService.cs:86` (`RequestSpeakAsync`; only `_preparationGate` at `:62`) | No per-channel cap on pending TTS requests; a spammed redemption floods the overlay and paid providers | Bound concurrent/pending requests per channel |
| F2 | HIGH | `Commands/TimerManagementService.cs:205,297-298` | `IntervalMinutes` copied through with no floor, ceiling or negative check (no min-interval anywhere in the server) | Tier-scaled minimum in Create and Update (`limits-safety-baseline-then-tier`) |
| F8 | MED | `TimerManagementService` toggle/update; `TimerService.cs:235` | Re-enabling an old timer fires on the next tick because `LastFiredAt` is untouched | Stamp `LastFiredAt = now` on false to true |
| F6 | MED | `Platform/Templating/TemplateResolver.cs:27` (unknown key renders as written) | A variable valid only in another trigger context, or a surface with no save check, leaks raw `{{var}}` into chat; missing `{{args.N}}` has the same cause | Render unresolved variables as empty; extend the save check (`TemplateHelperValidator`) to every template surface |
| F7 | MED | `Commands/CommandService.cs` create/update (no `IBuiltinCommandCatalog` use; only `BuiltinCommandService.cs:31` has it) | A custom `!uptime` silently overrides the builtin (custom resolves first) | Reject or confirm on builtin-name collision; flag shadowed builtins in the list |
| F9 | MED | `Platform/RateLimiting/CooldownManager.cs:27,77` | Separate `IsOnCooldown`/`SetCooldown` (TOCTOU); unproven for Kick webhook ingest; in-memory only (resets on deploy, wrong across instances; `commands-pipelines.md` §3.11 wants DB write-through) | Atomic try-acquire; owner decides: DB write-through now or defer |
| F10 | MED | `Commands/Persistence/EventResponseConfiguration.cs:55` (non-unique index), `Platform/Eventing/EventResponseExecutor.cs:144` (`FirstOrDefaultAsync`, no order) | Duplicate enabled responses per (broadcaster, event type): undefined winner | Unique (partial `WHERE IsEnabled`) index, or define ordering |
| F17 | LOW | `Moderation/ChatFilterService.cs:183` (compile check; 100 ms match timeout at `:38,344`) | A catastrophic-backtracking pattern silently never matches; no save-time feedback | Probe at save, warn |
| F18 | LOW | `Moderation/EventHandlers/ChatFilterExecutionHandler.cs:79` | Only the oldest matching filter enforces; a stricter newer one is shadowed with no warning | Conflict warning |
| F19 | LOW | moderation Helix calls | No idempotency: "already banned/timed out" from Helix (AutoMod plus our filter) surfaces as an error | Treat as satisfied |

Owner-judgment notes, no fix needed: in-flight pipelines finish under the role resolved at admission (gate-at-admission). Extra args are uncapped but harmless. Error surfacing (`Result.Failure` to RFC7807) is sound; the gap is what gets validated (F2, F7). YouTube `SendReplyAsync` degrades to a plain send: intentional platform limit.

Checked clean: inbound webhook auth (constant-time, HMAC, 10-min replay window); outbound webhook SSRF (allowlist at create and delivery, DNS pin, no redirects) and retry worker (`DependencyInjection.cs:597`, backoff, auto-disable after 20); `ScheduledPipelineService` live reads and no double-fire; CodeScript sandbox limits and single-pass template output (Wasmtime executor is a fail-closed stub); `long` currency balances.
