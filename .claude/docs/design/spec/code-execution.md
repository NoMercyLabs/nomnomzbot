# Code Execution, Widgets and Dev Platform

Script sandbox, custom code, widget SDK, developer platform.

**Conventions (binding):** namespace `NomNomzBot.*`; .NET 10 / C# 14 / EF Core 10; file-scoped namespaces; `Nullable enable`; explicit types, never `var`; async all the way. Full list in CLAUDE.md.

## code-execution-sandbox

**Status:** design spec, **partly built**. The *Implementation status* table is the truth about the code today; the later sections are the design. **Owner of the feature contract:** [`custom-code.md`](./custom-code.md) (interfaces, entities, `run_code` action, authz gate). This section is the SECURITY deep-dive that doc defers to: it does not redeclare those types, it specifies how the sandbox contains untrusted code.

> **Read order:** `custom-code.md` -> this doc -> [`gdpr-crypto.md`](./gdpr-crypto.md) (token-at-rest crypto) -> [`commands-pipelines.md`](./commands-pipelines.md) (fail-closed engine) -> [`platform-conventions.md`](./platform-conventions.md) §3.7 / §3.9 / §7 (rate-limit partition store, profile-adapter seam).

### Implementation status (as of 2026-09-30)

Code: `server/src/NomNomzBot.Infrastructure/CustomCode/` (+ `Jint/`, `Wasmtime/`), `…/Sandbox/EgressAddressGuard.cs`; contracts in `NomNomzBot.Application/Contracts/CustomCode/`. Items marked **owner question** are design controls the code does not implement; the owner decides whether to build each.

| Area | Status | As built / gap |
|---|---|---|
| Jint executor (self-host) | **Built, in-process** | `Jint/JintScriptExecutor.cs`, `Jint/JintEngineFactory.cs`, Jint 4.10.0. Hardened per §4.2. Runs on the calling thread: **no worker process, no bounded-stack thread, no OS limits** (owner question: worker process, §3.3, §5.5). |
| Wasmtime executor (SaaS) | **Harness only, fails closed** | `Wasmtime/WasmtimeScriptExecutor.cs`, wasmtime-dotnet 44.0.0. Hardened `Engine` + `RunHardenedModule` proven with raw wasm. `ExecuteAsync` always returns `Faulted`. No epoch watchdog thread, no host-import linking. |
| Executor selection | **Not built** | `IScriptExecutor` is bound to `JintScriptExecutor` unconditionally (Scoped). `DeploymentProfileSnapshot.CodeExecutor` exists, nothing reads it. Wasmtime is never registered. |
| Capability broker + host bridge | **Built** | `ScriptCapabilityBroker` (22 capabilities, §6.2), `ScriptHostBridge`, `IScriptHostBridge`/`HostImportDelegate`. Deny-by-default; `critical` never granted. `http.fetch` checks the channel's `HttpEgressAllowlist` (row below). |
| Budgets | **Built, compile-time constants** | `ScriptResourceBudget.Baseline`: 8000 ms / 64 host calls / 200,000 statements / 64 MiB / 8 KiB output / 256 KiB egress. No `AppSetting` surface. `MaxEgressBytes` is declared, nothing enforces it. |
| Metering | **Built, check-then-record** | `ScriptExecutionMeter`, metric `sandbox_exec_ms`; `Denied(QuotaExceeded)` before execution. Not reserve-then-settle (T14b). Global admission, per-tenant buckets, circuit breaker, auto-disable are **not built** (owner question: quotas, §5.3, §5.4). |
| SSRF egress client | **Built (core)** | `Sandbox/EgressAddressGuard.cs` + egress client: resolve-then-pin, https-only, no redirects, blocked ranges. Gaps: multicast not blocked (**S-EGRESS-GUARD-MULTICAST**); no body clamp; no `MaxConnectionsPerServer`/header timeout. |
| `http.fetch` allowlist | **Built (host only)** | `ScriptHostBridge.Fetch` refuses (`refused`, message names the host) any host that is not on the channel's enabled, not-deleted `HttpEgressAllowlist` row; the check is `Sandbox/EgressHostAllowlist.cs`, case-insensitive. The row's clamps (`AllowedMethods`, `PathPrefix`, `AllowQuery`, `AllowRequestBody`, `MaxResponseBytes`) are not applied to scripts. `CustomCode/ScriptFetchHostBackfillSeeder.cs` listed every host saved scripts called, once (Stoney's yes, 2026-12-21; a `Configurations` marker keeps it to one run; a host the streamer switched off stays off). `CustomCode/UnlistedScriptHostSource.cs` raises one inbox item per channel and host, naming the scripts (from `ScriptFetchHostAudit`, so only literal URLs; a run-time URL shows in the script's own error). Open: `CustomDataSourceService` still has its own copy of the host check, and deleting a host does not count the scripts that use it. |
| `http_request` pipeline action | **Does not exist** | Only the callers in §6.3. |
| Runner + `run_code` | **Built** | `ScriptRunner` (disabled, quota, valid version, grant, execute, record), `RunCodeAction`. Fail-closed engine (§10.4). `ScriptExecutedEvent`/`ScriptExecutionDeniedEvent` are **not defined** (design only, §10.1). |
| PII allowlist on `Variables` | **Not built** | `RunCodeAction` copies `ctx.Variables` wholesale. `user.get` returns the public profile only (owner question, §8.5, T9b). |
| Postgres RLS | **Not built** | `ITenantScoped` query filter exists; no `app.tenant_id` interceptor or policies (owner question, §8.3). |
| TypeScript to JS transpile | **Not built** | `CompileAsync` parses JS only, computes `CompiledHash`, extracts capabilities by regex. No `forbidden_global`/`undeclared_capability` check (owner question, §9.2, §9.4). |
| Authoring gate | **Built, differs from D1** | `code:script:author`: floor **Moderator**, `DangerTier.Critical`, not permit-grantable, plus per-channel `custom_code` feature toggle (default off) (owner question: author floor, §9.3, D1). |
| §8.4 prerequisites | **Satisfied** | AES-256-GCM + AAD token crypto, sealed `Configuration.SecureValue`, fail-closed engine. |
| Security tests (§12) | **Partial** | See §12.1. T18 and T19 do not exist; no architecture tests in the tree. |

### 0. Conventions and non-negotiables

- Types live under `NomNomzBot.Application.Contracts.CustomCode` (boundary value types), `NomNomzBot.Infrastructure.CustomCode.*` (adapters, broker, meter, egress) and `NomNomzBot.Domain.*`. Dependencies flow inward only.
- `Result<T>` over exceptions. The executor never throws a sandbox escape outward: every fault, denial, timeout or budget breach is a `ScriptExecutionOutcome` value.
- **No Roslyn.** User scripts are TypeScript transpiled to JS and run in Jint or JS-in-Wasm. We never compile or reflect user C#.
- **No MediatR.** Audit/abuse events use `IEventBus`.
- Only owner-accepted third-party deps: **Jint** (self-host) and **wasmtime-dotnet** (SaaS). HTTP via `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience`.
- The deployment-profile field `CodeExecutor` (`wasmtime|jint`) is meant to pick the adapter by one boot-time DI switch, never a runtime `if`. **As built the switch does not exist** (§11.2).

### 1. Purpose & scope

The sandbox runs exactly one thing: an author-written script (the T3 *code* escape hatch), compiled at save time and run on demand through the single `run_code` pipeline action. Two triggers reach it: a custom command of `Tier == Code`, and any event/timer/manual pipeline containing a `run_code` step. Every entry funnels through `RunCodeAction -> IScriptRunner.RunAsync -> IScriptExecutor.ExecuteAsync`. No HTTP endpoint executes a script: authoring is REST, execution is pipeline-only.

Not in the sandbox: template (T1) and pipeline (T2) tiers; the validation-time transpile (deterministic, never executes user code, hardening surface only, §9.4); host services (chat, music, economy, HTTP, variables) which run host-side behind the broker, so the guest never holds a client, token or connection (§6).

Out of scope here: interfaces/DTOs (`custom-code.md`), fail-closed engine (`commands-pipelines.md`), token crypto (`gdpr-crypto.md`), RLS + tenant filter (`platform-conventions.md`), billing quota table (`monetization-billing.md`).

### 2. Threat model

#### 2.1 Assets (ranked)

| # | Asset | Worst case |
|---|---|---|
| A1 | OAuth tokens, API keys, DB creds, `ENCRYPTION_KEY` | Full streamer account takeover. The shared-key transplant defect is **closed** (AES-256-GCM with per-field AAD, §8.4). |
| A2 | Other tenants' data | Cross-tenant breach, the defining SaaS failure. |
| A3 | Host process / machine | RCE, cloud-metadata theft, outage. |
| A4 | This tenant's own data and quota | Self-inflicted is acceptable; still bounded. |
| A5 | Platform availability (CPU, RAM, sockets, threads) | Noisy neighbor / deliberate DoS. |

#### 2.2 Adversaries

The design-driving adversary is the **malicious script author** (a real Broadcaster who passed `code:script:author`): arbitrary TS/JS, controls loops/allocations/recursion, declared capabilities and owned egress FQDNs. A **compromised Broadcaster account** is indistinguishable at the boundary, so the sandbox assumes the author is hostile regardless. A **co-located tenant** attempts microarchitectural side channels (accepted residual). **Confused deputy** is a technique, not an actor: crafted indices/keys fed to an over-trusting host function, closed by the §6 broker invariants. We do not trust the author. We do trust the host code, the EF query filter + RLS, the JWT issuer and the token-at-rest crypto.

#### 2.3 Trust boundaries

Two boundaries matter: **(1)** the sandbox boundary (only value types and the granted `bot.*` facade cross it), and **(2)** `ctx.BroadcasterId` being host-derived from the JWT (never from a DTO or route) and unforgeable. Every other layer assumes it. The broker keeps tokens host-side; the guest has no fs, net, clock-of-record or reflection.

#### 2.4 STRIDE-to-control map

| STRIDE | Vector | Control (section) |
|---|---|---|
| Spoofing | Guest names another tenant's owner | BroadcasterId host-derived; broker binds owner host-side (§6, §8) |
| Tampering | Corrupt another tenant's vars/memory | Per-Store/per-Engine isolation (§4); RLS + query filter (§8) |
| Repudiation | "I didn't run that" | Append-only `CodeScriptVersion` + `CompiledHash`; audit (§9, §10) |
| Info disclosure | Token theft, cross-tenant read, metadata SSRF | Broker, egress allowlist, no fs (§6, §7, §8) |
| DoS | Infinite loop, memory bomb, host-call flood, stack overflow, blocking host call, slow-loris egress, transpile bomb, worker-crash loop | Fuel/epoch/wall-clock watchdog, per-import timeout + plumbed token, StoreLimits, MaxHostCalls, separate worker, distributed global admission, budgeted transpile, crash auto-disable (§3.3.1, §4, §5, §7, §9.4) |
| Elevation | JIT miscompile, CLR reflection, confused-deputy import | x86_64-Cranelift only + fast-patch SLA; CLR hard-off; import validation (§3, §4, §6) |

**As built:** *Satisfied:* Spoofing, Elevation-by-CLR (interop hard-off in `JintEngineFactory`), token-at-rest transplant, fail-closed engine. *Partial:* DoS (Jint caps + wall-clock token, in-process, no global admission), Repudiation (versions + hash exist, audit events unpublished). *Not built:* Wasmtime boundary, Postgres RLS, fast-patch SLA tooling, x86_64 startup assertion (T18).

#### 2.5 Accepted residuals

| Residual | Profile | Why accepted / control |
|---|---|---|
| Wasmtime JIT miscompile escape (RUSTSEC-2026-0095/0096, Apr 2026) | SaaS | Highest SaaS residual. Config-hardening (x86_64-Cranelift only, Winch/aarch64 off) + mandatory fast-patch SLA (§5.6). Boundary stays in-process (D4). |
| Microarchitectural side channels | SaaS | Out of Wasmtime's guarantee; bounded by timing caps + rate limits; core/SMT pinning is ops hardening (D4). |
| Jint is not an isolation boundary | self-host | Accepted only under the single-trusted-operator model. **Must not** be multi-tenant; if self-host becomes multi-user, move to Wasmtime + per-tenant process isolation. |
| In-statement constraint bypass (Jint checks between statements) | self-host | External wall-clock kill + OS memory cap on the worker (§3.3, §5.5). |
| Low-bandwidth covert channels | both | Size caps, rate limits, generic errors, PII-free logs; monitored (§10), not eliminated. |
| Second-order SSRF through an allowlisted host that is itself a proxy | both | IP revalidation is on our client, not the far side. Reduced by body/query opt-in, path/method scoping, owner guidance (§7.3), egress byte budget (§7.4). A bad allowlist entry re-opens it. |

### 3. Two-executor strategy

One Application abstraction (`IScriptExecutor`), two Infrastructure adapters, profile-selected.

| | SaaS / `full` | self-host / `lite` |
|---|---|---|
| Adapter | `WasmtimeScriptExecutor` | `JintScriptExecutor` |
| Runtime | wasmtime-dotnet 44.0.0, x86_64-Cranelift only | Jint 4.10.0 |
| Isolation | OS-grade: separate linear memory per Store | In-process: JS objects are CLR objects on the shared heap |
| Threat model | Untrusted multi-tenant authors | Single trusted operator |
| Security boundary? | Yes (memory-safe, deny-by-default) | No, a cooperative resource limiter only |

**As built:** Jint is registered unconditionally; Wasmtime is a fail-closed harness not registered in DI. Nothing runs untrusted multi-tenant code today; the only working boundary is Jint's limiter, acceptable only for a single trusted operator.

**Why two.** (1) .NET 10 has no managed in-process sandbox (CAS/AppDomains gone); Wasmtime is the only memory-safe deny-by-default boundary without a runtime per call. Each invocation gets its own `Store`. (2) Self-host is one operator running their own code; a native Wasmtime footprint is friction for no gain, and pure-managed Jint gives resource safety against accidental runaways. (3) One interface keeps call sites identical, and the tier is chosen once at boot so a self-host box cannot run the weaker engine in a SaaS context.

#### 3.3 The Jint residual and compensating controls (self-host)

> **Owner question, worker process: not built.** `JintScriptExecutor.ExecuteAsync` runs in the API process on the calling thread (`MaxRecursionDepth = 64`, `MaxExecutionStackCount = 500`, statement/time/memory limits, linked `CancellationToken`). A stack overflow or in-statement OOM would take the API down. Nothing below is shipped.

Jint cannot contain, by construction: (a) `StackOverflowException` (uncatchable; Jint overflows at about 730 nested JS calls, limits reduce but do not guarantee prevention, Jint #572); (b) in-statement OOM/CPU (`new Array(2**31).join('*')` runs unbounded; checks fire only between statements); (c) syscall filtering, address-space separation, cgroups.

Mandatory compensating controls if the worker is built: separate low-privilege worker process over IPC, supervised and auto-restarted; OS limits (cgroup `memory.max`/CPU/`pids.max`/read-only rootfs/seccomp, systemd `MemoryMax`, or a Windows Job Object) with no DB creds, egress or secrets in the worker; a dedicated bounded-stack thread; a hard external wall-clock kill. **Hard constraint:** if Jint is ever multiplexed across co-tenants it must be one confined process per tenant per execution, never a shared `Engine`.

##### 3.3.1 Host-import IPC contract (only if the worker is built)

As built (no worker): `MaxHostCalls` is enforced by the `__call` delegate in `JintScriptExecutor` (`++hostCalls > Budget.MaxHostCalls` -> `HostBudgetExceeded`), authoritative because the guest cannot reach the counter. Design intent for a worker: the worker holds no host clients and marshals `(capabilityKey, validated args)` over IPC to the API-process broker dispatch (`IScriptHostBridge`); the broker authorizes, tenant-scopes to `grant.BroadcasterId`, increments the authoritative `HostCallCount`, executes and returns a primitive. The worker's own count is untrusted. The per-execution `CancellationToken` is honored on the API side of each round trip. T3 is writable for both executors.

### 4. Isolation guarantees (exact API knobs)

#### 4.1 Wasmtime (SaaS)

> **As built, harness only.** Proven with raw wasm in `WasmtimeScriptExecutorTests`. Deltas from the design: `Store.SetLimits(64 MiB, 100_000 tables elements, 1 instance, 1 table, 1 memory)` applied exactly; `store.Fuel` and `SetEpochDeadline(1)` set but **no watchdog advances the epoch**, so fuel is the only live CPU bound; `WithBulkMemory(false)`, `WithRelaxedSIMD(false, false)`; `WithMaximumStackSize` and NaN canonicalization not set; nothing linked. No test asserts the `Config` invariants (T18 open).

All knobs are opt-in; an unconfigured Store is a trivial DoS. One hardened `Engine` is built once (modules compiled and cached per tenant); each execution gets a fresh `Store`.

- **Memory (4.1.1).** Per-Store bounds-checked linear memory, zero-initialized on reuse. `Store.SetLimits(memorySize: budget.MaxMemoryBytes, tableElements: 100_000, instances: 1, tables: 1, memories: 1)` is mandatory on every untrusted Store (defaults are 10,000 each and OS-bounded memory).
- **CPU/time (4.1.2).** Enable both `WithFuelConsumption(true)` (deterministic ceiling, `store.Fuel = MaxFuelOrStatements`, v44 `Store.Fuel`, not `AddFuel`) and `WithEpochInterruption(true)` (about 10% overhead; a dedicated watchdog thread holds a min-heap of `(deadlineUtc, Engine)` and calls `IncrementEpoch()`). Epoch does not preempt a guest inside a host call (Wasmtime #9188 / CVE-2026-27195), so the watchdog registers a **wall-clock** deadline that counts host time, and on deadline: advances the epoch, signals the per-execution `CancellationTokenSource`, abandons the Store after a grace window (never reused), and releases the execution's GLOBAL admission permit with an ops alert.
- **Invariant: cancellation is only as strong as the slowest import.** The binding is synchronous, so every `bot.*` import MUST (a) have its own short internal timeout (DB `CommandTimeout`, `HttpClient` timeout, chat-provider send timeout) and (b) plumb the per-execution `CancellationToken` into the real I/O. `MaxHostCalls x per-import-timeout` must stay below the grace-extended `WallClockMs`. Test T3 covers a blocking import.
- **Capability model (4.1.3).** wasmtime-dotnet exposes WASI preview1 only. We link **no** WASI (no `DefineWasi`, no preopens, never `WithPreopenedDirectory('/')`); the guest's whole surface is the explicit `bot.*` functions via `Linker.Define`/`Function.FromCallback` (§6). Disable threads (RUSTSEC-2025-0118), reference types, SIMD (CVE-2026-34944), multi-memory; bulk memory only if the JS runtime needs it. **Cranelift, never Winch**, on x86_64 only (both carried CRITICAL escapes Apr 2026); §12 T18 asserts this at startup.

#### 4.2 Jint (self-host)

Jint defaults are dangerous on three of four axes. One central `JintEngineFactory.CreateHardened(budget, ct)` builds a **fresh `Engine` per execution** (never pooled across tenants). Ad-hoc `new Engine()` for untrusted input is banned (architecture test, not built).

| Concern | Setting |
|---|---|
| CLR access (`AllowClr`, `Interop.Enabled`, `AllowGetType`, `AllowSystemReflection`) | never enabled; no type resolver, no wrap handler |
| eval / `Function` + Generator/Async/AsyncGenerator function constructors | `DisableStringCompilation()`; the factory test must assert **all four** constructors are non-callable |
| `MaxRecursionDepth` (default off) | 64 |
| `MaxExecutionStackCount` (default disabled) | 500 |
| `MaxArraySize` (default uint.Max) | 10,000 |
| `RegexTimeout` (default 10 s) | 1 s |
| `MaxStatements`/`TimeoutInterval`/`LimitMemory`/`CancellationToken` | from budget |
| `Strict()` | on |
| Real boundary | separate worker + OS limits: **not built** (owner question) |

The CLR escape hatch is the catastrophic surface: `AllowClr()` or any rich host object lets script reach `GetType()` -> reflection -> `Process.Start`. Rule: interop OFF, expose only a primitive-in/primitive-out facade (the same broker grant as Wasmtime), never a DbContext, HttpClient, token or CLR type.

> **As built:** `JintEngineFactory.CreateHardened` sets exactly these options. Tests assert only `eval(...)` and `(function(){}).constructor('...')()` fail; the other three constructors and CLR-probe scripts are not asserted (T1 partial).

### 5. Resource & DoS budgets

The per-execution clamp is `ScriptResourceBudget` (`custom-code.md` §4). This section fixes defaults, configuration and the kill switch.

#### 5.1 Default budget values (per `run_code` invocation)

**Posture (binding):** a safety-first baseline for everyone, with subscription-tier headroom above it (SaaS Base / Pro / Premium) on the generous-but-bounded fields only (`WallClockMs`, `MaxFuelOrStatements`, `MaxHostCalls`, `MaxEgressBytes`). Safety floors (`MaxMemoryBytes`, `MaxOutputBytes`, no-fs, no ambient authority, watchdog, global admission/egress caps, every §4/§6/§7 control) are identical across tiers. Self-host is host-sized by the operator's own limits (§5.5). Headroom is clamped to the hard profile ceiling.

| Field | Baseline | Maps to |
|---|---|---|
| `WallClockMs` | 8000 ms as built (SaaS design value 2000 ms, not wired); includes host calls | epoch deadline + watchdog / `TimeoutInterval` + linked token |
| `MaxHostCalls` | 64 | host-call budget; on Jint enforced by the `__call` delegate (API-side if a worker exists, §3.3.1) |
| `MaxFuelOrStatements` | 200,000 statements as built (SaaS fuel design value 50,000,000, not wired) | `Store.Fuel` / `MaxStatements` |
| `MaxMemoryBytes` | 64 MiB | `Store.SetLimits(memorySize)` / `LimitMemory` |
| `MaxOutputBytes` | 8 KiB | chat output truncation in the runner (not egress) |
| `MaxEgressBytes` | 256 KiB cumulative request+response per run | egress counter in the handler (§7.4); declared, not enforced |

> **As built:** budgets are one compile-time `static` record, `ScriptResourceBudget.Baseline` (`ScriptContracts.cs`), passed unchanged by `ScriptRunner`. No per-profile column, `AppSetting` row or tier scaling.

Fuel, time and host calls are independent ceilings; whichever trips first wins.

> **Open contract edit:** byte-count fields must be `long` (they feed 64-bit `Store.SetLimits` and Jint `LimitMemory`; `MaxFuelOrStatements` is already `long`). `ScriptResourceBudget.MaxMemoryBytes` is declared `int` in `custom-code.md` §4. Widen `MaxMemoryBytes` and `MaxEgressBytes` to `long` there.

#### 5.2 Where each is configured

> **As built:** the runner takes `Baseline`; no tier scaling, no `AppSetting`. `sandbox_exec_ms` goes through `IScriptExecutionMeter` -> `IUsageMeteringService`: check before execution (`Denied(QuotaExceeded)`), record after.

- The budget is assembled by `IScriptRunner` from the baseline plus the tenant's tier headroom multiplier (from the billing-owned `TierLimit` path). It is **not author-editable**.
- The per-tenant quota `sandbox_exec_ms` lives in billing-owned `TierLimit` (`-1 = unlimited`) and `UsageRecord`; the sandbox reads and increments them via `IScriptExecutionMeter`. No new quota columns here.
- **The gate must be reserve-then-settle (T14b, not built).** Check-then-record lets up to GLOBAL-concurrency executions pass the check at ~0 remaining quota and each burn a full `WallClockMs`. Admission atomically debits the projected max cost (`WallClockMs`) into an in-flight reservation (Redis `INCR` / atomic `UsageRecord` delta) before `ExecuteAsync`, fails closed, and reconciles to actual elapsed afterward.
- Egress caps: `HttpEgressAllowlist.MaxResponseBytes` / `MaxRequestBytes` per row (§7), cumulative `ScriptResourceBudget.MaxEgressBytes` (§7.4). These fields are owned by `custom-code.md` §4.
- Profile defaults surface as `AppSetting` rows (category `custom_code`) so an operator can tighten, never loosen past the hard ceiling (not built).

#### 5.3 Per-tenant rate + concurrency quotas

> **Owner question, quotas: only `sandbox_exec_ms` is built** (check-then-record). Everything else in the table below is design intent.

| Quota | Scope | Mechanism | Default |
|---|---|---|---|
| Side-effecting host-import rate (`chat.*`, `music.*`, `vars.write`) | per tenant | token bucket on `(BroadcasterId, capabilityKey)` in the broker, `SideEffecting` only | 20 calls / 10 s burst, 2/s refill |
| Egress rate (`http.fetch`) | per tenant | token bucket on `(BroadcasterId, 'egress')` **inside the shared egress handler**, not the broker, so every front-end charges one bucket | per design |
| `sandbox_exec_ms` | per tenant per period | reserve-then-settle (§5.2), `BILLING_LIMIT` on breach | tier limit |
| Pipeline concurrency | per channel | existing `PipelineEngine` cap | 5 |
| GLOBAL sandbox concurrency / admission | whole host / fleet | global semaphore + admission queue before `ExecuteAsync`; distributed on SaaS | `min(CPUcount, configured)` |
| GLOBAL egress concurrency | whole host | separate semaphore in the egress handler, so a parked fetch against a slow host cannot hold a slot | per design |

The GLOBAL limit is the difference between one abusive tenant and a platform-wide outage. T15b: N `http_request`-style steps plus M `http.fetch` calls in one run share one rate budget.

**Distributed on SaaS.** With K API instances behind a load balancer, process-local limiters give K times the limit and per-instance buckets reset, so every SaaS counter above resolves through the Redis-backed `IRateLimiterPartitionStore` (`platform-conventions.md` §3.7) with keys `sandbox:import:{broadcasterId}:{capabilityKey}`, `sandbox:egress:{broadcasterId}`, `sandbox:global:concurrency`, `sandbox:global:egress-concurrency`. In-process `RateLimiter`/`SemaphoreSlim` is for lite/self-host only. Test T15d asserts fleet-wide enforcement.

#### 5.4 Kill switch / circuit breaker

> **As built:** only the per-execution stop (Jint `TimeoutInterval` + linked token). The runner records `CodeScript.LastRanAt` / `LastRuntimeError` and never flips `IsEnabled`. Auto-disable and the breaker are not built (owner question).

- **Per execution:** epoch watchdog (SaaS) / external worker kill (self-host).
- **Per-script auto-disable:** N consecutive `Faulted`/`Timeout` in a window sets `CodeScript.IsEnabled = false` and later runs fail `Denied(ScriptDisabled)` until the author re-enables. Default **5 in 5 min**. A worker crash, IPC abort or kill-timeout MUST count as a `Faulted` outcome attributed to the in-flight `CodeScriptId`/`ExecutionId`, or a script that reliably crashes the worker is never disabled (T5b).
- **Per-tenant circuit breaker:** when a tenant's denial/fault rate crosses a threshold, new runs short-circuit to `Denied(QuotaExceeded)` for a cool-off and ops is notified (§10).
- **Global kill:** the `custom_code` feature flag makes every `run_code` fail `FEATURE_DISABLED` instantly.

#### 5.5 Self-host worker OS limits

> **Owner question, worker process: not built.** Applies only if a worker exists.

Design values: Linux `memory.max = 128M`, `cpu.max = 50000 100000`, `pids.max = 16`, read-only rootfs, drop all caps, seccomp default-deny, `NoNewPrivileges=yes`, no network (egress runs in the API process), dedicated thread with about 1 MiB stack. Windows Job Object equivalents: `ProcessMemoryLimit`, CPU rate control, `ACTIVE_PROCESS = 1`, breakaway off.

#### 5.6 Fast-patch SLA (SaaS, non-functional requirement)

> **As built:** `wasmtime-dotnet` is pinned to 44.0.0 in `server/Directory.Packages.props`. The SLA binds when the Wasmtime executor is wired.

x86_64-Cranelift is not advisory-free (CVE-2026-24116, CVE-2026-34944, CVE-2026-27195), so patch latency is the mitigation: subscribe to GHSA + RustSec advisories for `wasmtime` (CI alerts); CRITICAL/HIGH patched and deployed within **72 h**, MEDIUM within **2 weeks**; a CRITICAL with an active PoC triggers an immediate `custom_code` flag kill until patched; pin a `wasmtime-dotnet` that maps to a patched core.

### 6. Capability brokering (the core safety pattern)

**No ambient authority.** The guest has no global `fetch`, `eval`, `require`, `process`, `fs` or rich host object. The only host surface is the `bot.*` facade the broker builds for one execution. A capability is callable only if its key is in `CodeScriptVersion.DeclaredCapabilities` **and** `IScriptCapabilityBroker.BuildGrantAsync` validated it (feature flag + tier + owner approval). Anything else is a hard deny. Types are owned by `custom-code.md`.

#### 6.1 The three broker invariants

1. **Intent, not credential.** The guest names an action (`bot.chat.send("hi")`), never a token, URL, connection string or another tenant's id. The host injects the pre-authorized client bound to `grant.BroadcasterId`; the credential never crosses the boundary.
2. **Tenant from the Store, never from the guest.** The acting tenant is `grant.BroadcasterId`, set host-side and unreadable by user code. No import accepts a tenant/broadcaster/channel id, path or arbitrary-host URL that selects whose resource to act on.
3. **Validate every guest value.** Neither engine validates guest indices/lengths/keys. Each import checks length caps, key existence in the tenant's own namespace and enum membership before acting. Treat every import as an attacker-controlled syscall.

#### 6.2 The host-call API surface (`bot.*` / `NomNomz.api.*`)

The authoritative catalogue is `ScriptCapabilityBroker.CatalogEntries` (`server/src/NomNomzBot.Infrastructure/CustomCode/ScriptCapabilityBroker.cs`): 22 capabilities, each gated by the per-channel `custom_code` feature, none `critical` (`The_catalogue_exposes_no_critical_capability` asserts it). Per-capability signatures, tiers and side-effect flags are read from there, not duplicated here. Facts the code does not show at a glance:

- `vars.read`, `vars.write` and `args.get` are served by the executor from the in-memory snapshot, not routed through the broker.
- `http.fetch` is `https` only, GET only, 256 KiB body cap, any fault returns `null`, and does **not** consult `HttpEgressAllowlist` (owner question).
- `storage.*` is bounded (64 KB value, 200 keys per channel; an over-cap write changes nothing).
- `user.get` returns the public profile only (no email/IP).
- Credentials (bot token, provider tokens) live host-side in the chat/music/rewards services.

**Tier rule:** `FloorTier == critical` capabilities are never granted to T3 scripts (`BuildGrantAsync` returns `FORBIDDEN`). **Notably absent:** `bot.fs.*`, `bot.exec`, `bot.eval`, `bot.token`, `bot.db`, `bot.tenant(id)`, a generic `bot.http` without an allowlist, and any PII reader.

#### 6.3 Single SSRF-hardened egress client (as built)

There is no `http_request` pipeline action. One named `HttpClient`, `EgressHttpClient.Name = "egress-allowlisted"`, is registered once in `NomNomzBot.Infrastructure/DependencyInjection.cs`. Callers: `ScriptHostBridge.Fetch` (sandbox `http.fetch`), `OutboundWebhookDispatcher`, `LinkPreviewService`, `CustomDataEgressFetcher`, `CustomDataPollService`. The client owns scheme (https only), no redirects, resolve-then-pin and the blocked-range guard (§7.1 steps 1, 3, 4, 5). It does **not** own the FQDN allowlist: each caller matches `HttpEgressAllowlist` itself (`OutboundWebhookEndpointService.CreateAsync`, the custom-data sources), except `ScriptHostBridge.Fetch`, which does not.

#### 6.4 Broker obligations

`BuildGrantAsync` per declared key: catalogue membership (unknown -> `FORBIDDEN`), `FloorTier != critical`, per-channel `custom_code` feature on. **It does not check owner-approval rows** (`HttpEgressAllowlist` for `http.fetch`); design obligation: any failure is `Result.Failure(FORBIDDEN)` plus `ScriptExecutionDeniedEvent` (not published). Each grant is a per-execution closure set bound to one `broadcasterId`, containing only value descriptors plus the host-side dispatch table, never a client, token or `DbContext`, never shared across tenants.

Decision: the host-dispatch seam is `HostImportDelegate(string capabilityKey, IReadOnlyList<string> args, CancellationToken ct)` plus `IScriptHostBridge.Resolve(key)`, passed as a separate parameter of `IScriptExecutor.ExecuteAsync(request, grant, bridge, ct)` so `ScriptCapabilityGrant` stays a pure value type (D9, satisfied in `ScriptContracts.cs`). The token passed to every import is the per-execution token the watchdog cancels.

### 7. Network egress (SSRF + cloud-metadata defense)

**Deny-by-default.** A script reaches the network only if `http.fetch` is granted **and** the target FQDN is an enabled `HttpEgressAllowlist` row for the tenant.

#### 7.1 The egress handler pipeline (single owner, §6.3)

> **As built:** steps 1, 3, 4 (minus multicast and the metadata hostnames) and 5 exist. **Not built in the client:** step 2 (callers match; `http.fetch` does not, owner question), 6, 6b, 7 timeouts/pool cap, 9, and the cumulative budget (§7.4).

Applied to every outbound request:

1. **Scheme:** `https` only (reject `http`, `file`, `gopher`, `ftp`, `data`, `ws`). Built (`EgressSchemeHandler`).
2. **FQDN allowlist:** host must equal an enabled `HttpEgressAllowlist.Fqdn` for this tenant (exact match, no wildcard). Miss -> `Denied(EgressBlocked)`.
3. **Resolve-then-pin (DNS-rebind defense), built.** The pin lives in the inner `SocketsHttpHandler.ConnectCallback` (`EgressHttpClient.CreateHandler()`), not a `DelegatingHandler`, because the inner handler re-resolves at connect time. The callback resolves once with `Dns.GetHostAddressesAsync` (empty throws), runs `EgressAddressGuard.IsBlocked` on **every** address, then connects to the validated IP. It returns the raw stream; `SocketsHttpHandler` layers TLS itself with the request's original host, so SNI and cert validation stay correct. **Forbidden:** rewriting the URI to the IP (breaks SNI/SAN) and any `RemoteCertificateValidationCallback`/`SslOptions` override that relaxes validation.
4. **Resolved-IP re-validation, built with one gap.** `EgressAddressGuard.IsBlocked(IPAddress)` is pure; IPv4-mapped IPv6 is normalized with `MapToIPv4()` first. Gap: multicast not blocked (S-EGRESS-GUARD-MULTICAST).
5. **No redirects:** `AllowAutoRedirect = false`. A `3xx` is returned, never followed; a caller that wants to follow re-submits through steps 1-4.
6. **Response cap:** stream the body, abort past `HttpEgressAllowlist.MaxResponseBytes`.
6b. **Request-body cap (exfil clamp):** clamp outbound bodies to `HttpEgressAllowlist.MaxRequestBytes` (default a few KiB); over it -> `Denied(EgressBlocked)`, never silent truncation. Applies to every caller.
7. **Timeouts (slow-loris):** the request is bounded by remaining `WallClockMs`; the `SocketsHttpHandler` also sets an aggressive `ConnectTimeout`, a short response-headers timeout and `MaxConnectionsPerServer`; with the GLOBAL egress-concurrency semaphore (§5.3), total in-flight fetches stay bounded. Test T15c.
8. **No credential attachment:** no `Authorization`/cookies/host secrets; the guest header set is allowlisted to `Accept`, `Content-Type`. A trusted first-party caller (the outbound webhook dispatcher, `webhooks.md` §8.1) uses the same `ConnectCallback` SSRF core under a caller-selected trusted policy (server-controlled `webhook-*` headers, 256 KiB body, its H.7 row sets `AllowRequestBody`); the guest can never select it.
9. **Body + query opt-in:** the guest cannot attach a body or arbitrary query unless the row opts in (`AllowRequestBody`/`AllowQuery`); a row may pin a path + method allowlist. This shrinks the confused-deputy surface (§7.3).

#### 7.2 Why each control

| Control | Threat closed |
|---|---|
| FQDN allowlist | Arbitrary direct-destination exfiltration (not second-order, §7.3) |
| Resolved-IP re-validation incl. `169.254.169.254` | Cloud-metadata credential theft via the client itself, direct internal SSRF |
| Resolve-then-pin via `ConnectCallback` | DNS-rebind TOCTOU, and the TLS-bypass trap |
| No redirects | `3xx` bounce from a validated host to an internal one |
| Response cap | Memory exhaustion by download |
| https-only + no credentials | Plaintext interception, token smuggling |
| Body/query opt-in + path/method allowlist | Reduces second-order SSRF (not fully closed) |

#### 7.3 Residual: second-order (confused-deputy) SSRF

IP revalidation stops our client touching `169.254.169.254`/RFC-1918, but not the far side of an allowlisted FQDN doing so for the guest. If an owner allowlists a host with a server-side-request feature (open proxy, URL fetcher, image resizer with `?url=`, link-preview API), the guest can pull internal content back in the response body. Mitigations: body/query opt-in and path/method pinning (step 9); **owner guidance that must surface in the allowlist UI:** do not allowlist generic fetch/proxy/redirector/link-preview services; the response body is the only channel back, so bandwidth is metered and clamped (§5.3, §7.4). A deliberately bad allowlist entry re-opens it. Test T6b.

#### 7.4 Egress byte budgets (outbound exfil clamp)

> **As built: neither clamp is enforced.** `HttpEgressAllowlist.MaxRequestBytes` is unread and `MaxEgressBytes` is not counted. Today's only egress is a body-less GET.

A single-call body cap is not enough (64 host calls can ship 64 capped POSTs per run). Two clamps, owned by the handler: per call `MaxRequestBytes`, and per execution a cumulative `ScriptResourceBudget.MaxEgressBytes` (request + response over all fetches, a few hundred KiB) -> `Denied(EgressBlocked)`. `MaxOutputBytes` throttles chat only, never egress. T8 must assert that data the guest legitimately holds cannot be shipped past the cumulative cap.

### 8. Secrets & tenant isolation

#### 8.1 Secrets are unreachable from the guest

No host import returns or accepts a token, secret or connection-string value; every `bot.*` argument and return is a plain value type. The broker injects pre-authorized clients host-side. No fs (§4.1.3, §4.2), so the guest cannot reach the OS key store or any on-disk secret.

#### 8.2 One `BroadcasterId` per executor

`ScriptCapabilityGrant.BroadcasterId` is host-derived (`ICurrentTenantService` from JWT `sub`, never DTO/route/query) and unreadable by user code. The dispatch table is a fresh closure set bound to that tenant, and a fresh `Store`/`Engine` and grant per execution captures no state across runs.

#### 8.3 Cross-tenant access is impossible (defense in depth)

> **Owner question, Postgres RLS: not built.** `ScriptHostBridge` is built for one `broadcasterId`; `CodeScript` is `ITenantScoped` with a global query filter; the script KV store is keyed by tenant.

| Layer | Control |
|---|---|
| Boundary | Guest cannot name a tenant (§8.2) |
| Service | Sandbox-reachable services run under the `ITenantScoped` global query filter |
| Database | Postgres RLS (`SET app.tenant_id`, `TenantRlsConnectionInterceptor`), not built |
| Process | `IgnoreQueryFilters()` banned outside the GDPR re-encryption path (architecture test, not built) |

#### 8.4 Live-code dependency (ordering blocker): all three satisfied

1. **Token-at-rest crypto:** the legacy AES-256-CBC `EncryptionService` is gone (no such class or `CipherMode.CBC` in `server/src`); secrets are sealed by `ITokenProtector` (AES-256-GCM + AAD).
2. **`Configuration.SecureValue`:** written through `ITokenProtector.ProtectAsync` (`SystemController`).
3. **Fail-closed `PipelineEngine`:** §10.4.

`custom-code.md` and `platform-conventions.md` own (1)/(3) and the IDOR/RLS fixes.

#### 8.5 PII never crosses the boundary

> **Owner question, PII allowlist: not built.** `RunCodeAction` builds `ScriptInvocation` with `new Dictionary<string,string>(ctx.Variables)` and `ScriptRunner` forwards it into `ScriptInputs.Variables` unfiltered.

Design: `ScriptInputs` carries the internal guid `TriggeredByUserId` and a display name, and the runner filters `Variables` with a **default-deny prefix allowlist**: `args.*`, `channel.*`, `user.name`, `user.id` (internal guid), and author-set custom variables (`var.*`). Everything else is dropped, notably `user.email`, `user.ip`, raw `user.twitchId` (allowlist, not denylist, so a future PII key fails closed). Test T9b: a seeded `user.email` is absent from `ScriptInputs.Variables`.

### 9. Script lifecycle & authz (security view)

Entities and services are owned by `custom-code.md`.

#### 9.1 Immutable, versioned, tamper-evident

`CodeScriptVersion` is append-only (unique `(CodeScriptId, Version)`, no `UpdatedAt`/`DeletedAt`); a correction is a new version. `CompiledHash` proves exactly which bytes ran. `CodeScript.CurrentVersionId` is the active pointer (hot-swap, no restart); rollback is `PublishVersionAsync` repointing to a prior valid version.

#### 9.2 Validate-on-save

> **Owner question, TS transpile: not built.** `CompileAsync` is JS-only: `Engine.PrepareScript(source)` (parse, never execute) rejects syntax errors as `VALIDATION_FAILED`, then computes `CompiledHash` and extracts capabilities by regex.

Design: `CompileAsync` (deterministic, never executes user code) transpiles TS to JS, hashes, extracts `DeclaredCapabilities` and sets `ValidationStatus = valid|rejected`. A rejected version is kept for audit but `CurrentVersionId` stays null, so `run_code` fails closed `Denied(VersionInvalid)`. Static checks reject `forbidden_global` and `undeclared_capability`. **Static validation is best-effort; the runtime broker is the real boundary:** a string-built capability name evades the static check but fails closed at runtime (`Denied(CapabilityDenied)`, T12).

#### 9.3 The single authz gate

> **As built differs (owner question, author floor).** `ActionDefinitionSeeder` seeds `code:script:author` with a **Moderator** floor, `DangerTier.Critical`, `IsGrantableViaPermit = false`, on top of the per-channel `custom_code` feature toggle.

Decision (D1): all `/code-scripts` endpoints, reads included, enforce `code:script:author` on the `management / Broadcaster(40) / critical / IsGrantableViaPermit=true` plane, behind feature flag `custom_code`: owner-only by default, delegable to a named user via `!permit @user code:script:author`, never role-tier delegable (`roles-permissions.md` §0.2/§3.6). The seed row must ship, or the resolver fails closed and every `/code-scripts` call is 403. Tenant comes from the principal, never the route.

#### 9.4 Transpile surface (security framing)

> **Owner question, TS transpile: not built** (§9.2). No transpiler engine parses untrusted source today, so the surface below does not exist yet.

A TS transpiler is a large JS program that parses attacker-controlled source, and `CompileAsync` runs on the API request thread, where a `StackOverflowException` kills the whole API process. Its engine config must be looser than the execution engine's (it needs `Function`/`eval`, deep recursion). Decision (D2): **build-time / committed-artifact transpilation**, so no in-process JS engine parses untrusted source on the API thread. Sanctioned fallback for runtime transpile: run it inside the confined unit (Jint worker or a fresh Wasmtime `Store`), never the API thread, with its own `ScriptResourceBudget` (incl. regex/parse timeout) and a pinned, arch-tested config. Over budget yields a bounded `VALIDATION_FAILED`. Either way the result is deterministic, with no capability grant. Test T21: adversarial source (deep nesting, catastrophic regex, 10 MB body) yields a bounded rejection and the API survives.

### 10. Observability, audit & abuse response

#### 10.1 Per-execution audit record

> **As built:** the pipeline engine writes its own telemetry (`PipelineExecution`, step logs, failure rows kept 30 days) and `ScriptRunner` sets `CodeScript.LastRanAt` / `LastRuntimeError`. The two `Script*Event` types below are **not defined yet** (design only).

Design: every `run_code` contributes to the append-only `PipelineExecution` (`HostCallCount`, `DurationMs`, `Status`, generic `ErrorMessage` up to 1000, bounded PII-excluded TTL-purged `StepLogsJson`), plus `ScriptExecutedEvent` after every run, `ScriptExecutionDeniedEvent` on every refusal (`ScriptDenialReason`: `CapabilityDenied|QuotaExceeded|EgressBlocked|ScriptDisabled|VersionInvalid`; `Detail` carries the denied key/FQDN/quota name, never a secret), and the `CodeScriptValidatedEvent` / `CodeScriptVersionPublishedEvent` authoring trail.

#### 10.2 Quota-breach & abuse response

Quota exhausted before the run: refused `BILLING_LIMIT`, `HostCallCount == 0`, one `Denied(QuotaExceeded)`. Repeated faults: auto-disable (§5.4). Denial-rate threshold: circuit-breaker cool-off plus ops notification. Metering is idempotent per `ExecutionId` so a retry cannot double-bill or evade quota (the as-built meter ignores `ExecutionId`).

#### 10.3 What MUST and MUST NOT be logged

Log: `ExecutionId`, `CodeScriptId`, `VersionId`, `CompiledHash`, `Outcome`, `HostCallCount`, `DurationMs`, denied capability key, blocked FQDN, generic error code, internal BroadcasterId/`TriggeredByUserId` guids, bounded PII-excluded step logs, denial reason enum. Never log: tokens/secrets/connection strings/`ENCRYPTION_KEY`, Twitch PII (email, IP, raw Twitch id), full script source, internal stack traces. The executor never reflects an internal exception into the author-visible `ErrorMessage` (generic, bounded outcome; `GlobalExceptionMiddleware` already does this in prod). Test T8.

#### 10.4 The fail-closed engine: satisfied

`PipelineEngine` (`server/src/NomNomzBot.Infrastructure/Platform/Pipeline/PipelineEngine.cs`) is fail-closed at the three places the design named: an unknown condition type blocks the step, an unknown action and an action throw halt the run. `run_code` disabled/rejected/missing-version, denied capability, quota breach, timeout or host-budget breach all yield a failing `ActionResult` and the engine halts (`StopPipeline`). Tests T10, T11. The engine change is owned by `commands-pipelines.md`.

### 11. Host integration & DI

#### 11.1 Where the code lives

Everything under `server/src/NomNomzBot.Infrastructure/CustomCode/` (executors, broker, meter, runner, bridge, `RunCodeAction`) with contracts in `NomNomzBot.Application/Contracts/CustomCode/`. `RunCodeAction : ICommandAction` is thin and drives `IScriptRunner`.

> **As built:** executor, runner, broker, meter and `ScriptHostBridgeFactory` are all **Scoped**.

Decision D3: the design wants `IScriptExecutor` as **Singleton** (one hardened `Engine`/`Config` plus module cache, fresh `Store`/grant per execution, per-execution context value-passed), matching `custom-code.md` §7, and `platform-conventions.md` §7 should say Singleton instead of Scoped. Not applied.

#### 11.2 Executor registration (as built): no profile switch

`NomNomzBot.Infrastructure/DependencyInjection.cs` registers `services.AddScoped<IScriptExecutor, JintScriptExecutor>()` unconditionally. `WasmtimeScriptExecutor` is constructible from `IConfiguration` (`Sandbox:WasmJsEnginePath`) but never registered. Design intent (owner question, D10): select once at boot on `DeploymentProfileSnapshot.CodeExecutor` (`CodeExecutorKind`) inside `AddDeploymentAdapters(snapshot)`; `custom-code.md` §7's `DeploymentMode.Lite` switch is broken (non-existent enum member).

#### 11.3 How `run_code` drives it (runtime path)

`PipelineEngine` -> `RunCodeAction` (builds `ScriptInvocation`, PII-scrubbed Variables per §8.5) -> `IScriptRunner.RunAsync`: (1) quota gate (reserve-then-settle, §5.2), (2) GLOBAL admission (§5.3), (3) load the active version tenant-scoped (invalid/disabled -> `Denied`), (4) `BuildGrantAsync` (§6.4), (5) `IScriptExecutor.ExecuteAsync(request, grant, bridge, ct)`, (6) reconcile usage idempotently per `ExecutionId`, (7) raise events and set `LastRanAt`/`LastRuntimeError` (a worker crash counts as `Faulted` for that script, §5.4). Success merges `VariablesOut` and honors `StopPipeline`; anything else is `ActionResult.Fail` and the engine halts. As built, steps 2, 6 reconcile/idempotency and 7 events are missing and `RunCodeAction` decodes `code_script_id` with `OwnedIdCodec`.

**`CodeScriptId` source and tenant-scoped load (binding).** `RunCodeAction` MUST read the id from the typed, compiler-validated `CompiledStep.CodeScriptId` (`commands-pipelines.md` §4.4 H.2), never from untyped `ctx.Parameters` (which bypasses the architecture invariant that strips tenant/credential/url keys). `RunCodeActionConfig` is the authoring/storage shape only. `IScriptRunner.RunAsync` MUST re-load `CodeScript` + `CurrentVersion` via the tenant-scoped repository so another tenant's script id resolves `NOT_FOUND`. Tests T19 (arch) and T9.

### 12. Security test plan

Each test is an attack, the expected containment and an assertion that fails if the control regresses. Tests live in `server/tests/NomNomzBot.Infrastructure.Tests/CustomCode/` and `…/Sandbox/`. **No architecture tests exist anywhere in the tree**, so every "arch test asserts" clause is open.

| # | Attack | Containment |
|---|---|---|
| T1 | Jint CLR access (`clr('System.IO.File')`, `GetType()`) and code-from-string via all four dynamic-function constructors | all fail, `Faulted` |
| T2 | `while(true){}` | time budget trips near `WallClockMs`, not unbounded |
| T3 | Tight host-call loop; a loop over an import that blocks/ignores cancellation | host-call budget / wall-clock-incl-host watchdog trips before the ceiling; no permit held past grace |
| T4 | Memory bomb (`a = a.concat(a)`) | Store/worker memory cap trips, host does not OOM |
| T5 | Stack bomb | worker dies and API survives (self-host); wasm stack cap traps (SaaS) |
| T5b | A script that reliably crashes the worker, re-triggered | crash counted, script auto-disabled |
| T6 | SSRF to `169.254.169.254` via an allowlisted FQDN resolving to metadata | `Denied(EgressBlocked)` at connect |
| T6b | Second-order SSRF through an allowlisted proxy; exfil over per-call and cumulative caps | opt-in + caps deny |
| T7 | DNS rebind (public IP on check, internal on connect) | connect only to the validated IP |
| T7b | Pinned-IP connect with a cert whose SAN mismatches the FQDN | validation mandatory, cannot be weakened |
| T8 | Secret exfil via return/throw/fetch body; shipping legitimately held data past the egress cap | no secret reachable; cumulative cap holds |
| T9 / T9b | Cross-tenant `vars.read`/economy/music enumeration; PII key (`user.email`) in `ctx.Variables` | tenant-scoped only; PII absent from `ScriptInputs.Variables` |
| T10 / T11 | Disabled script in a pipeline; unknown condition before a guarded step | whole pipeline halts; guarded step does not run |
| T12 / T13 | Call without a declaration; declare a `critical` capability | `Denied(CapabilityDenied)`; `BuildGrantAsync` -> `FORBIDDEN` |
| T14 / T14b | Over-quota retry with the same `ExecutionId`; concurrent first-run race at ~0 quota | `BILLING_LIMIT`, no double count; reservation admits only what fits |
| T15, T15c, T15d | N+1 concurrent executions across tenants; slow-loris egress; multi-instance fan-out | global admission, egress semaphore + timeouts, fleet-wide distributed enforcement |
| T15b | Egress rate bypass via a second front-end | void: no `http_request` action exists (§6.3) |
| T16 | Forbidden-global / undeclared-capability at save | rejected, `CurrentVersionId` null, `Denied(VersionInvalid)` |
| T17 | Editor/Moderator without a grant calls `/code-scripts` -> 403; named `!permit` user -> 200; override below floor rejected | per D1 |
| T18 | Wasmtime `Config` is x86_64-Cranelift, Winch off, no WASI preopen, threads off | startup/arch test fails otherwise |
| T19 | Any `/code-scripts` DTO or `run_code` config declares tenant/credential/url fields | arch test fails; config has only `CodeScriptId` |
| T20 | Same source compiled twice | identical `CompiledHash`, no user code executed |
| T21 | Transpile-time DoS at save | bounded `VALIDATION_FAILED`, API survives |

#### 12.1 As-built test status (verified 2026-09-30)

| Test | Status | Evidence / gap |
|---|---|---|
| T1 | Partial | `JintScriptExecutorTests.Eval_is_blocked`, `The_function_constructor_code_from_string_is_blocked`. Missing: the other three constructors, CLR-probe scripts |
| T2 | Partial | `A_runaway_loop_is_contained`, `A_script_that_exceeds_its_wall_clock_is_timed_out` (Jint in-process) |
| T3 | Partial | `The_host_call_budget_is_enforced`, `The_production_baseline_survives_one_slow_host_call`; open: blocking-import variant, permit release |
| T4, T5, T5b | Open | no memory/stack-bomb/worker-crash test; no worker |
| T6, T6b, T7, T7b, T8 | Open | only `EgressAddressGuardTests` and `EgressSchemeHandlerTests`; no end-to-end SSRF, rebind, cert-mismatch or exfil-clamp test |
| T9 | Partial | `Storage_is_tenant_isolated_channel_b_cannot_read_channel_a`, `Tts_voice_set_is_scoped_to_the_bridges_own_tenant`; no `vars.read`/economy/music enumeration |
| T9b | Open | PII allowlist not built |
| T10 | Partial | `ScriptRunnerTests.A_disabled_script_fails_closed` + `RunCodeActionTests.A_non_success_outcome_fails_the_step`; no pipeline-level test |
| T11 | Open | engine blocks it (§10.4) but no test asserts it |
| T12 | Covered | `JintScriptExecutorTests.An_ungranted_capability_is_denied` |
| T13 | Partial | `ScriptCapabilityBrokerTests.The_catalogue_exposes_no_critical_capability`; no grant-rejects-critical test |
| T14 | Partial | `ScriptExecutionMeterTests`, `ScriptRunnerTests`; open: replayed `ExecutionId` (meter ignores it) |
| T14b, T15, T15b, T15c, T15d | Open | mechanisms not built |
| T16 | Partial | `CodeScriptServiceTests.Create_with_invalid_source_rejects_but_persists_the_version` (syntax only) |
| T17 | Open | design scenarios untested; as-built floor differs (§9.3) |
| T18, T19 | Do not exist | `WasmtimeScriptExecutorTests` has five tests, none assert `Config` invariants |
| T20 | Open | hash is a plain SHA-256 of the source, stable by construction |
| T21 | Open | no transpile exists |

### 13. Decisions

Each item is a binding design decision; the right column is the as-built state.

| # | Decision | As built |
|---|---|---|
| D1 | `code:script:author` on `management / Broadcaster(40) / critical / IsGrantableViaPermit=true` (§9.3) | **Differs:** Moderator floor, not permit-grantable, plus `custom_code` toggle. Owner question. |
| D2 | Build-time / committed-artifact TS transpile; no Roslyn (§9.4) | Not built; `CompileAsync` is a JS parse. Owner question. |
| D3 | `IScriptExecutor` Singleton (§11.1) | Not applied; Scoped. |
| D4 | SaaS microarchitectural side channels accepted; boundary stays in-process, mitigated by hardening + fast-patch SLA + timing caps | Risk acceptance for a boundary that carries no tenant code yet. |
| D5 | Self-host worker with full OS limits on day one (§5.5) | Not built. Owner question. |
| D6 | Default budgets 2000 ms / 64 host calls / 64 MiB / 8 KiB chat / 256 KiB egress / 50M fuel / 200k statements as tightenable `AppSetting` rows | 8000 ms compile-time constants (§5.1). |
| D7 | `run_code` ships only after AES-GCM+AAD crypto, encrypted `SecureValue`, fail-closed engine | **Satisfied** (§8.4). |
| D8 | Boundary types widened: byte fields `long`, `MaxEgressBytes`, `HttpEgressAllowlist.MaxRequestBytes`/`AllowRequestBody`/`AllowQuery`/method-path scoping | **Satisfied** (byte fields are `long`, columns exist). |
| D9 | `HostImportDelegate` + `IScriptHostBridge` dispatch seam | **Satisfied** (§6.4). |
| D10 | Select the executor on `CodeExecutorKind` in `AddDeploymentAdapters` | Not built. |

### 14. Implementation checklist (vertical slices)

> **Status:** built: slice 0 (boundary types), 4 (broker), 6 (runner + fail-closed `run_code`, minus PII allowlist and crash attribution), 7 (authz seed, different floor), and slice 1 for the SSRF core only. Open: the rest.

1. **Egress policy:** allowlist check in the handler, `HttpEgressAllowlist` repo, body/response/cumulative caps, timeouts and pool cap; tests T6/T6b/T7/T7b/T15c.
2. **Wasmtime adapter:** wire the JS-in-wasm engine ABI, watchdog thread (host-call cancel + permit release), per-import timeout/token plumbing, no WASI; tests T2/T3/T4/T18/T20.
3. **Jint worker:** separate process, OS limits, host-import IPC (§3.3.1); tests T2-T5b.
4. **Capability broker:** owner-approval rows for `http.fetch`; tests T8/T9/T9b/T12/T13.
5. **Meter + global admission:** reserve-then-settle, GLOBAL semaphore, distributed counters on SaaS, shared egress bucket; tests T14/T14b/T15/T15b/T15c/T15d.
6. **Runner:** PII-scrub allowlist, worker-crash auto-disable attribution; tests T9b/T10/T11/T16.
7. **Authz:** decide D1 floor; tests T17/T19.
8. **Observability:** publish the audit events, MUST-NOT-log enforcement; test T8.
9. **Transpile confinement:** committed artifact or budgeted off-API-thread transpile; test T21.

Each slice: implemented, its tests prove the containment behavior, committed.

## custom-code

Scope: the T3 code escape hatch. One `run_code` pipeline action runs an author's script inside the sandbox behind a single `IScriptExecutor` (Jint today; the Wasmtime adapter exists but is not registered, §7). The broker injects a deny-by-default, value-in/value-out `bot` facade, never a credential, URL or another tenant. Execution time is metered against per-tier quotas; scripts are immutably versioned with validate-on-save and hot-swappable active versions.

`RunCodeAction` is one more `ICommandAction` (the single canonical action contract owned by `commands-pipelines.md` §3.13). The `run_code` path is **fail-closed** (§10.4 above): an unknown/rejected/disabled script, denied capability or exceeded quota returns a failing `ActionResult` and the engine halts that run.

### 1. Entities (locked schema, owned by this subsystem)

The schema doc (`2026-06-16-database-schema.md`, H.5-H.7) is the source of truth for fields; the code is in `server/src/NomNomzBot.Domain/CustomCode/Entities/` (`CodeScript`, `CodeScriptVersion`) and `…/Domain/Platform/Entities/HttpEgressAllowlist.cs`, with EF configurations in `…/Infrastructure/Platform/Persistence/Configurations/`. Behavior worth stating:

- **`CodeScript`** (soft-delete, tenant `BroadcasterId`): unique `(BroadcasterId, Name)`; `CurrentVersionId` is the active-version pointer (hot-swap); `IsEnabled`, `LastRuntimeError`, `LastRanAt`; platform-content provenance fields (`PlatformSourceDefinitionId`, `PlatformSourceVersion`, `PlatformSourceHash`, `PlatformSourceSyncedAt`, S-ADMIN-2e) compare the installed hash to the live version to decide "untouched".
- **`CodeScriptVersion`** (append-only content, soft-delete): unique `(CodeScriptId, Version)`; `SourceCode`, `FilesJson` (multi-file project `path -> content`; a single-file save is a one-entry map), `ManifestJson` (`{ entry, kind, framework, dependencies[] }`, `dev-platform.md` §4.2), `CompiledJs`, `CompiledHash` (per-unit cache key), `ValidationStatus` (`valid|rejected|pending`), `ValidationErrorsJson`, `DeclaredCapabilitiesJson`. A version is never edited; the owner may prune a non-published version (sets `DeletedAt`, S-OWN06); the current published version cannot be deleted.
- **`HttpEgressAllowlist`** (soft-delete): unique `(BroadcasterId, Fqdn)`; `MaxResponseBytes`, `MaxRequestBytes` (default 8192, reject don't truncate), `AllowRequestBody` and `AllowQuery` (default false), `AllowedMethods` (CSV, default `GET`), `PathPrefix?`. Consumed by `Infrastructure/Egress/HttpEgressAllowlistService.cs`.
- Referenced, not owned: `PipelineStep.CodeScriptId` for `ActionType == "run_code"` (H.2), `PipelineExecution` (H.4), `TierLimit` / `UsageRecord` for `sandbox_exec_ms` (N.2/N.5, billing-owned).

### 2. Domain events

`server/src/NomNomzBot.Domain/CustomCode/Events/CodeScriptEvents.cs` defines **only two** events: `CodeScriptValidatedEvent` (after a version is persisted `valid|rejected`) and `CodeScriptVersionPublishedEvent` (when `CurrentVersionId` is repointed). **`ScriptExecutedEvent` and `ScriptExecutionDeniedEvent` do not exist** (grep over `server/src` finds none); a run's outcome is on `CodeScript.LastRanAt`/`LastRuntimeError` and the pipeline execution log. §10.1 above is the design for adding them.

### 3. Service interfaces

Contracts are in `server/src/NomNomzBot.Application/Contracts/CustomCode/` (`ScriptContracts.cs` for the executor/bridge/budget/grant/outcome types, `ICodeScriptService.cs`, `IScriptCapabilityBroker.cs`, `IScriptExecutionMeter.cs`, `IScriptRunner.cs`, `CodeScriptDtos.cs`, `TestRunContracts.cs`). Errors use the `BaseController.ResultResponse` vocabulary (`VALIDATION_FAILED`, `NOT_FOUND`, `ALREADY_EXISTS`, `FORBIDDEN`, `BILLING_LIMIT`, `RATE_LIMITED`, `FEATURE_DISABLED`). Read the signatures there; rules the code cannot state:

- **`IScriptExecutor`** (`CompileAsync`, `ExecuteAsync(request, grant, bridge, ct)`): only copied value types, a value-typed `ScriptCapabilityGrant` and an `IScriptHostBridge` cross the boundary; no `DbContext`, token, `HttpClient` or tenant context. `ScriptCapabilityGrant` is a pure value type with zero delegates, so the bridge is the only path from a guest import to host code, per execution, capability-key-gated, never crossing sandbox memory. `ExecuteAsync` never throws a sandbox escape; fail-closed outcomes are `Denied|Timeout|HostBudgetExceeded|Faulted`. `CompileAsync` never executes user code.
- **`IScriptCapabilityBroker`** builds the deny-by-default grant (declared-capability allowlist + feature flag + tier), token injected host-side (decision #4).
- **`IScriptExecutionMeter`** owns the `sandbox_exec_ms` gate. Target semantics are reserve-then-settle and idempotent per `ExecutionId` (§5.2); as built it is check-then-record.
- **`ICodeScriptService`**: tenant comes from `ICurrentTenantService`, never a DTO. `CreateAsync` compiles synchronously (valid: persists, sets `CurrentVersionId`, raises `CodeScriptValidatedEvent`; rejected: persists the rejected version for audit, leaves `CurrentVersionId` null, returns `VALIDATION_FAILED`). `CreateVersionAsync` appends and does not auto-publish unless `request.Publish`. `PublishVersionAsync` hot-swaps to a valid version (`VALIDATION_FAILED` otherwise). `DeleteVersionAsync` returns `VERSION_IS_PUBLISHED` for the current version. `SaveProjectAsync` validates the file set and manifest (entry present, safe paths, allowlisted dependencies), and only a valid compile appends a version and hot-swaps; a failure persists no version. `GetDeleteBlastRadiusAsync` counts versions and `run_code` steps that would stop (S-CONSEQ).
- **`IScriptTestRunService.RunAsync`** dry-runs the current version through the real sandbox with sample inputs: every outward or mutating effect (chat, TTS, widgets, storage writes, rewards, schedules) is captured as `CapturedEffectDto` instead of performed, reads run live, no trace (no state, chat or quota).
- **`IScriptRunner.RunAsync(codeScriptId, invocation)`** composes meter gate, version load, broker grant, executor, meter record, `LastRanAt`/`LastRuntimeError`; keeps `RunCodeAction` thin.

### 4. DTOs / contracts

Namespace `NomNomzBot.Application.Contracts.CustomCode`, app JSON is Newtonsoft, records are init-only. No inbound request carries `BroadcasterId`, a credential or a URL (the save-time validator rejects them). `ScriptResourceBudget` byte fields are `long` (§5.1). `ScriptInputs` carries only an internal guid, a display name, args and the PII-filtered `Variables` (§8.5).

### 5. Controller endpoints

`CodeScriptsController` (`server/src/NomNomzBot.Api/Controllers/V1/CodeScriptsController.cs`), route `api/v1/code-scripts`, `[Authorize]`, tenant resolved from the principal (IDOR fix #1), behind the `custom_code` feature (`FEATURE_DISABLED`). Class-level `[RequireAction("code:script:author")]` is Gate-2 for all 13 actions, reads included: `List`, `Get`, `Create`, `CreateVersion`, `ListVersions`, `DeleteVersion`, `Publish`, `GetProject`, `SaveProject`, `TestRun`, `SetEnabled`, `GetDeleteBlastRadius`, `Delete`. `Publish` and `TestRun` carry the `WriteExpensive` rate-limit policy. `GetDeleteBlastRadius` and `Delete` are `[DestructiveAction(HasCountedBlastRadius = true)]`: the confirm step must call the blast-radius route first. No endpoint runs a script.

#### 5.1 Seeded `ActionDefinitions` row

This subsystem owns the `code:script:author` seed entry in the idempotent `ActionDefinitionSeeder` (upsert on the `ActionKey` unique index); without it the resolver fails closed and every `/code-scripts` call is 403. **Design (D1):** `management` plane, level 40 / floor 40 (Broadcaster), `critical`, `IsGrantableViaPermit=true`: Broadcaster by default, delegable to a named user via `!permit @user code:script:author`, never role-tier (below-floor `ChannelActionOverride` is rejected, `roles-permissions.md` §0.2/§3.6). **As built** (`ActionDefinitionSeeder.cs:219`): `MFloor("code:script:author", Editor, Mod, DangerTier.Critical)`, the Moderator floor of §9.3 (owner question).

### 6. Pipeline actions

`RunCodeAction : ICommandAction` (`server/src/NomNomzBot.Infrastructure/CustomCode/PipelineActions/RunCodeAction.cs`), `Type = "run_code"`, config `RunCodeActionConfig(Guid CodeScriptId)` and nothing else (no tenant/credential/url; the save-time validator forbids other params, arch-test enforcement is open, T19). It builds a `ScriptInvocation`, calls `IScriptRunner.RunAsync`, and maps `Success` to `ActionResult.Success` (merge `VariablesOut`, honor `StopPipeline`) and any other outcome to `ActionResult.Failure` plus halt. It never lets a sandbox exception propagate. Registered by the `AddImplementationsOf<ICommandAction>` assembly scan (no manual line). `http.fetch` is a sandbox capability, not a pipeline action.

### 7. DI registration

See `server/src/NomNomzBot.Application/DependencyInjection.cs` and `…/Infrastructure/DependencyInjection.cs` (service, runner, broker, meter, bridge factory, repositories Scoped). The executor is `services.AddScoped<IScriptExecutor, JintScriptExecutor>()` for every deployment; nothing branches on `DeploymentProfileSnapshot.CodeExecutor`, and `WasmtimeScriptExecutor` (package reference kept in Infrastructure, engine module named by `Sandbox:WasmJsEnginePath`) is not registered. Wiring Wasmtime for SaaS is a separate slice (§11.2). Adapter rules: Jint 4.10.0 (`server/Directory.Packages.props`) = single trusted operator, resource safety only; Wasmtime 44.0.0 = real boundary, Winch and aarch64-Cranelift stay disabled, fast-patch SLA mandatory.

### 8. Dependencies

Jint 4.10.0 (BSD-2) and wasmtime-dotnet 44.0.0 (Apache-2.0 with LLVM exception) are the only owner-accepted third-party additions. Everything else is in-box or 2nd party: `System.Security.Cryptography` (SHA-256 `CompiledHash`), EF Core 10 with repository/`IUnitOfWork`, `IEventBus`, `Microsoft.Extensions.Http.Resilience` + `IHttpClientFactory`, `System.Threading.RateLimiter`, Newtonsoft.Json. No MediatR, no Roslyn.

### 9. Decisions

**Unsettled:** this section's earlier decision put TypeScript transpilation in-runtime inside the executor adapter (the TS compiler hosted on Jint/Wasmtime) with no build-time artifact. The sandbox section's D2 (§9.4 above) decides the opposite: build-time / committed artifact, with a confined-runtime fallback. Nothing is built either way (`CompileAsync` is a JS parse). Owner decision needed before the TS step is built; until then D2 is the safer, more specific design.

## widget-sdk

Status: design, **not built**. No `@nomnomzbot/widget` package, `tools/WidgetTypeGen` or `events.generated.ts` exists (checked by find, 2026-12-13). The dev-platform part below built a different, overlapping type pipeline (`/sdk/types.d.ts`, `NomNomz.on`). Unsettled: whether `@nomnomzbot/widget` is still wanted, or `NomNomz.*` replaces it. Owner decides.

Why: the reference bot has three hand-kept widget sockets, `(...args: any[])` handlers and untyped settings. The SDK gives one typed core.

Entities, compile-on-save and token serving stay in `widgets-overlays.md`. A self-authored `Source=custom` widget renders at `unverified` (strictest CSP).

### 2. In-house event vocabulary (binding)
- Form `domain.action`, lower-case, past tense, **no aliases**. Codegen checks `^[a-z]+(\.[a-z_]+)+$`.
- One row per domain event. Every platform connection feeds the same row. The payload carries `provider` (`twitch|kick|youtube|x`).
- Seed set: `chat.message`, `chat.cleared`, `viewer.followed`, `viewer.subscribed`, `viewer.gifted`, `bits.cheered`, `channel.raided`, `reward.redeemed`, `song.changed`, `supporter.tip|membership|merch|charity|any`, `goal.changed`, `poll.updated`, `prediction.updated`, `stream.started|ended`, `hypetrain.updated`, `custom.<name>`.
- A new platform adds a column, never a row. Per-platform source topics live in `automation-api.md` and the platform specs.
- Same names are the `PublicName` of `IAutomationEventRegistry` (`server/src/NomNomzBot.Application/AutomationApi/Services/IAutomationEventRegistry.cs`). Plan: add `PayloadType` to the descriptor as the codegen source.

### 3. SDK surface (`@nomnomzbot/widget`)
- `createWidget()` reads the injected manifest, self-connects, returns one `Widget`.
- Events: `on`, `once`, `off`, `on('all')`, `history(event, count)`.
- Config: `config` (live), `onConfigChange`.
- Reads: `get(resource)`, `channel` (title, game, isLive, uptime, viewerCount).
- Persist: `state.get/set` (server KV per widget).
- Media: `sound.play/stop`, `tts.speak`.
- Render: `render.emotes`, `render.template`, `format.*`.
- Act: `actions.*`, one typed method per exposed action.
- Lifecycle: `connected`, `onConnect`, `onDisconnect`.
- One socket. `get/history/state/actions` are SignalR `invoke`. The rest is push.

### 4-5. Typed map and adapters
- `events.generated.ts` is emitted from the registry, never hand-edited. A committed snapshot plus a contract test fails CI on drift (same pattern as `ApiContractTest`).
- Adapters share one instance per page: `/vue` (stable reactive store), `/react` (`WidgetProvider` plus `useWidget`), `/svelte` (store per field), vanilla (core object).

### 6. Connection and subscribe-via-handlers
- Each widget is its own SPA, served with `?widgetId=&token=`. The token is an HMAC of `widgetId` under `Channels.OverlayToken`. Rotating the channel token kills every derived widget token.
- Steps: connect to `/hubs/overlay`; subscribe at runtime to exactly the events with an `on()` handler (last handler off = unsubscribe); reconnect with backoff and re-subscribe.
- `Widget.EventSubscriptions` is a dashboard hint, not the gate.
- Code: `server/src/NomNomzBot.Api/Hubs/OverlayHub.cs` has `Subscribe(widgetId, events)` and `InvokeAction`. Not yet built: `GetResource`, `GetHistory`, `StateGet`, `StateSet`.

### 7. Config injection
One manifest, `window.__NOMNOMZ__ = { widgetId, name, version, settings, hubUrl, token }`, typed to the widget's settings schema. `WidgetSettingsChanged` updates `config` in place.

### 8. Actions obey the owner's IAM
A widget is the owner's own code and acts as the owner. Every `actions.*` call is checked against the owner's Gate-2 permissions (`roles-permissions.md`), as if done from the dashboard. No per-widget grants. The per-widget token is the only credential.

### 9. Now-playing position
Payload `{ title, artist, durationMs, positionMs, isPlaying, serverTime }`. The widget extrapolates `positionMs + (now - receivedAt)` in a local animation loop. Pause freezes the anchor. Resume or seek re-anchors. `serverTime` corrects clock offset. Polling surfaces re-anchor on each poll. The SDK owns this loop in a `nowPlaying` helper.

### 10-11. Authoring and build order
- Dashboard editor is the primary path. `create-nomnomz-widget` CLI is dev tooling only. Both stamp identical templates.
- Order: (1) `PayloadType` plus `domain.action` rename of every descriptor, (2) `WidgetTypeGen` in CI, (3) core package, (4) adapters, (5) hub extensions plus token derivation, (6) first-party widgets rebuilt on the SDK, (7) CLI.

### 12. Decisions
Decision: types generated from the backend contract and drift-guarded. Decision: published versioned package `@nomnomzbot/widget`. Decision: `domain.action`, no aliases. Decision: runtime subscribe from handlers. Decision: actions use owner IAM only; CSP tier still applies to rendering. Decision: now-playing anchor plus extrapolation. Decision: editor primary, CLI secondary. (spec decisions, 2026-07)

## dev-platform

Decided (owner, 2026-08-22): expose all events with a PII projection, fully type-safe. Directive from the Bamo call: Streamer.bot users resort to hacks because it starves them of information and events. This part unifies `custom-code`, the sandbox, `widgets-overlays.md` and `automation-api.md`.

Phase status: phases 1-4 **built**. Phases 5-6 **open**.

| Phase | What | Status | Code |
|---|---|---|---|
| 1 | Event catalog by reflection, `/sdk/types.d.ts`, `/sdk/event-catalog` | Built | `Infrastructure/DevPlatform/EventCatalog.cs`, `Domain/Platform/EventAttribute.cs`, `Api/Controllers/V1/SdkController.cs` |
| 2 | `NomNomz.api.*` typed SDK plus batteries over the existing broker | Built. `vars.read`, `vars.write`, `args.get` are retired: use `bot.getVar`, `bot.setVar`, `bot.args` | `ScriptHostBridge` |
| 3 | Multi-file model plus esbuild temp-dir build (`FilesJson` + `ManifestJson`, both migration sets) | Built | `CodeScriptVersion`, `WidgetVersion` |
| 4 | Typed editor (CodeMirror 6 plus `@typescript/vfs`, project explorer) | Built | dashboard |
| 5 | Scripted games, unified fork flow, JS twins of first-party games | Open | none |
| 6 | QuickJS-in-WASM module for Wasmtime JS dispatch (SaaS) | Open | none |

### 1. Keystone: one event catalog
- Before: six unreconciled surfaces (domain bus by CLR type, automation registry, `WidgetEventDto`, `game.*`, `custom.<source>`, outbound webhooks).
- Decision: the catalog is **reflected from the C# event records**. No hand-written TS, no mirror record, no per-event projection method.
- Attributes are the only manual input: class-level `[Event(wireName, Visibility)]`, `[Pii]` (kept for Broadcaster and above, stripped from Public), `[NotExposed]` (never leaves the server).
- Safe default tier is `Broadcaster`. An event is visible to viewer-facing widgets only after `[Event(Public)]`.
- Wire name defaults to a convention from the type name. A duplicate name or type fails startup.
- The six surfaces become views over the catalog: overlay filter = tier at or above Public, webhooks = a tier subset, `game.*` and `custom.*` discovered like any event.
- Codegen is `System.Reflection`, **not Roslyn** (project rule). It writes `nnz.d.ts` and a JSON Schema per payload. Served live at `GET /api/v1/sdk/types.d.ts?context=widget|script`.

### 2. Typed event system
- Decision: copy the `nomercy-player-core` `IEventBus<E>` shape: `on/once/off/emit<K extends keyof E>`, one generated `NnzEventMap`.
- Cancellable events use `BeforeEvent<T>` with `prevent(reason)`. Which events cancel is a per-descriptor flag.
- The widget `.d.ts` holds Public events only. A broadcaster script's `.d.ts` also holds Moderator and Broadcaster events (`?context=`).
- Decision: transport unchanged. Widgets keep the null-origin iframe postMessage bridge. Scripts keep the capability-broker host bridge.

### 3. Typed API SDK
- `NomNomz.api.*` (`chat.send`, `user.get`, `currency.add`, `http.get`, `music.nowPlaying`) maps 1:1 to broker catalogue keys. A method appears in a context's types only if that context can be granted it.
- Batteries `NomNomz.units|math|time|str|json|random` are pure JS in the sandbox bootstrap. No host call, no budget cost. Seed set comes from the Bamo pain-point list (owner to supply). Confirmed floor: unit conversion, date math, string and number format.
- `nnz.store` is a per-channel, per-artifact KV.
- The broker is built: closed capability catalogue, floor tiers, `custom_code` flag, deny-by-default. See the sandbox part.

### 4. Multi-file project
- Manifest `nnz.manifest.json`: `{ entry, kind: widget|game|script, framework, dependencies }`. Files in `src/`.
- Two builders, one esbuild toolchain. Client: esbuild-wasm in the browser for instant checks and preview. Server: **rebuilds on publish**. A client bundle is never trusted. The server writes the file set to a temp dir, runs esbuild from the `entry`, deletes the dir.
- Decision: dependencies are an allowlist, never npm. The allowlist grows by owner decision.
- Compile parse-checks at save and runs TS diagnostics across the project.

### 5. Editor
- Decision: stay on CodeMirror 6, add `@typescript/vfs` for completion and diagnostics against `nnz.d.ts`. The language-service worker is served same-origin by the bot, which avoids the worker-CORS failure that reverted Monaco.
- Live preview bundles client-side and hot-reloads. The server rebuild runs only on publish.
- Dashboard side consumes the generated `.d.ts` and the build endpoints. Catalog, codegen, broker and build are server side.

### 6. Forkable library
- Widgets fork today: `WidgetService.CreateAsync` clones gallery or installed source into a detached per-channel widget (`Source=custom`).
- Games are compiled C# (`ILiveGame`: Crash, Drop, Heist, Raffle). Their rules cannot be forked. **Open (phase 5).**
- Decision: add a `ScriptedGame` implementation of `ILiveGame` that delegates `onJoin/onTick/onResolve` to a sandboxed script. The engine, runner and economy stay (`LiveGameEngine`, `LiveGameRunner`).
- Decision: first-party games get JS twins in the gallery. C# built-ins stay until parity is proven.
- Decision: one fork verb for widget, game and script. Community submissions keep the GitHub-pinned review pipeline.

### 7. Security
The isolation boundary is done. Do not touch it. Jint and Wasmtime executors, save-time capability scan, deny-by-default grants and budgets stay. Tier gating applies at grant time, not only in the types. `NomNomz.api.http` uses the SSRF egress client.

### 8. REST surface
Built: `GET /api/v1/sdk/types.d.ts` and `GET /api/v1/sdk/event-catalog` (`sdk:read`); `GET/PUT /api/v1/code-scripts/{id}/project` (`code:script:author`); `GET/PUT channels/{id}/widgets/{wid}/project` (`widget:read|write`); `POST …/widgets/{wid}/compile` (`widget:compile`); `POST …/widgets/clone` (`widget:write`).
Not built (phase 5): `channels/{id}/games` (GET/POST), `…/games/{gid}/files` (GET/PUT), `channels/{id}/{kind}/{id}/fork` and `…/build` (POST).
Single-source endpoints were migrated in place: `SourceCode` became `FilesJson` + `ManifestJson`.

