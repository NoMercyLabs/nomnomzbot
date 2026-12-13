# Decisions, design notes and finished plans

> Merged on 2026-12-13 from 11 files. Dated design notes, decisions, owner questions, roadmap and earlier plans. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bfb5d30f2`.

Sources:

- `design/2026-06-16-decisions-resolved.md` (2026-10-05)
- `design/OWNER-QUESTIONS-2026-09-30.md` (2026-09-30)
- `design/decisions/youtube-without-oauth-or-key.md` (2026-10-19)
- `design/requests/2026-11-17-music-favorites-sponsorblock-crossfade.md` (2026-11-17)
- `design/2026-11-05-shared-game-platform.md` (2026-11-05)
- `design/ROADMAP.md` (2026-10-28)
- `design/BUILD-TODO.md` (2026-09-30)
- `design/EXECUTION-PROMPT.md` (2026-09-30)
- `design/2026-06-18-implementation-workflow.md` (2026-07-03)
- `design/OVERLAY-AND-DROP-FIX-PLAN.md` (2026-11-28)
- `design/youtube-verification-film.md` (2026-11-13)

<!-- merged-from: design/2026-06-16-decisions-resolved.md | last change 2026-10-05 -->

# Design Decisions — Resolved

Source: the 10 "Open tensions for owner sign-off" in
`2026-06-16-stack-and-dependencies.md` §5, now resolved into binding decisions.

**Status of every item below: `RESOLVED — final binding decision`.** Every numbered item is a settled,
authoritative decision for the project. There is nothing pending, open, or deferred here; where an item
names a prerequisite, that prerequisite is a hard ordering **dependency**, not a deferral.

Provenance: items 1, 2, 6, 3, 9 were decided directly by the owner (carried in verbatim). Items
4, 5, 7, 8, 10 follow project convention and best practice. Each carries a one-line rationale.

---

## 1. Distributed rate limiting (SaaS) — tension #1

**DECISION:** Adopt a **profile-adapter rate limiter** behind one `IRateLimiterPartitionStore` abstraction (`RedisRateLimiterPartitionStore` / `InMemoryRateLimiterPartitionStore`):
**SaaS = Redis-backed distributed limiter** (custom glue over the already-present StackExchange.Redis);
**self-host/lite = in-box ASP.NET Core `RateLimiter`, in-memory** (per-instance is correct for single-node).
Rationale: closes the N× brute-force/auth-protection correctness gap on multi-node SaaS without forcing a
Redis dependency onto the zero-dep lite profile. Limit tiers are governed by PRODUCT-ALIGNMENT D11.

## 2. Jint is not a security boundary — tension #2

**DECISION:** **Lite = single-trusted-operator only.** Jint stays the lite
executor; the instant the lite profile becomes multi-user/shared it is unsafe and must move to
Wasmtime + per-tenant process isolation. Committed: **Jint (self-host) + Wasmtime x86_64-Cranelift (SaaS)
behind one `IScriptExecutor`.**
Rationale: Jint's resource-safety threat model only holds for a single trusted operator; the profile split
keeps the no-native-deps no-Docker self-host while giving SaaS a real isolation boundary.

## 3. OpenIddict bus-factor vs. running an issuer at all — tension #3

**DECISION:** **OIDC issuer = OpenIddict, FEATURE-GATED** — stood up *only* when
federation or multi-user-dashboard SSO is enabled. **Basic single-user self-host = JWT (resource-server)
only, no issuer, no authorize/token/JWKS surface.**
Rationale: avoids hand-rolling the auth protocol where an issuer is genuinely needed, while keeping the
attack surface and the maintainer dependency out of the common single-user path entirely.

## 4. HS256 → asymmetric migration blocks federation — tension #4

**DECISION:** **The HS256 → RS256/ES256 signing migration is a hard DEPENDENCY of any federation/SSO
work** (migrate token issuance to `JsonWebTokenHandler` 8.19.1 with asymmetric keys; publish JWKS).
Federation is gated on this and does not start before it.
Rationale: HS256 is unfederatable (sharing the secret = sharing signing power); there is no JWKS/SSO key
path until signing is asymmetric, so this is a hard ordering constraint, not a preference.

## 5. StackExchange.Redis 3.0 RESP2→RESP3 default flip — tension #5

**DECISION:** **Stay pinned at 2.13.17.** Do not adopt the 3.x line until it bakes; any later bump
requires an explicit reply-shape audit (array→map changes) before merge.
Rationale: the 3.0 default flip changes some reply shapes; holding avoids silent breakage in HybridCache
L2, the SignalR backplane, and the run-once lock for zero current benefit.

## 6. Wasmtime escape class is recurring — tension #6

**DECISION:** **An advisory-subscription + fast-patch SLA for the SaaS edge is MANDATORY.**
Run **only x86_64-Cranelift**; never enable Winch or aarch64-Cranelift. Keep the
compensating controls (host-call budget, wall-clock watchdog, WIT value-in/value-out, fail-closed unknown
action/condition, SSRF egress allowlist).
Rationale: x86_64-Cranelift dodged the April-2026 *Critical* escapes but is not advisory-free
(CVE-2026-24116, CVE-2026-34944) and compiler-miscompilation escapes are inherent — patch latency is a live
operational risk, so the SLA is a hard requirement.

## 7. Logging — tension #7

**DECISION (as built, re-affirmed 2026-08-22):** **Serilog stays** (`Serilog.AspNetCore` + console
sink; `Program.cs` `UseSerilog`). The earlier "drop Serilog, console-only via `AddConsole()`" line was
never implemented and is withdrawn. Lite profile: console output, tail-able/redirectable; no custom file
provider (YAGNI).

## 8. Multi-instance double-fire is latent today — tension #8

**DECISION:** **`IRunOnceGuard` (no-op on lite, `pg_try_advisory_lock` /
DistributedLock.Postgres on SaaS) is a hard DEPENDENCY of any multi-instance SaaS deploy.** Single-instance
deploys are safe without it; multi-instance is gated on it shipping.
Rationale: current `BackgroundService`s (stream poll, token refresh, timers) will duplicate on multi-node
SaaS; making the guard a release gate prevents shipping the latent double-fire.

## 9. DataProtection CVE-2026-40372 remediation — tension #9

**DECISION:** **Pin DataProtection ≥ 10.0.7 on all profiles.** **Persist the key ring
to the database** (shared across instances) and **rotate it on every deploy.** SaaS-on-Linux is the exposed
config (pin + rotation mandatory); a Windows self-host lite is not primary-affected (pin defensively;
rotation only if exposed).
Rationale: a version bump alone leaves forged-eligible tokens valid until rotation; DB-backed key ring +
deploy-time rotation closes the window for the affected Linux/non-Windows SaaS edge.

## 10. Crypto-shred completeness — tension #10

**DECISION:** **O(1) crypto-shred is the committed erasure for the `[PII-shred]` ciphertext path.**
Row-level scrub + one-subject-per-event enforcement is committed scheduled work and is a hard DEPENDENCY
of the plaintext and multi-subject paths — the ciphertext path ships on O(1) DEK-destroy without waiting
for it. Plaintext snapshot columns (`[PII-scrub]`) and multi-subject events (gift sub, raid) get explicit
row-level erasure and a one-subject-per-event invariant under that scheduled work.
Rationale: O(1) DEK-destroy erasure genuinely holds for `[PII-shred]` ciphertext; plaintext snapshots and
multi-subject events need row-level handling, which is real but separable work — it gates only those paths,
not the vault rebuild.

---

## Summary of decisions

| # | Tension | Decision | Source |
|---|---------|----------|--------|
| 1 | SaaS distributed rate limiting | Profile adapter: Redis limiter (SaaS) / in-box in-memory (lite) | owner |
| 2 | Jint not a security boundary | Lite = single-operator; Jint+Wasmtime, one `IScriptExecutor` | owner |
| 3 | OIDC issuer | OpenIddict, feature-gated (federation/SSO only); else JWT-only | owner |
| 4 | HS256 → asymmetric | RS256/ES256 migration is a dependency of federation | best practice |
| 5 | StackExchange.Redis 3.0 | Stay on 2.13.17 until 3.x bakes; audit before bump | best practice |
| 6 | Wasmtime escape class | Advisory-sub + fast-patch SLA mandatory; x86_64-Cranelift only | owner |
| 7 | No file logging | Console-only for lite; no custom file provider (YAGNI) | best practice |
| 8 | Multi-instance double-fire | `IRunOnceGuard` is a dependency of multi-instance SaaS deploy | best practice |
| 9 | DataProtection CVE-2026-40372 | Pin ≥10.0.7 all profiles; DB key ring; rotate on deploy | owner |
| 10 | Crypto-shred completeness | Ciphertext O(1) committed; row-level scrub gates plaintext/multi-subject | best practice |

---

## Seams resolved — binding

Six cross-subsystem ownership/aliasing seams in the interface-spec set are resolved as targeted edits (one canonical owner per seam; other specs reference it). These ownership assignments are final.

- **A1 — CryptoKey DEK lifecycle → owner `gdpr-crypto.md`.** Canonical `ISubjectKeyService` / `IFieldCipher` / `IKeyVault` / `IKdf`; `identity-auth.md` + `event-store.md` now reference them and dropped `ICryptoKeyService.ShredAsync` / `ICryptoShredService` / standalone `IEncryptionService`.
- **A2 — Plane-C IAM authorization → owner `roles-permissions.md`.** Canonical `IPlatformIamService.AuthorizePlatformAsync` (authorize + audit in one call); `stream-admin.md` dropped the split public `IIamAuthorizationService`, kept `IIamAuditWriter` only as the internal audit sink.
- **A3 — `IScriptExecutor` → owner `custom-code.md`.** Canonical `Runtime` / `CompileAsync` / `ExecuteAsync(request, grant, ct)→Result<ScriptExecutionOutcomeResult>`; `platform-conventions.md` §3.9 cites it (kept `CodeExecutorKind` and `ScriptRuntimeKind` as two intentional enums).
- **B4 — `TtsApprovalQueueEntry` → owner `tts.md`.** Added to the LOCKED schema as Domain P **P.1a** (tenant-scoped, UUIDv7 PK, status enum, soft-delete) + changelog; `tts.md` references the real table.
- **B5 — `Channels.SongRequestPageToken` → owner `music-sr.md`.** Added `string(64) Null Unique` rotatable column to LOCKED schema A.2 + changelog; `music-sr.md` uses it and dropped the fallback table.
- **G10 — `ICommandAction` contract → owner `commands-pipelines.md` §3.13.** One canonical contract (`Type`/`Category`/`Description`/`ExecuteAsync(ActionContext, ct)`); economy/stream-admin/moderation/custom-code retargeted off the divergent Infrastructure shape, the rest carry an explicit reference.

---

## Owner gaps resolved — binding

The 12 cross-spec/schema **subsystem-readiness** owner gaps from `spec/_READINESS.md` (distinct from the 6 interface seams above) are resolved by targeted edits — one canonical owner/shape per gap, re-verified to resolve against the spec files and the locked schema. All flip the 6 previously-blocked subsystems to Ready and the overall verdict to **implementable**. These resolutions are final.

1. **roles-permissions — `IamPrincipal` provisioning.** Added `IPlatformIamService.CreatePrincipalAsync(actingPrincipalId, CreatePrincipalRequest, ct) → Result<IamPrincipalDto>` (`roles-permissions.md` §3). Principals are created through this gated call, not silently seeded.
2. **twitch-helix — diagnostics authz mechanism.** Dropped the non-existent `[RequireManagementRole]`; gate moved to the service body via `AuthorizeActionAsync("twitch:diagnostics:read")`; new seed row `twitch:diagnostics:read` (`management`, Moderator 10, read-only). Matches the per-action ladder used everywhere.
3. **twitch-eventsub — transport enum collision.** Kept two enums: `EventSubTransportKind { WebSocket, Conduit, Webhook }` (wire DTO, owned in eventsub) vs `EventSubTransportMode { WebSocket, ConduitWebhook }` (deployment-profile selector, platform-conventions). Disambiguation note added; SaaS `ConduitWebhook` drives both `Conduit` and `Webhook` wire kinds.
4. **twitch-eventsub — journal-append owner.** Single-owned by event-store's `IEventJournal.AppendAsync` + `ITenantSequenceAllocator`; the local `IEventJournalWriter` was removed. The eventsub dispatcher journals through event-store.
5. **commands-pipelines — `BuiltinCommandContext`.** Defined: `record BuiltinCommandContext(Guid BroadcasterId, Guid TriggeringUserId, CommunityRole TriggeringUserRole, …)` (§3). Every built-in `ExecuteAsync` binds it.
6. **custom-code — domain-event base.** Events inherit the canonical `DomainEventBase`; `BroadcasterId` is the base-supplied `Guid` (locked UUIDv7 key, platform-conventions §2.0), not redeclared per-event. Binds to the bus contract.
7. **custom-code — `code:script:author` plane vs floor.** Resolved to `Plane=management` (where Broadcaster 40 actually exists), `FloorLevel=40 (Broadcaster)`, `FloorTier=critical`; custom-code §5.1 owns the seed insertion point. **(Plane change — final: the T3 custom-code escape-hatch is re-planed `community`→`management`.)**
8. **tts — client-edge dispatch surface.** Added `IOverlayClient.TtsSpeak(TtsSpeakPayload)` + `TtsSpeakPayload`/`TtsSpeakOptions` DTOs to widgets-overlays §7 (the `IOverlayClient` owner). tts dispatch consumes them — the pushed utterance carries the bot-synthesized `AudioUrl` per segment; the surface plays it. No browser voice (retired 2026-10-05).
9. **federation-oidc — `EventJournal.Source=federation`.** Extended the LOCKED schema O.1 enum with `federation` (+ changelog). Federated events are first-class, distinct from `eventsub|domain|kick|youtube|import`.
10. **federation-oidc — envelope→typed-event mapping.** Added `IFederationInboundTranslator.TranslateAndApplyAsync` (§3.6) deserializing `FederationEventEnvelope.PayloadJson` by `FederatedEventType` (`moderation.ban.shared`→`SharedChatBanIssuedEvent`) and invoking moderation's `ISharedBanService.ApplyInboundSharedBanAsync`. Fails closed on unknown type/schema.
11. **federation-oidc — `Origin` value conflict.** Settled on `Origin=federation` for the cross-instance inbound apply (distinct from Twitch-native same-instance `Origin=shared_chat`). The stale `origin=shared_chat` on `ApplyInboundSharedBanAsync` in `moderation.md` §3 was corrected inline to `origin=federation`.
12. **federation-oidc — shared-chat-session precondition.** Declared at the owning method: `ApplyInboundSharedBanAsync` verifies an active shared-chat session (`SharedChatSessionId` carried on `SharedChatBanIssuedEvent`) and enforces the predicate itself — "not by the caller" (`moderation.md` §3).

---

<!-- merged-from: design/OWNER-QUESTIONS-2026-09-30.md | last change 2026-09-30 -->

# Owner questions from the 2026-09-30 documentation realignment

The realignment workflow (82 agents, every doc, rule, skill, script and memory file checked against the code) fixed 668 verified factual problems. These questions were held back because each one is a product or policy choice, not a fact. Each has the options and a recommendation. Answer by number; answered questions get deleted from this file.

## 1. Sleak rule wording in CLAUDE.md

CLAUDE.md says Sleak's 'three core rules' are one primary action per group, concentric radius and scarce accent. The vendored Sleak SKILL.md lists its core rules as concentric radius, section eyebrows (max one per page) and intentional/scarce accent. The audit wanted to rewrite the bullet and to add a new policy: role-gated actions stay disabled-with-reason, and Sleak's avoid-disabled advice applies to form validation only. The same text was proposed for scoped-rules design-system-shadcn, dispatch-a-builder item 4 and build-app house rules.

**Options:**
- Keep your three rules as project rules, and add section eyebrows as Sleak's third core rule. Attribute 'one primary action per group' to the project, derived from Sleak.
- Keep the bullet exactly as written.
- Adopt the full rewrite, including the disabled-with-reason policy.

**Recommendation:** The first option: attribute rules correctly, add eyebrows, keep your three rules. Decide the disabled-button policy separately.

## 2. NoMercyBot rule vs legacy-import references

CLAUDE.md says 'there is no NoMercyBot left in code or specs'. The code legitimately references %LOCALAPPDATA%\NoMercyBot (DefaultLegacyDatabaseLocator, the legacy import source). Comments cite legacy NoMercyBot.* class names, and NoMercyBot.Api.http is a dead template (removed in this plan).

**Options:**
- Add a carve-out: references to the OLD bot as an import source or history are allowed and are not a reintroduction.
- Keep the rule strict and rename or strip the comments (the import path must stay, since it is the old bot's real folder).

**Recommendation:** Add the carve-out. The import path cannot change, and the rule is about namespaces, assemblies and projects.

## 3. aitm vs Grimora

aitm-setup.md is a HARD memory: 'aitm is mandatory; run it FIRST in every session', and C:/Projects/aitm/bin-cli still exists. The audit claimed aitm is retired and wanted to rewrite the aitm references to Grimora in CLAUDE-adjacent docs, spec-editor.md, EXECUTION-PROMPT, ROADMAP, implementation-workflow and several memories. CLAUDE.md already says Grimora indexes the reference docs, and Grimora exposes brain_stage/brain_flush tools.

**Options:**
- aitm is retired and Grimora replaces it: rewrite the HARD memory and all references.
- Both stay: aitm CLI for mem/recall, Grimora for docs.
- aitm stays mandatory; leave the references.

**Recommendation:** Confirm which one you actually use now. If Grimora replaced aitm, the HARD memory must be rewritten first, because today it tells every session to run a tool the docs call retired.

## 4. Track & Team section in CLAUDE.md

The audit wanted to cut the pre-campaign Team & Track section and the Handoff subsection down to a 3-line stub, and to shorten the Critical Rules bullet. CLAUDE.md says the section 'stays on the books below and resumes when the campaign ends'. This plan only annotates Git Conventions line 161 and the scoped-rules entries as suspended.

**Options:**
- Keep the full section as written (it resumes after the campaign).
- Move the pre-campaign text to a separate doc and leave a pointer.

**Recommendation:** Keep it. It is your explicit resume-later rule, and the D7 annotation already stops it from misleading agents.

## 5. CI and local test policy

CLAUDE.md CI Gate: run the full suite before EVERY commit and block on `gh run watch --exit-status` after EVERY push. The frontend clause names only jvmTest. Memory (HARD, 2026-09-24/26) says: CI/deploy run in the background and only warn; push in milestone batches; use the watch-ci skill; run only the touched test projects locally; also run compileKotlinWasmJs. EXECUTION-PROMPT line 13 says 'NO pushes, NO CI'.

**Options:**
- A: Newest memory wins. Per commit run slice-check; run verify-tree at checkpoints; push validated batches in the background via push-and-watch.ps1; fix red immediately; add compileKotlinWasmJs to the frontend gate. Rewrite CLAUDE.md CI Gate, watch-ci, build-server, scoped-rules and EXECUTION-PROMPT to match.
- B: Keep CLAUDE.md as written and delete the conflicting memories.
- C: Hybrid: background watch, full suite before every push.

**Recommendation:** A. It is your latest instruction and matches the scripts. Master still never stays red.

## 6. Commit sign-off (-s)

Memory always-sign-off-commits (HARD) and commit-a-slice say every commit uses -s. Recent commits are unsigned. The prepare-commit-msg net is bypassed by core.hooksPath=.githooks.

**Options:**
- Keep the rule and enforce it with a hook in .githooks/, plus a CLAUDE.md line.
- Drop the rule and delete the memory.

**Recommendation:** Keep and enforce it via .githooks/.

## 7. License header on EF migrations

CLAUDE.md requires the header on every source file. Several hundred generated migration, Designer and snapshot files carry only // <auto-generated />.

**Options:**
- Exempt generated migrations (IDE0073 none for the Migrations folders).
- Require it and backfill.

**Recommendation:** Exempt them.

## 8. Portable hooks and tracked settings.local.json

scoped-rules checks use absolute owner-machine paths (C:/Projects/NoMercy/.claude/scripts, the main-checkout RULES_REGISTRY/RULES_CLAUDE_MD). A gate run from a worktree therefore checks the main checkout. .claude/settings.local.json is tracked.

**Options:**
- Make them portable ($CLAUDE_PROJECT_DIR-relative), untrack settings.local.json, ship .claude/settings.json.
- Keep them machine-local.

**Recommendation:** Make them portable.

## 9. PRODUCT-ALIGNMENT D3 wording

D3 says 'Posting tweets/clips is a later announcement-target feature, not now', which is deferred framing that D9 forbids. The audit wanted: 'not in scope; recorded in the tracker as an idea (D8)'. D3 is your decision text in the binding file.

**Options:**
- Reword as 'not in scope; tracker idea'.
- Reword as a decided slice.
- Leave as is.

**Recommendation:** Reword to 'not in scope; tracker idea'. It keeps D3's meaning and satisfies D9.

## 10. LeadModerator display name, glossary and app rename

Code renamed SuperMod to LeadModerator (f5c079052). The Kotlin enum and strings still say SuperMod / 'Super Mod'. The audit wanted a glossary row in PRODUCT-ALIGNMENT (LeadModerator, display 'Lead Moderator', ladder Moderator < LeadModerator < Editor < Broadcaster) and the app rename slice S-LEADMOD-APP-RENAME.

**Options:**
- Confirm 'Lead Moderator' everywhere: add the glossary row and run the app rename.
- Keep 'Super Mod' as the user-facing label.

**Recommendation:** Confirm 'Lead Moderator'.

## 11. Is the database schema LOCKED or extendable

2026-06-16-database-schema.md says 'STATUS: LOCKED' and spec-editor enforces changelog lines. Memory (HARD) says 'schema not locked, extend freely'.

**Options:**
- Extendable: 'design baseline; code is truth for built tables'.
- Locked.

**Recommendation:** Extendable, with the new Implementation status table.

## 12. Data-access rule: repositories vs IApplicationDbContext

Five docs say 'Repository + IUnitOfWork, no raw DbContext'. Hundreds of Infrastructure files and 16 controllers inject IApplicationDbContext.

**Options:**
- Bless reality for services; one slice for the controllers.
- Keep the strict rule and add a repository layer.

**Recommendation:** Bless reality for services and add one controller slice.

## 13. docs/bot-capabilities.md: retire or maintain

A third capability inventory with a stale 'not built' list, stale hub events and the retired SuperMod term. The fix-up edits were deferred to this answer.

**Options:**
- Retire it (git rm; point at FEATURES.md).
- Maintain it and apply the fix-up edits (drop counts, delete section 14, update the hub table, LeadModerator, pipeline counts).

**Recommendation:** Retire it.

## 14. Channel model in schema and code (D1)

D1 is one Channel with many PlatformConnections. Code keeps Channel.Provider/ExternalChannelId, and a Channel.cs comment says other platforms are 'a separate Channel row'.

**Options:**
- Add a slice to drop Channel.Provider/ExternalChannelId, and fix the comment now.
- Keep Provider as a 'first platform' marker and fix only the comment.

**Recommendation:** Add the slice after S019 and fix the comment now.

## 15. jsonb portability strategy

The docs ban jsonb behind a gate that does not exist. About 20 configs use jsonb, and ProviderCompatibilityExtensions handles SQLite.

**Options:**
- Bless the shim.
- Enforce the ban.

**Recommendation:** Bless the shim.

## 16. Legacy tables still live

The schema doc calls several tables 'replaced' but they are still mapped. Appendix items G2, G3 and C4 were never applied.

**Options:**
- Keep/fold/drop per table; retire only ChannelSubscription and Permission now.
- Fold all of them.

**Recommendation:** The first option.

## 17. Song-request target model: build or cut

The relational queue, raffle, bands, allowances, trust gate and sequencer are specced but unbuilt. Shipped: one-in-flight Add-to-Queue.

**Options:**
- Build as specced.
- Cut to shipped.
- Hybrid: bump band + PerStreamLimit.

**Recommendation:** Hybrid; the sequencer goes to the tracker as an idea.

## 18. YouTube song requests without a player

YouTubeMusicProvider accepts requests, but they never play.

**Options:**
- Refuse YouTube requests until a player exists.
- Build the IFrame player driver.

**Recommendation:** Refuse now, then build the player as its own slice.

## 19. Trust scoring configurability and PendingLimits keys

The spec has fixed weights; shipped TrustPolicy weights are editable. The subscriber keys differ between docs.

**Options:**
- Adopt shipped TrustPolicy + a single subscriber key.
- Revert to fixed weights + tiered keys.

**Recommendation:** The first option.

## 20. Music action floors

The spec floors differ from the seeds for music:config:write, library:write, token:read and control:write.

**Options:**
- Align the docs to the seeds.
- Align the seeds to the spec.

**Recommendation:** Align the docs to the seeds (per 609ae0fc2).

## 21. Platform-authored ('system') widget architecture

The plan parks a 'global system widget, config-only' initiative. What shipped is a per-channel copy + reset-to-default.

**Options:**
- Delete the initiative.
- Rewrite it as a decided slice.

**Recommendation:** Delete it.

## 22. D9 deferred items to decide or delete

Deferred framing remains in many docs, which D9 forbids:
- Plan: fire-bar parity, per-locale tone, S035 backplane, S040 cooldown write-through, S082.
- ROADMAP 'Deferred by explicit decision' items.
- commands-pipelines: Cronos, channel.views, economy tokens.
- event-store section 9.1.
- discord: tiered ping.
- federation: reserved handlers.
- gdpr-crypto items.
- scaling-qos section 8.3.
- chat-decoration: 7TV live sync.
- frontend.md: 'mobile later'.
- deployment-distribution: SaaS phases 2-3.
- frontend-ia: Templates page and 'Global search (later)' wording, if present.

**Options:**
- Decide each one as recommended.
- Turn every item into a slice.

**Recommendation:** As in the original plan's list, plus: global search becomes a tracker idea, not a spec line.

## 23. Backend libraries: logging, testing, serializer, dead references (incl. decisions-resolved Decision 7)

The stack doc binds OTel, the FluentAssertions removal, xunit.v3 and STJ-only. Code uses Serilog + file sink, FluentAssertions 8, xunit 2 and Newtonsoft. decisions-resolved Decision 7 describes logging in a self-contradicting way; the audit wanted it rewritten to 'Serilog + 30-day rolling file sink'.

**Options:**
- Bless the shipped stack, rewrite Decision 7 to match, swap only FluentAssertions → AwesomeAssertions, and delete the dead FluentValidation and Mapster references.
- Execute the stack doc fully.

**Recommendation:** The first option.

## 24. Unbuilt infrastructure decisions

HybridCache, OTel, MessagePack/backplane, KMS, Garnet, DistributedLock, Cronos, Testcontainers, OpenIddict and a DataProtection key ring are all specced but not built. StackExchange.Redis is pinned but resolves transitively.

**Options:**
- Mark them 'not built by decision'; pin Redis explicitly.
- Queue them as slices.

**Recommendation:** The first option.

## 25. Error contract: RFC 9457 vs envelope

The docs say ProblemDetails; the shipped contract is the {status, message, code, args} envelope.

**Options:**
- Keep the envelope.
- Move to RFC 9457.

**Recommendation:** Keep the envelope.

## 26. GDPR erasure of platform user ids

The docs say erasure hashes the platform id. ErasureService keeps TwitchUserId and ProviderUserId.

**Options:**
- Implement it (with the moderation carve-out).
- Amend the docs.

**Recommendation:** Implement it with the moderation carve-out.

## 27. Retention wording

The doc says 'nothing is removed on a timer'; code prunes telemetry.

**Options:**
- Reword.
- Remove the bounds.

**Recommendation:** Reword.

## 28. Channel deletion after the 30-day window

The UI promises 'unrecoverable' after 30 days, but no purge job exists.

**Options:**
- Build a purge job.
- Reword the dialog.

**Recommendation:** Reword now; decide the purge together with erasure.

## 29. Lawful basis for D4 free viewer accounts

No basis row for viewer accounts.

**Options:**
- Consent + contract via ToS.
- Legitimate interest.

**Recommendation:** Consent + contract via ToS.

## 30. Desktop token custody

The spec says OS keychain; shipped is an AES-GCM file vault with a key file beside it on desktop, and memory-only + HttpOnly cookie on web.

**Options:**
- Bless the shipped custody.
- Build OS-keychain custody as a slice.

**Recommendation:** Fix the web wording now; OS keychain as a slice.

## 31. D12 impersonation on self-host

D12 says SaaS-only, held by a 'platform owner role'. Code and memory (you reversed the mode gate 2026-08-26) say not mode-gated, gated by user:impersonate.

**Options:**
- Amend D12 to the shipped rule.
- Reinstate the self-host block.

**Recommendation:** Amend D12.

## 32. Which file is the work queue, and in what order (incl. ROADMAP header and the 2026-08-22 audit's Remediation order)

CLAUDE.md, BUILD-TODO and D8 say SHORTCOMINGS-EXECUTION-PLAN.md. ROADMAP and _GAP-AUDIT call ROADMAP 'the single live backlog'. The plan says work usability-inventory Part C. The 2026-08-22 audit and _BUILD-ORDER have older orders. Memory says stream-facing first.

**Options:**
- The plan is the single queue: inline the Part C order; ROADMAP = unsliced owner-confirm items; HISTORICAL banners on _BUILD-ORDER and the 2026-08-22 audit (delete its Remediation order section).
- Part C is the queue.

**Recommendation:** The first option. Order: open runtime/security → stream-facing → admin + authoring → the rest.

## 33. Postgres row-level security

Five docs state RLS; nothing exists.

**Options:**
- Build it plus an arch test.
- Drop it and add only an arch test that confines IgnoreQueryFilters.

**Recommendation:** Drop it plus the arch test.

## 34. Onboarding spec: ISetupService vs as-built wizard

The specs describe a state machine, guidance level and CLI; shipped is the /system/setup wizard.

**Options:**
- Rewrite to as-built.
- Build the spec.

**Recommendation:** Rewrite to as-built.

## 35. Pipeline triggers, wait_for_event, execution limits

N-trigger, MatchOn/OnTimeout, tier-scaled limits and error codes are specced; the shipped behaviour differs.

**Options:**
- Adopt the shipped semantics plus a MaxTotalActions slice.
- Build the spec.

**Recommendation:** Adopt shipped + MaxTotalActions.

## 36. Template grammar

The specs and memories use {{ }}. The resolver is single-brace, and you said so. FunCommandPresets still use {{user.name}} (checked).

**Options:**
- Single brace is final.
- Build a {{ }} resolver.

**Recommendation:** Single brace is final.

## 37. Commands-pipelines unbuilt events, CommandUsage, regex policy

8 events are unbuilt; CommandUsage is never written; the regex policy differs.

**Options:**
- Build CommandUsage + regex hardening; drop the events.
- Cut all.

**Recommendation:** The first option.

## 38. Per-platform targets for commands, timers, event responses and live-ops

D1 says per-platform targets, but no model is defined.

**Options:**
- Define it in S032.
- State 'Twitch path only' until S032.

**Recommendation:** Both: define it in S032 and label the docs until then.

## 39. Webhook security and reliability gaps

The idempotency guard, two-tier limiter, taint bag and retry cap are unbuilt.

**Options:**
- Rewrite dedupe and retry to as-built; build the taint bag + per-endpoint limits.
- Rewrite everything.

**Recommendation:** The first option.

## 40. Who may author code scripts

The spec says Broadcaster + permit; the seed says Moderator, not grantable. Jint runs in-process.

**Options:**
- Restore Broadcaster + permit.
- Keep Moderator.

**Recommendation:** Restore Broadcaster + permit.

## 41. Sandbox hardening build list

Worker process, metering, fetch allowlist, PII allowlist and Wasmtime on SaaS are all unbuilt.

**Options:**
- Queue slices in order.
- Risk acceptance.

**Recommendation:** Queue the first three now.

## 42. Script language: TypeScript or JavaScript

The spec says TS transpile; the executor is JS-only and Language defaults to 'typescript'.

**Options:**
- Add a transpile step.
- Plain JS + .d.ts.

**Recommendation:** Plain JS + .d.ts.

## 43. Moderation spec: rewrite to as-built or build the target

The target entities and services are unbuilt; the shipped split differs.

**Options:**
- Rewrite to as-built.
- Build the target.

**Recommendation:** Rewrite to as-built.

## 44. Numeric role levels in request DTOs

Several DTOs expose int levels, against the names-only rule.

**Options:**
- Replace with names.
- Accept ints.

**Recommendation:** Replace, starting with ChatFilterDto.

## 45. AppSetting (global/tenant settings table)

Three specs depend on an AppSetting table that does not exist.

**Options:**
- Drop it.
- Build it.

**Recommendation:** Drop it.

## 46. Realtime audience routing and the clock ban

Per-event Audience routing and the UtcNow ban are unbuilt.

**Options:**
- Class groups + user-lane slice; soften the clock rule.
- Enforce both as specced.

**Recommendation:** The first option.

## 47. Stream tools: presets, scheduled changes, extensions

Specced and unbuilt; the seeds are unused.

**Options:**
- One slice for all.
- Delete them.

**Recommendation:** set_stream_metadata as a slice; delete the rest.

## 48. TTS: character cap, audio store, viewer voice identity

The DTO [Range(1,500)] blocks paid-tier caps; there is no audio store; UserTtsVoice is keyed by Twitch id.

**Options:**
- Fix the cap, drop the store, re-key in Phase 5.
- Amend the spec.

**Recommendation:** The first option.

## 49. Design-system reality vs spec

Tokens, radii, palette, accent, icons, folder and catalogue check all differ from the spec. figma-design-system-rules.md is stale.

**Options:**
- Update the spec to shipped; delete the figma doc.
- Move the code back to the spec.

**Recommendation:** Update the spec to shipped.

## 50. Widgets: catalogue count, system surfaces, link preview

The seeded count, the system surfaces and link auto-embed differ from the spec.

**Options:**
- Document shipped; delete link auto-embed.
- Build the Sound surface + link auto-embed.

**Recommendation:** Document shipped.

## 51. Discord triggers with no producer

new_clip, schedule and milestone can be saved but never fire.

**Options:**
- Build the producers (S056).
- Label them in the UI now.

**Recommendation:** Label now, build in S056.

## 52. Event-store unbuilt interfaces

The replay, snapshot, shred-linker and idempotency interfaces are unbuilt; two events are never published.

**Options:**
- Delete them.
- Queue them.

**Recommendation:** Delete them.

## 53. Federation: issuer, transport and inbound endpoint

The inbound gateway has no HTTP route; the OpenIddict issuer is unbuilt.

**Options:**
- Build the inbound route.
- Declare it out of scope.

**Recommendation:** Out of scope (D8).

## 54. Live-ops mirror and pipeline actions

The mirror, events and actions are unbuilt.

**Options:**
- Cut the mirror; add 4 actions.
- Build all.

**Recommendation:** The first option.

## 55. Spam defence: pinning model, capability grid, dry run

Per-field pinning, an editable grid and the dry-run auto-flip are specced; shipped differs.

**Options:**
- Document shipped; queue replay preview.
- Build the spec.

**Recommendation:** The first option.

## 56. Stripe metered usage reporting

The report method is a no-op.

**Options:**
- Build it.
- Delete it.

**Recommendation:** Delete it for now.

## 57. Frontend architecture target (incl. the stale Koin/NavHost code comments)

Four specs describe Koin, NavHost, QueryClient, codegen and detekt; shipped is AppGraph, RouteStore, controllers and hand-written DTOs. The audit also wanted to rewrite code comments in App.kt, Destination.kt, AppGraph.kt and libs.versions.toml that still promise Koin and NavHost 'in the next slice'. These are held until this answer.

**Options:**
- Bless shipped: rewrite the specs, retire frontend-data-layer.md, and replace those four code comments with as-built descriptions.
- Queue the migration.

**Recommendation:** Bless shipped, and then fix the four comments.

## 58. EventSub SaaS webhook transport and conduit default

The webhook transport is specced but deferred; the conduit is WebSocket-based and opt-in.

**Options:**
- Delete the webhook design.
- Add a slice.

**Recommendation:** Delete it.

## 59. Who may fulfil or refund redemptions

The reward:redemption:* keys are dead; the routes use reward:manage (Broadcaster).

**Options:**
- Gate the routes with the redemption keys.
- Delete the keys.

**Recommendation:** Gate with the redemption keys.

## 60. Scaling-qos: build or cut

Only section 8 ships.

**Options:**
- Cut 2-5 and 7 to tracker ideas.
- Queue them.

**Recommendation:** Cut them.

## 61. OBS replay buffer and virtual cam floor

D6 says Broadcaster; code says obs:control (Moderator).

**Options:**
- Raise to Broadcaster.
- Change D6.

**Recommendation:** Change D6.

## 62. Community/dashboard service layer and error degrade

A failing followers call returns an empty list and a 0 count.

**Options:**
- Fix the degrade only.
- Build the service layer too.

**Recommendation:** Fix the degrade only.

## 63. Frontend IA mismatches

Event Responses placement, Settings tabs, profile menu and Admin entry differ from the spec.

**Options:**
- Update the spec; merge Alerts into Event Responses.
- Move the code to the spec.

**Recommendation:** Update the spec and merge Alerts.

## 64. Dev platform editor and phases 5-6

Monaco loads from a CDN; phases 5-6 are unbuilt.

**Options:**
- Vendor Monaco same-origin; cut phases 5-6 to ideas.
- Keep the CDN.

**Recommendation:** Vendor Monaco; cut phases 5-6.

## 65. Live-games startup widget check

A fail-closed check vs D5's art-gated games.

**Options:**
- Delete the check sentence.
- Implement it for non-art-gated games.

**Recommendation:** Delete it.

## 66. Stream Deck pairing (D7 vs shipped D9)

The code cites a D9 device-flow pairing that stream-deck.md lacks.

**Options:**
- Add D9 and supersede D7.
- Build the loopback handoff.

**Recommendation:** Add D9.

## 67. Widget SDK direction

An npm SDK is specced; shipped is window.NomNomz.

**Options:**
- Rewrite to shipped; types from EventCatalog.
- Build the npm SDK.

**Recommendation:** Rewrite to shipped.

## 68. Custom events in the event catalog, and the write floor

Per-source catalog names cannot be expressed; the floor differs.

**Options:**
- One 'custom.data' entry; Moderator floor.
- Dynamic entries; Editor floor.

**Recommendation:** The first option.

## 69. Backend taxonomy and structure linter

Contracts/<area> and Common are unnamed homes; the linter does not exist.

**Options:**
- Bless them; add a namespace = folder check.
- Relocate them and build the linter.

**Recommendation:** The first option.

## 70. Pronouns: catalog sync, cache, consent

The sync, cache and consent rules differ from the spec.

**Options:**
- Proportionate consent, cache fix, document the seeder.
- Enforce the spec.

**Recommendation:** The first option.

## 71. Media share eligibility and duration cap

The tier cap and eligibility are unbuilt.

**Options:**
- Expose subOnly + tier cap.
- Shrink D3/D4.

**Recommendation:** Expose subOnly + the tier cap.

## 72. Sound clip storage and upload limits

Disk only, fixed limits, no upload rate limit.

**Options:**
- Document shipped + write-expensive rate limit.
- Build the object store.

**Recommendation:** The first option.

## 73. Engagement: column naming and state while off

The ViewerTwitchUserId names are legacy; no state is recorded while triggers are off.

**Options:**
- Rename the columns and always upsert state.
- Keep and document.

**Recommendation:** The first option.

## 74. Canonical deploy path and colour overlap

Three blue/green implementations drift apart.

**Options:**
- CI calls switchover.ps1; ship.ps1 = sync + verify.
- ship.ps1 canonical.

**Recommendation:** The first option.

## 75. Live overlay token rotation

e2e-authed-app-access.md holds a plaintext overlay token and real ids. This plan removes them from memory. Rotating Channel.OverlayToken on the live box is a production change: every OBS browser source that uses the old URL stops until it is updated.

**Options:**
- Rotate it now and update your OBS sources.
- Do not rotate (memory is local-only); just remove the plaintext.

**Recommendation:** Rotate it at a quiet moment, since it was stored in plaintext. You choose the timing.

## 76. wolfwave song-request code

The grant is a chat screenshot; wolfwave's licence is unrecorded.

**Options:**
- Get it in writing + check licence compatibility.
- Ideas only.

**Recommendation:** Get it in writing first.

## 77. Drop game mechanic

Pure RNG; a redesign is requested.

**Options:**
- Skill-based timing.
- Keep RNG, improve the visuals.

**Recommendation:** Skill-based timing.

## 78. Historical design docs

2026-06-18-implementation-workflow.md and 2026-06-17-saas-architecture-flow.md no longer describe how work or the runtime happens. The audit also wanted to delete 2026-06-16-frontend.md and 2026-06-16-frontend-structure.md, but both carry explicit 'kept for history / research record' SUPERSEDED headers.

**Options:**
- Delete the workflow doc (move its DoD into dispatch-a-builder); label saas flow sections 1-2 TARGET; keep the two frontend history docs as they are.
- Keep everything with HISTORICAL banners.

**Recommendation:** The first option.

---

<!-- merged-from: design/decisions/youtube-without-oauth-or-key.md | last change 2026-10-19 -->

# YouTube song requests work without OAuth and without an API key (2026-10-17)

Stoney, verbatim: "meaning that the youtube integration is broken, this should work without oauth" and, after the answer "set a platform API key": "i think you missheard me, it must work without oauth"

Cause: `YouTubeMusicProvider.WorksWithoutConnectionAsync` (YouTubeMusicProvider.cs:131) returns true only when a platform YouTube Data API key exists. The live box has none, so every channel without its own YouTube OAuth gets "Song requests aren't connected".

Decision:

- YouTube is usable for every channel with no OAuth connection and no API key. `WorksWithoutConnectionAsync` is true for YouTube.
- Pasted link: the video id comes from the link; title and channel come from oEmbed (keyless).
- Length: read from YouTube's public player data (keyless). The Audio widget's player reports the real length when the song loads, and that value wins.
- Word search: YouTube's public web search, keyless, with the same filters as today (no 10-hour loops, no reactions).
- Quota (Stoney: "can we use my api keys for providing basic oauth or is everything cutting deep into my own api quota?"): every Data API call, by key or by any user's OAuth token, counts against the bot owner's one Google Cloud project (10,000 units a day; `search.list` 100 units, `videos.list` 1 unit). So keyless always goes first. The key is only a fallback for the 1-unit `videos.list` lookup when keyless data fails. Search never uses the Data API. OAuth is only for managing the streamer's own playlists.
- A keyless failure is a clear typed message, never "not connected".
- Music only (Stoney, verbatim: "make sure that the links are validated music links"): a request must be a music video. Keyless: the player data category is "Music". Key fallback: `categoryId` 10. Anything else is refused with a typed "not a music video" message. Update 2026-10-19: the channel setting `YouTubeMusicCategoryOnly` (music config JSON, default on) decides. On, a YouTube upload must be in the Music category or come from a "- Topic" artist channel, a `music.youtube.com` link always passes, and every mood reply for the refusal states that rule (owner, verbatim: "it needs to say that the music can only come from channels marked as artists or something that makes it super clear in every mood reply"). Off, any on-demand video is admitted. The provider only tags the track (`TrackInfo.IsMusicCategory`); `MusicService` applies the setting.
- Playback is the Audio widget's YouTube player, as today.

---

<!-- merged-from: design/requests/2026-11-17-music-favorites-sponsorblock-crossfade.md | last change 2026-11-17 -->

# Owner request 2026-11-17: favorites, bangers, SponsorBlock, crossfade

Stoney, 2026-11-17, during his stream, verbatim:

> can we use sponsorblock to get skip markers for the music only section?
> can we oblige bamo?
> the toggle favorite does not work for youtube music.
> basically for the favorite it needs to add it to the users liked videos, and when using banger for both spotify and youtube there needs to be a custom playlist creation for each individual user, so lets say Bamo16's Stream Bangers 2026 for both youtube and spotify. this needs to be a setting that the broadcaster can change. the default is just add to spotify favorites and youtube likes, and opt-in to custom created playlists (per yearr or all time)
> we need to be careful with the ratelimits and may need to queue up the banger/favorite songs till the end of the stream depending on the prediction of usage (if possible)

"oblige bamo" refers to Bamo16's chat message the same evening: "sounds like someone needs to implement a custom crossfade for switching between Spotify and YouTube Music requests".

## Parts

1. **SponsorBlock:** a YouTube request plays only its music section. Use the SponsorBlock `music_offtopic` segments to skip non-music intros and outros. The hand-over timing uses the trimmed length.
2. **Crossfade:** a custom crossfade between Spotify and YouTube requests, in both directions. It uses the channel's crossfade setting (Stoney's value: 3 s). Related: music-gapless-handover-goal-2026-11-10.
3. **Favorite on YouTube:** the Favorite toggle works for a YouTube song. Favorite means a like on the video (YouTube) or a save to Liked Songs (Spotify).
4. **Banger target setting (broadcaster):**
   - Default: banger adds to Spotify favorites and YouTube likes.
   - Opt-in: a custom playlist per requesting user on both services, for example "Bamo16's Stream Bangers 2026". The broadcaster picks per year or all time.
5. **Rate limits:** banger and favorite writes respect each provider's limits. When predicted usage would exceed the budget, the writes are queued and flushed at the end of the stream.

---

<!-- merged-from: design/2026-11-05-shared-game-platform.md | last change 2026-11-05 -->

# Shared game platform — discovery notes (not settled)

Date: 2026-11-05. Captured by Claude from a live discovery chat with Stoney. **Status: exploratory —
nothing here is locked.** The chat was cut short by context size, not by a decision to stop; resume it
before treating anything below as final. Do not build from this without Stoney confirming the open
questions in §6 first.

## 1. Origin

Stoney, opening request (translated): "I'd like to facilitate collaboration with other bots — a shared
game state, the way we already do it internally, but where other bots can query our data and subscribe
to our EventSub, without having to fully onboard. I don't know where to start, how to approach this, or
exactly what I want. I'd like you to interview me about it."

This grew, over the conversation, from "let another bot read our data" into a much larger idea: a
general-purpose, persistent game/app platform inside NomNomzBot. The notes below are in the order the
shape actually emerged, because the order matters for why each piece is there.

## 2. What already exists (checked against code, not assumed)

- **Federation subsystem** (`FederationPeers` / `ChannelFederationOptIns`, `.claude/docs/design/spec/federation-oidc.md`):
  built for **other NomNomzBot instances** specifically. Signed envelopes (`rsa-sha256`), manual
  peer-trust promotion (pending → trusted), narrow fixed scope
  (`shared_chat_bans` | `shared_ban_list` | `shared_trust_list` | `shared_savings`). Still real
  onboarding (peer registration + an explicit trust step), just not per-channel Twitch OAuth. Does not
  cover third-party (non-NomNomzBot) bots, and has no concept of mutable shared game state.
- **Outbound webhooks** (`.claude/docs/design/spec/webhooks.md`, shipped): a channel owner registers an
  external URL and picks event types; NomNomzBot pushes signed events to it. Already lets any bot
  receive our events without touching our auth. No pull/read side, no write side.
- **Twitch OAuth scopes are already feature-gated, not "everything on."** Verified in
  `server/src/NomNomzBot.Infrastructure/Identity/TwitchLoginScopes.cs`: a broadcaster login requests
  only 3 scopes up front (read chat, send chat, "channels you moderate"). Every other scope
  (subscriptions, raids, polls, moderation, VIPs, …) is requested **only when that feature is turned
  on**, one delta at a time, per `FeatureScopeMap.cs`. The comment on `TwitchScopeRegistry.FullCatalogue`
  confirms this was deliberate: requesting the full scope catalogue up front made Twitch's own
  authorize endpoint 502 (request too large). So Stoney's starting worry ("I think everything is on by
  default regardless of whether it's needed") does not hold for Twitch scopes specifically — this part
  is already solved and can be reused as the pattern for the new system, not rebuilt.

## 3. The core insight that reframed everything

Stoney gave two illustrative (his words: "dumb") examples:

- **Feather-steal**: he shares a game with aaoa and kitte. A third streamer, kani_dev, joins with their
  own bot/overlay system. Worry: if kani's bot can write the shared state directly, kani could just set
  "user X now holds the feather on kani's stream" without ever legitimately taking it — i.e. cheat via
  the API instead of playing the game.
- **Hot potato**: a potato thrown into kani's stream; someone must throw it on to another person or
  another channel. Same hole: whoever can write "it's now in channel Y" can just teleport it there.

The resolution (confirmed by Stoney as correct, see §4): **no participant ever writes state directly.**
A participant submits an **action request** ("I want to grab the feather", "I'm throwing it to channel
Y"). Only the game's **current authority** (the channel that currently owns/hosts that piece of state)
validates the request against the game's actual rules and applies it. This is the same shape the rest
of the codebase already uses for federation (§2): a federated message is a *claim*, never a *verdict* —
local logic always decides.

## 4. The unifying shape (confirmed by Stoney)

Asked directly whether Hot Potato / Feather-steal / an avatar-with-presence idea were three different
systems or one, Stoney confirmed: **one system.** A single primitive —

> a **portable, owned entity**: has exactly one current host channel at any moment, carries its own
> state blob, and can only be mutated by whichever channel currently hosts it. Moving it to another
> channel is a handoff request the *receiving* channel's authority accepts or rejects.

— with different games/uses riding on top as different state shapes + rule sets:

- Hot Potato / Feather-steal: the entity is an object; the rule set is "who may grab/throw it, and when."
- Avatar + cross-channel presence (TBD's idea, via Stoney): the entity is a viewer's avatar. When
  tbdgamer lurks on Stoney's stream then appears on kani's, the avatar's host channel changes, and the
  old host may require an "unlurk" before the new host accepts it. A channel-points-bought cosmetic item
  rides inside the avatar's state blob, so it travels for free once the avatar does — no separate
  cross-channel inventory system needed, it's just a field.

## 5. The nine (now corrected) layers of the full picture

Written out with Stoney so narrowing scope later doesn't silently reshape the whole thing. Confirmed
mostly right; one correction below (§5, point 6/8).

1. **A "game" becomes a first-class thing** — same tier as Commands, Pipelines, Overlays today. Each
   game instance has its own state.
2. **State always exists.** It does not reset when the streamer goes offline. It sleeps (no timers/
   activity) and resumes when the streamer goes live again.
3. **Something validates every action; nothing writes raw state.** The referee model from §3.
4. **Game logic likely lives in Scripts/Pipelines** — Stoney's own instinct, with an open question
   attached (§6): how far the existing Scripts/pipeline system can really go for someone to build a full
   game in it. Not yet answered.
5. **A game can render as an overlay** — reuse the existing overlay/widget system (the one fixed earlier
   today, same session).
6. **A game is not locked to our overlay, for people who already onboarded.** Full external access: a
   real API, webhook push, a typed SDK. **Correction (Stoney, verbatim-ish): outsiders cannot CREATE
   games.** To create/host a game, an operator must go through real onboarding — full bot onboarding, or
   possibly a lighter "game-creator only" onboarding tier (open question, §6). Outsiders CAN be let in to
   **join** an existing game, with a much lighter credential than full onboarding.
7. **A game's state (or part of it) can move between channels** — the portable-entity handoff from §4.
8. **Access is granted per game, not globally.** A joining bot gets a credential scoped to exactly one
   game, naming exactly which actions it may request — different permissions for Hot Potato than for
   Feather-steal, chosen by that game's owner.
9. **The SDK needs to be genuinely good**, not a nice-to-have, since outside operators will build real
   things against it. Directly relevant side-finding, logged here so it isn't lost: **the SDK has no
   autocomplete for string-based lookups** (pipeline names, reward names, and other loose string-keyed
   values) — a standalone usability gap, worth its own fix regardless of this feature.

## 6. Open questions — NOT decided yet

These block writing an implementable spec. Listed so the next session picks the conversation back up
here instead of re-deriving it.

- **Blast-radius containment is non-negotiable, but the mechanism isn't designed yet.** Stoney's real
  worry (translated): "we hold real authority for a lot of different users' accounts; if there's a leak
  or a security bug, someone could do all kinds of damage across every onboarded account." This is a
  real, pre-existing systemic risk (separate from Twitch scopes, which are fine — §2), and letting
  external bots join games is a brand-new door into the same house. The per-game scoped credential
  (§5.8) is the proposed containment, but it must be a hard wall (a leaked game credential can reach
  *only* that one game, nothing else) — the actual enforcement mechanism (how the credential is scoped,
  checked, and isolated at the data layer) is not designed.
- **How far can Scripts/Pipelines really go** for a streamer to author a full game's rules? Needs an
  honest answer before committing to "game logic lives there" (§5.4).
- **Exact shape of the "game-creator only" lighter onboarding tier** (§5.6) — does it exist as a real
  partial-onboarding path, or is it full-onboarding-or-nothing after all?
- **Credential scope: per participating channel, or per individual viewer across channels?** Raised and
  left open — the avatar/presence idea (§4) implies a viewer has one identity that can appear in
  multiple channels, which is a cross-channel identity/user-mapping problem bigger than "one credential
  per joined bot."
- **No MVP has been chosen.** Stoney wants the full picture settled first specifically so a later MVP
  doesn't force a reshape. A first concrete slice (earlier suggestion: Hot Potato between Stoney, aaoa,
  kitte only, no open ecosystem) was proposed but not confirmed as the actual starting point.

## 8. Round 2, same day — Claude's gaps + Stoney's answers

Asked "what would you add?" Claude flagged six gaps; Stoney answered all of them, plus added a scope
decision that reframes §6's first open question.

- **Cross-deployment / open ecosystem — decided.** Stoney, verbatim-ish: "I don't want to limit myself
  to just the 6 [channels] or other NomNomzBot instances. I want an open system anyone can join, hooking
  up their own systems — we become a game provider others can build on." This resolves §6's first open
  question: **yes, cross-deployment, open to anyone, not just other NomNomzBot instances.** This makes
  the Federation-style signed cross-instance trust pattern (§2) the right starting reference, though
  likely needs to be lighter/more self-service than federation's manual peer-trust ceremony, since
  "anyone can join" implies low-friction registration, not a hand-approved peer list. Exact trust
  ceremony for an open, self-service, cross-deployment join is now the new open question (§10).
- **Offline-channel behavior is game logic, not platform logic — decided.** What happens when the
  channel currently holding an entity goes offline is for **that game's own rules to decide**, not a
  platform-wide fixed rule (e.g. not a hardcoded "auto-return after N minutes"). The platform's job is to
  give the game's logic a hook/event to react to ("host went offline") and let the game decide. This
  raises the bar on §5.4 (game logic in Scripts/Pipelines): it must be able to express lifecycle rules
  like this, not just validate individual actions.
- **Simultaneous conflicting actions — decided.** First-come-first-serve.
- **Revocation mid-game — decided, same pattern as offline-handling.** When a joined participant
  ("client") is kicked, the platform reclaims the entity it was holding. What happens to it next — hand
  it to another live channel, or return it to the game's owner — **is the game maker's choice, not a
  fixed platform rule.** Same shape as the offline-channel answer: platform provides the reclaim
  mechanism, game logic decides the policy.
- **Audit trail — decided, and wants it richer than a log.** Not just "who did what, when." Stoney wants
  real analytics for the game owner: who participates, how often each action happens, full insight into
  "what your viewers are up to in your game" — explicitly compared to Twitch analytics (which he
  separately thinks need expanding too, noted but out of scope here). So: the `EventJournal` + new
  `Source` value from §5 point 5 is the raw feed: build a participation/frequency analytics layer on top
  of it for the game owner, not just a raw audit log viewer.
- **Read-only tier — Stoney asked Claude for the concrete shape; Claude's answer, not yet confirmed by
  Stoney:** reuse the pattern the overlay system already has twice, instead of inventing a new one.
  - *Public/link-based read* (no Twitch sign-in): current-state snapshot only, same trust level as an
    overlay URL — unauthenticated but secret, revocable by the game owner. Good enough for a public
    leaderboard embed or companion site.
  - *Signed-in read* (Twitch OAuth, no write scope): same data, but the game can answer "for you
    specifically" — your own cooldown, your own inventory, whether you personally can act right now —
    without needing write access.
  - *Credentialed write* (the join-flow, §5.8): can actually propose actions.

  This needs Stoney's confirmation, not just Claude's proposal — flagged in §10.

## 9. Design philosophy (pin this — it decides every future scope question)

Stoney, 2026-11-05, in his own words (translated, kept close to verbatim because the tone is load-bearing):
"This is a pretty big scope, and thinking this far ahead already makes me a little crazy. But that's just
what I do. Everything I do is NoMercy. Fuck it, we just do it. If it doesn't go the way it should, it has
to go the way it goes. I'm not sane, but I love it. I love my bot, I love streaming. The fair-queue music
system is genuinely amazing — it has the highest interaction of my whole stream, just because people get
to put their own music taste into it, and that keeps them coming back. Hugging, spanking, all those silly
things — people love it and I love it too. So I want more shenanigans. I want to go deep, I don't want to
take the easy shortcut every other company takes because it doesn't pay off enough ROI. That's not how I
see this. I want to think further than others, just because I enjoy it."

**What this means for every open question below and every future one:** when a choice is between the
safe/minimal version and the ambitious/generous version, and there's no hard technical or security reason
to pick the safe one, **default to the ambitious one.** The fair-queue system and the shenanigans commands
are cited as proof this isn't naive — depth and generosity already measurably drive this product's best
engagement. The one hard constraint that does NOT bend for this philosophy is §6's blast-radius
containment requirement (a leaked/malicious credential must stay contained to one game) — ambition on
scope, not on the security wall.

## 10. Updated open questions (supersedes the resolved parts of §6)

Still open, now sharper:

- **Exact trust/registration ceremony for an open, self-service, cross-deployment join.** "Anyone can
  join" (§8) plus "blast radius must stay contained" (§6/§9) together mean: low-friction registration
  (not a manually-approved peer list like Federation today) but still hard per-game scope containment.
  What does signing up as a "game provider" participant actually look like end to end?
  - Stoney, 2026-11-05 (new, answers part of this): "I was thinking of a client-credentials flow where
    any Twitch streamer can register as a developer and get the user's permission for what they're
    allowed to do" — but he flagged his own doubt via the feather/hot-potato cheat scenarios (§3), which
    is what produced the referee model. So: client-credentials-style registration for the *developer*,
    but the resulting token can still only ever *propose* actions, never write state directly — the
    registration flow and the referee model are not in tension, they answer different questions (who can
    ask to participate vs. what they're allowed to do once in).
- **How far Scripts/Pipelines can really go** for a streamer to author full game rules, including the
  lifecycle hooks now required by §8 (host-offline, participant-revoked) — unanswered.
- **The "game-creator only" lighter onboarding tier** (§5.6) — still unconfirmed as a real thing or not.
- **Credential scope: per participating channel, or per individual viewer across channels** (§6) — still
  open; the avatar/presence idea needs this answered.
- **Confirm or correct Claude's three-tier read model** (§8) before it's treated as decided.
- **Still no MVP chosen** — if anything, less likely to be "Hot Potato between 3 channels only" now that
  open-ecosystem is the explicit target from day one; the first slice should probably still be small, but
  needs re-proposing against the now-wider confirmed shape.

## 12. Round 3, same day — provider vs. participant, and the toolkit-not-opinion rule

Stoney, asked to walk through becoming a "game provider" as if he were a streamer friend: **"game
provider" and "participant" are two different roles, not one.**

- **Provider** = creates/owns a game. Must already be a known NomNomzBot entity — self-hosted or SaaS,
  doesn't matter which, that distinction shouldn't matter to this system.
- **Participant** = joins a game someone else created. Can be **anyone, running anything** — no
  NomNomzBot relationship required at all.

This is not a reversal of §8's "open ecosystem" decision, it's the precise shape of it: only onboarded
providers host games; literally anyone can join one.

**The grounding example is real, not hypothetical.** Kani runs a Godot game engine as his entire stream
environment — his code editor is composited into a live 3D scene, his avatar does things, and there's a
running bit where Kani jokes about having "stolen" a lucky feather from Stoney, hanging on his character's
belt, origin unknown (in-joke). **This is where the feather example throughout this document actually
comes from.** Separately, Kani and another streamer already do a manual, bespoke version of cross-stream
presence: when they're talking together, each one's character appears live in the other's stream, audio
routes between them, and a shoutout on one side automatically triggers the same shoutout on the other
side. Stoney wants to build the generic, reusable version of this category of interaction — not just
formalize the feather bit, but make "two streamers' systems play off each other live" a thing any
provider/participant pair can build, without either needing the other's bot.

**Why this matters, in Stoney's words (translated):** "I want to create the freedom to do fun things with
other channels that have their own bot" — explicitly for community/social reasons: the software &
game-dev streaming category is unusually open and social, everyone nerds out together, and he wants
NomNomzBot to be part of enabling more of that, not just a game-state sync mechanism in the abstract.

**Resolved: presence/shoutout-echo is NOT a separate system from the portable-entity game idea.** Asked
directly, Stoney said he isn't sure he wants automatic "echo everything" behavior between linked channels
— but he does want the *freedom* to build things like it. Conclusion: **the platform never hardcodes
cross-channel behavior.** "When X happens on channel A, mirror it on channel B" is itself just a
provider-authored rule-set built on the same core primitive (entity + action-request + subscription), not
a platform feature everyone gets by default.

**This is now a repeating, explicit design rule, confirmed across three separate answers** (offline-
channel handling, §8; revocation handling, §8; echo/presence, this section): **the platform stays a
toolkit. It provides mechanics and hooks. It never bakes in an opinion about what should happen.** Every
future design question should be checked against this rule before being treated as a platform-level
decision.

**Open legal question, flagged honestly, not resolved by Claude:** Stoney wants to prevent third parties
profiting from this without NoMercy Labs also benefiting, "that's part of why we have the license"
(PolyForm Noncommercial). The license clearly covers shipping/redistributing NomNomzBot or code built from
it. Whether it also covers a fully separate product that merely *calls* this API is a greyer case —
API-consumption terms are not automatically the same thing as a code license. This needs real legal
consideration before the open-ecosystem participant flow ships, not an assumption that the existing
license already handles it.

## 13. How this conversation is being run (operational note, not design content)

Stoney, 2026-11-05: write discoveries to this file proactively, without asking permission first, whenever
something important lands — don't wait to be told. Also: for this interview specifically, use plain single
questions in normal text, **not** the structured multi-choice question tool — he's answering by voice
(TTS read-aloud, speech-to-text reply), and a multi-part structured question doesn't work well read aloud.
One clear question at a time.

## 14. Round 4, same day — the holder can be a person, not just a channel

Asked directly, using the feather example: when Kani "has" the feather, is the holder Kani's channel, or a
specific viewer who happens to be on Kani's channel? Stoney: **this is itself a game-logic answer, and for
the feather specifically, the holder is the viewer on Kani's channel, not the channel itself.**

Confirms and sharpens §10/§6's open "credential scope: per channel or per viewer" question, in line with
the toolkit-not-opinion rule (§12): **the platform's "current holder" concept must support either a
channel or a (person, channel) pair, chosen per game — not one fixed shape.** This is not a new identity
primitive to build: a `User` is already a platform-wide identity distinct from a `Channel` (confirmed
earlier the same day investigating the admin console), so "this is the same person across channels" is
already solvable with what exists; the new part is letting a game's state reference a person as the
holder, not just a channel.

## 15. Round 5, same day — the existing Live Games engine, checked, not guessed at

Stoney pushed back on being asked another game-logic question and asked Claude to actually investigate
whether the "million dollar question" (reuse the existing engine, or build new?) has a real answer.
Claude read the engine contract and the full spec it's built from
(`.claude/docs/design/spec/live-games.md`) before answering.

**What already exists:** `ILiveGame` (pure-logic drop-in class: `OnStartAsync`/`OnInputAsync`/
`OnTickAsync`/`OnResolveAsync`), one generic `ILiveGameEngine` + `LiveGameRunner` that runs every game, a
`GameSession` entity, crash-safe JSON state snapshotting, auto-discovery (a new game is one class + one
widget, zero engine edits). Drop Game, Raffle, Heist, Crash are built on it today.

**Why it cannot just be extended — two decisions in the spec are hard, deliberate walls, not gaps:**

- **D7: "At most one non-terminal session per channel."** A session belongs to exactly one channel. No
  concept of a session spanning channels exists.
- **Every session is built to end.** Lifecycle is `lobby → running → resolving → settled/cancelled` —
  resolve-and-finish, not exist-indefinitely-and-sleep.

Also: input is routed from exactly one source, the session's own channel's chat (one keyword match), and
payouts are wired directly into the currency ledger (`SourceType=live_game`). None of this is a small
patch — single-channel scope and a terminal lifecycle are foundational to the schema (`GameSession` has a
single tenant `BroadcasterId` FK) and the runner's model, not an oversight.

**What IS worth reusing — the pattern, not the engine:** pure-logic drop-in class, the engine (not the
game) owns every side effect, auto-discovery so adding a game is zero engine edits, crash-safe JSON state
snapshots. These are good ideas independent of the single-channel/terminal-session assumptions.

**Claude's recommendation:** build a **second, new kind of game next to this one, not inside it.** Same
spirit (pure logic, engine does the plumbing, drop-in, zero engine edits to add one) but its own entity
that is not locked to one channel, does not have to end, and accepts input from outside the channel's own
chat — not a workaround bolted onto `GameSession`'s rules, which were written specifically to rule this
out. Not yet confirmed by Stoney as the final answer — proposed, pending his read.

Stoney confirmed the §15 proposal ("sounds great") and asked: how far can we let someone build a
complicated game in JavaScript, thinking of real web-based JS games and game platforms that exist today?

## 16. Round 6, same day — JavaScript game logic: two different questions, checked against the real sandbox spec

Read `.claude/docs/design/spec/custom-code.md` in full before answering. Splits into two separable
questions with very different ceilings:

- **The visual/client side has no real ceiling.** A game's overlay is already just a browser page — same
  as every overlay today. A provider can build a genuinely rich game there with any web game tech
  (Canvas, WebGL, Phaser, …), same as any real standalone web game. Nothing in this system limits that.
- **The server-side rule logic (the referee, §3) already has a real foundation.** Custom scripts today are
  authored as TypeScript, compiled to JS, and run in a sandbox that is deny-by-default: a script only ever
  gets specific granted capabilities, never a raw credential, URL, or another tenant's data, and every run
  is resource-budgeted (wall-clock time, memory, host-call count, output size). That shape is exactly what
  a game's action-validation logic needs.

**The one real gap, found in the spec, not guessed at:** the sandbox actually running today everywhere
(`JintScriptExecutor`, Jint) is explicitly documented in its own spec as **"NOT a security boundary —
single-operator threat model only."** It protects a channel owner from their own mistake, not from a
hostile third party's code. A real isolation sandbox (`WasmtimeScriptExecutor` — fuel/memory/time limits,
a genuine boundary) **already exists as a built, tested class but is not registered/wired up anywhere.**
For an open ecosystem where many unrelated providers each author game logic that runs on our server, that
is precisely the untrusted-multi-tenant case Wasmtime was built for and Jint explicitly was not.
**Conclusion: turning on the existing Wasmtime path is a prerequisite for letting providers author real
server-side game logic broadly — not a new invention, a known, already-half-finished piece of work that
needs finishing before this ships.**

## 17. Round 7, same day — Stoney agrees turning on Wasmtime is a good idea, asked how it actually works

Stoney: turning it on quickly sounds like a good idea, but wants to understand, in plain terms, how it
actually works and how it concretely stops someone doing something nasty on his system. Answered in
plain voice-friendly language (no AskUserQuestion, per §13), grounded in `WasmtimeScriptExecutor.cs` and
`custom-code.md`, not generic sandboxing claims:

- **Jint today is not a wall.** It runs in the same memory space as the rest of the bot. It protects a
  channel owner from their own mistake, not from hostile code. We only ever use it for scripts we or a
  trusted owner wrote.
- **WASM (Wasmtime) is an actual isolation boundary, not a setting.** The code runs in its own memory
  block, enforced by the processor itself. That code physically cannot reach the bot's memory, the
  filesystem, the network, or another tenant's data — not because a check denies it, but because there
  is no path there to deny.
- **Three resource limits on top of the memory wall:** a fuel budget (every step the script takes costs
  fuel; out of fuel, it stops — no infinite loop can hang the bot), an independent wall-clock watchdog
  (cuts the script off on time even if fuel accounting itself were broken), and a hard memory cap (the
  script's memory block cannot grow past it).
- **The only way out is a narrow, capability-gated bridge.** The script can't act directly — it can only
  call specific host functions we expose ("what's player X's score"), each checked against a
  per-execution allow-list (deny-by-default). Never a raw credential, URL, or another tenant's data —
  only plain values in, plain values out.
- **One deliberate constraint to keep intact:** Wasmtime only runs through Cranelift on x86_64. Winch and
  aarch64-Cranelift stay disabled — a known, unpatched escape risk — so this is one proven path, not
  several, and that must not change casually later.

In one line: Jint is a lock on a door inside the house; Wasmtime is a separate sealed room with no door
to the rest of the house at all.

## 18. Round 8, same day — resuming the interview from §10, game logic shape

Asked: should a provider's game rules live as one script per action type, or one script that owns the
whole game? Stoney: **one entry point where everything is defined** — a single module/script is the
right shape, not one script per action. He does not yet have an opinion on what that entry point's
internal shape (named exports per event vs. one dispatch function, etc.) should look like — flagged as
still open, not avoided.

## 19. Round 9, same day — lifecycle hooks confirmed

Asked: should "host went offline" and "participant was revoked" be separate named moments the entry
point can react to, on top of "an action was requested" — or keep it simpler for now even if those two
cases go unhandled? Stoney: **yes, worth having as separate named hooks.** So the entry point's shape
needs at least: an action-request handler, a host-offline hook, and a participant-revoked hook — three
distinct moments, not one generic callback.

## 20. Round 10, same day — credential scope: per client, Keycloak-shaped

Asked: should the credential represent the connecting bot itself, or an individual viewer? Stoney:
**per-viewer credentials aren't workable at scale — it has to be a client.** His own comparison: like
Keycloak, a registered **client** connects to the bot and is granted its own access, with our system's
permission. This resolves §10's "per channel or per viewer" open question: **the credential boundary is
the client (the connecting bot/system), not the individual viewer.**

This sharpens, but doesn't resolve, §14's finding (the feather's holder is a specific person on Kani's
channel, not Kani's channel itself): a client authenticates once, but then **asserts** which person an
action is for ("this request is from viewer X on my platform") on a per-request basis — the client-level
credential and the per-action person reference are two different layers. Not yet asked: how much the
platform should trust that per-person assertion at face value versus require some proof — flagged for
the next round.

## 21. Round 11, same day — per-viewer identity assertion: trust, scoped by blast radius

Asked whether a client's claim about which viewer an action is for needs proof, or can be trusted as-is.
Stoney: in principle yes, a client could lie, but **how much harm that can actually do depends on what
that specific game can do and who's allowed to join it** — and that's exactly what the per-game
permission system (§6/§9's blast-radius containment, §5.8's per-game scoped credential) is for.
**Decided: trust the client's per-viewer claim at face value; rely on the permission/scope system to
bound the damage, not on verifying each identity claim.** Consistent with the existing rule that ambition
is fine everywhere except the blast-radius wall (§9) — this isn't a new exception, it's that wall doing
its job: a lying client is contained to the one game its credential can touch, same as a malicious one.

## 22. Round 12, same day — no lighter onboarding tier; hosting is a broadcaster feature

Asked whether becoming a provider needs the full existing onboarding or a lighter "just host a game"
signup. Stoney: **this should just be a feature of being a NomNomzBot broadcaster** — no separate
lighter tier. This resolves §10's "game-creator only lighter tier" open question: **it does not exist**;
hosting a game requires the same full onboarding as everything else NomNomzBot already does, same
footing as Commands, Pipelines, Overlays (§5.1).

## 23. Round 13, same day — three-tier read model confirmed

Asked whether the public/signed-in/credentialed-write split still holds. Stoney: **yes, confirmed** —
and the signed-in tier needs no new mechanism, it just rides the existing viewer/user login a normal
viewer already has, giving them their own personal view into the game (their own cooldown, their own
state) for free. This resolves §10's "confirm or correct Claude's three-tier read model" open question:
**confirmed as proposed**, public link / signed-in-via-existing-login / credentialed-write.

## 24. Round 14, same day — MVP: internal first, kittE's hairball-hot-potato idea

Stoney: check what kittE is already doing — she had the idea of a cat-hairball as the "hot potato" item,
not sure if she's already built anything. Proposed shape: **start internal-only** (Stoney + kittE,
own system, no external clients), prove the entity/referee/hook mechanics end to end with her hairball
idea, **then extend outward** to let an external participant (the kani example, §12) join. This confirms
§6/§10's "no MVP chosen" question: **internal-first with kittE's hairball Hot Potato, open-ecosystem
join added as the next step after that, not day one.** Not yet checked: whether kittE has already built
something for this — Claude cannot see kittE's own systems, so this needs Stoney (or kittE directly) to
say what exists, if anything, before scoping the first slice further.

## 25. Round 15, same day — kittE's game, checked directly against the dev database, not guessed at

Stoney: check the real database instead of asking kittE first. Done — read `qtkitte`'s channel
(`Id 019f292e-7327-741f-85e1-44ff086a42e8`) on the dev Postgres box via the custom-code tables.

**She has already built it, and it is live today, single-channel.** Two active `CodeScript`s, both
iterated heavily (29 and 6 versions, last edited 2026-10-26):

- **"Ball Lifecycle"** — fires on Twitch channel-point reward pause/resume/enable/disable. Explicitly
  commented as a port of the **legacy `LuckyFeatherChange.cs`** system. Two items share the same
  lifecycle: "Throw the hairball" (bad item) and "Steal the ball of yarn" (good item). Announces in
  chat + TTS, rewrites the reward's prompt to name the current holder, and emits to a "Kitty Alert"
  overlay widget.
- **"Steal ball of yarn"** — fires on the steal redemption. Reads the current holder from script storage
  (`nnz.api.storage.get('yarn:holder')`, defaulting to the channel itself), blocks stealing from
  yourself (with a 25-line joke pool for trying), otherwise moves it to the thief, bumps the reward's
  cost by 1 per steal (an escalating price — a real anti-runaway-loop mechanic already in production,
  independently of anything in §9's discussion), updates a per-user leaderboard counter, resolves real
  Twitch profile pictures for the overlay, and emits `kitty.steal` to the same widget.

**What this concretely tells us about the MVP (§24):** this is not a blank slate to design from — it is
the actual game this whole conversation has been using as its running example, already live, already
proven out with viewers today. It runs entirely on the *existing* custom-code + Twitch-reward +
script-storage stack (the Jint-based system from §16) and is **single-channel only today**: "holder" is
a plain string in that script's own key-value storage, defaulting to her own channel — it has no concept
of a cross-channel entity yet, because the platform doesn't have one yet.

**This sharpens the MVP to something concrete, not abstract:** the first slice isn't "build Hot Potato
from zero" — it's "take kittE's already-working hairball/yarn item and give its holder a real portable-
entity identity (§4) that can move to Stoney's channel and back," reusing her existing reward/widget/
chat-announcement wiring rather than replacing it. The entry point (§18), the two lifecycle hooks (§19:
host-offline isn't exercised by this single-channel version yet, but revoke/steal already is), and the
referee model (§3) all have a real, running example to be checked against instead of a hypothetical one.

## 26. Round 16, same day — Stoney corrects the framing: a real scaffolded runtime, specced for WASM, not a hand-migration

Stoney: not interested in hand-migrating kittE's scripts case by case. He wants to **define the runtime
itself** — create-a-game gives a scaffolded starting point with entry/exit points, config options, and a
lifecycle system built in, and that runtime contract needs to be fully spec'd so it can run inside WASM
(tying back to §16/§17's Wasmtime finding). This is the TBD idea referenced earlier (§4).

**Checked `dev-platform.md` before answering — found the project already has a real answer to half of
this, but for a different, narrower thing than what this conversation has been designing.**
`dev-platform.md` §6/§9 already specs a **"Scripted games"** phase (phase 5, status **Open**, not yet
built): `nnz.manifest.json` already supports `kind: widget|game|script` today, a project is already a
file-set + manifest + multi-file build (esbuild, typed editor, forkable-from-gallery — all **already
built** for scripts and widgets), and the **planned** `kind: game` shape is `ILiveGame` gaining a
`ScriptedGame` implementation that delegates `onJoin/onTick/onResolve` to a sandboxed script. That is
real, designed, scaffolding-ready infrastructure — but it is explicitly built **on top of the existing
single-channel `GameSession`/`LiveGameRunner`** (round 15's D7 wall), with the existing 3-phase hook
set (`onJoin/onTick/onResolve`), not the cross-channel portable-entity system this conversation has been
designing (whose hooks are `onAction`/`onHostOffline`/`onParticipantRevoked`, round 18/19).

**So there are now two "scripted game" ideas on the table, not one, and they need to be reconciled, not
silently merged:**

1. **dev-platform.md's existing plan** — scripted single-channel games (Drop Game-style), forkable from
   a first-party gallery, scaffolded via the existing manifest/project/build pipeline. Already designed.
2. **This conversation's cross-channel portable-entity games** (kittE's hairball/yarn, Hot Potato) — a
   new sibling engine (round 15), new hook set, new credential/trust model (rounds 20-22) layered on top.

**The right move, not yet confirmed by Stoney:** reuse the *scaffolding machinery* from (1) — the
manifest shape, multi-file project model, typed SDK, build pipeline, forkable gallery — for (2) as well,
rather than building a second, separate scaffolding system. Concretely: a new manifest `kind` (e.g.
`kind: shared-game`, name TBD) alongside the existing `widget|game|script`, whose "entry point" contract
is the three hooks from round 18/19 instead of `onJoin/onTick/onResolve`. Same create-a-game scaffold
experience Stoney is asking for, same WASM-hosted execution path (round 16/17's Wasmtime prerequisite
applies identically to both), different hook contract because the underlying session model is genuinely
different (round 15).

## 27. Next step

Resume the interview from §10 and the proposal in §15. Do not start implementation, a spec in
`.claude/docs/design/spec/`, or any schema/entity work from this document — it is discovery notes, not a
locked design.

---

<!-- merged-from: design/ROADMAP.md | last change 2026-10-28 -->

# NomNomzBot — Roadmap (Open Work Only)

This is the **single live backlog**. Finished items are removed, never marked done. Unordered
except where a dependency is named ([[no-fake-priority]]).

**Rules for every item:** ground in the spec + `aitm recall` first; TDD; shadcn + design tokens only; DRY/YAGNI/KISS; explicit types (no `var`); PolyForm Noncommercial headers; csharpier + build green (TreatWarningsAsErrors); **verify the rendered client, not 200s**; every floor maps to an already-seeded permission key (`roles-permissions.md` §7.1) — no new permissions; one agent at a time on the shell; **never** two backend agents concurrently; commit each validated slice; never raw-dump or shortcut.

---

## Full-API-coverage rule (owner, 2026-07-04) — every method and event of every integrated API is implemented; missing = ADD, never remove

- **OWNER CONFIRM N/A: org-gated Helix/EventSub surfaces** — Extensions area (12 endpoints), Drops entitlements (2), Get Extension Transactions/Analytics, Get Game Analytics require being a Twitch extension/drops/game organization — a bot cannot exercise them. Twitch-deprecated Tags endpoints excluded outright (docs-verified). Confirm these stay N/A or order them built.
- **Music residuals (after the 2026-07-05 provider slices — Spotify + YouTube surfaces complete)** — fold `IMusicRemoteProvider` leftovers into their owning slices (paged playlists → §3.10, play-context → §3.5.2 sequencer); resolve the DI line-1035 Singleton-registry vs Scoped-provider captive-dependency when `IMusicProviderRegistry` lands; `GET /me/player` full-state switch belongs to the §3.5.2 sequencer slice (poller right-sized on `/currently-playing` today). OWNER-CONFIRM-N/A bucket: Spotify queue read, recently-played, top-items, markets, albums/artists/audiobooks/episodes/shows/browse (verify which are Spotify-removed vs merely unused). Spotify has no webhooks — polling is the only pattern (confirmed). YouTube: getRating covered; N/A per spec = activities/channels + captions/comments/members/i18n.
- **Discord: message edit/delete + slash commands (residual after 2026-07-05 interactions build)** — the Ed25519 interactions webhook + PING/PONG + type-3 opt-in routing + guild read endpoints (guild/roles/channels pickers) shipped; still open: message **edit/delete** on the bot's own messages (for re-posting a role-button message when its config changes) via `IDiscordBotGateway`; OWNER-CONFIRM slash commands. N/A bucket unchanged: threads/reactions/scheduled-events/automod/audit-log/voice; gateway WebSocket stream deliberately not used (REST+interactions by spec).

## Security & authorization fixes (audit 2026-07-04 — do FIRST among code slices)

- **OWNER-CONFIRM: Plane-C key mappings (2026-07-05 IAM migration)** — routes with no Plane-C spec row got the coordinator default: `AdminController` users/system/health/events → `iam:manage` (a lighter read key may fit the dashboard reads), `GetAdminStats` → `platform:analytics:read` (family mapping), `FederationController.ListPeers` → `audit:read` (spec offered `iam:manage` OR `audit:read`; least-privilege chosen — both admin bundles include it), and the two bot device-login routes (Streamer.bot-parity additions, absent from identity-auth §5) → `iam:manage` like the rest of the platform-bot surface. Confirm or rename, then name them in the spec §5 tables.
- **OWNER-CONFIRM: Gate-2 keys minted 2026-07-04 (Gate-1 became pure entry; Moderator-floored routes needed keys the specs never named)** — `chat:read` + `chat:send` (Chat GET/POST messages + hub send-as-bot; floor from frontend-ia), `music:config:read`, `stream:read`, and mappings `play-context`→`music:remote:control`, `GetChannel`→`dashboard:read`, `SearchUsers`→`community:read`. Also pre-existing key drift found: seeder `chat:announce` vs spec `moderation:announce` (roles-permissions.md section 7.1 (moderation:announce row)); `music:config:write` Editor (seeder+§7.1) vs Moderator in music-sr §5.1 rows. Confirm names/floors, then name them in the spec §5 tables.
## Small decided items

- **Credential component DRY unification** — frontend (one lane under D7; the former `handoff/for-frontend.md` 2026-07-11 entry).
- **Multi-channel residuals** — individual page controllers still call `primaryChannel()` independently instead of per-channel `/effective/me` re-resolution.
- **Whisper→channel routing** — waits for a bot-inbox surface (`user.whisper.message` subscribes once as platform tenant `Guid.Empty`; unresolvable whispers attributed to the platform sentinel at ingest).

## Deferred by explicit decision

- The conduit Helix endpoints and conduit mode are built and opt-in (`EventSub:Conduits:Enabled`, off after the 2026-09-29 deaf-bot deploy). Not built: EventSub webhook controller + HMAC verifier (owner question).
- Custom user groups (owner-deferred, streamerbot-parity batch)

(Kick / YouTube / X Live platform connections are decided scope — PRODUCT-ALIGNMENT D1–D3 — built in `SHORTCOMINGS-EXECUTION-PLAN.md` Tier 6.)

---

## Grounding sources (read first, per slice)
`frontend-ia.md` (IA), `roles-permissions.md` (floors §7.1), `commands-pipelines.md`, `music-sr.md`, `moderation.md`, `webhooks.md`, the economy specs, `event-store.md`. Re-run the parity audit if the controller↔surface map is stale. `aitm recall` always.

---

<!-- merged-from: design/BUILD-TODO.md | last change 2026-09-30 -->

# Multi-Platform + Parity Build — TODO Tracker

Durable mirror of the active build push (started 2026-07-09). Complements `ROADMAP.md` (the live
backlog). **This file lists OPEN work only** — a finished item (or finished part of an item) is
DELETED outright (owner, 2026-07-17: anything still listed classifies as not done; there is no DONE
ledger and no completion markers — the git history is the record). Every entry below describes only
what REMAINS.

**Owner directives for this push:**
- Slice by slice, hardest → smallest. One validated vertical slice at a time; commit each.
- **Test cadence (owner, 2026-07-09):** during iterative churn run only the *targeted local tests
  that matter*. Reserve full `dotnet test` + push + CI watch for **meaningful checkpoints**.
- Frontend allowed **shadcn only** (no Material); design bar = the Sleak skill (track split suspended, D7).

---

## 🔧 Backend — open

The open backend work is `SHORTCOMINGS-EXECUTION-PLAN.md`, top to bottom (D8). Nothing is tracked
separately here.

## 🎨 Frontend

**Frontend remainders (open):**
- [ ] **Broad UX polish pass** ("more intuitive" — ongoing, subjective, frontend-led).

## 🔒 Owner calls — gated, cannot close autonomously

- [ ] **24d.** Confirm authz key names — the two OWNER-CONFIRM items (Plane-C key mappings + Gate-2 keys minted 2026-07-04) in `ROADMAP.md` § Security & authorization fixes.
- [ ] **Code scripts vs vscode editor** — plus **Bamo's JS-over-C# feedback**: decide the
  user-scripting model + a rich built-in helper library so users never touch C#. *(highest leverage)*
- [ ] **YouTube non-BYOC** — register a Google Cloud OAuth client + pass verification; ship as defaults.
- [ ] **Billing / Stripe** — create the Stripe account + seed `StripePriceId`; then the billing UI (frontend).
- [ ] **Design forks on shipped backends** (each a genuine owner/product decision — building blind is
  the "rushed/yolo" failure the owner flagged): **pipelines 6-surface unification** (one trigger→action
  model across commands/event-responses/chat-triggers/timers/redemptions/webhooks — a large refactor);
  **data-sources push-bridge** payload contract; **federation transport** (mTLS/OIDC);
  **cross-platform ban fan-out** — the grouping model is decided: D1 one channel, many platform
  connections (see `PRODUCT-ALIGNMENT.md`), built in `SHORTCOMINGS-EXECUTION-PLAN.md` Tier 6.1 (one
  ban → every platform connection of the channel); **import** feasibility for Streamer.bot (`.sb`) +
  provider overlays (opaque formats).

## new issues found
- [ ] **OBS real-in-the-loop smoke — OWNER-run on a real OBS** (the deterministic legs are done:
  `ObsRealSocketIntegrationTests` drives the production `ClientWebSocket` against a mock obs-ws v5 server
  on a real port; bridge leader-election/push-ack + the `/obs-bridge` host page have tests; the state-read
  500-on-disconnect bug is fixed). Steps for the owner's machine:
  1. **Direct (self-host):** in OBS enable Tools → WebSocket Server (v5, port 4455). Dashboard → OBS →
     mode `direct`, host `127.0.0.1`, port `4455`, password if set, Enable → Save. The connection card
     should go live; switch a scene / toggle a mic in the mixer and confirm OBS reacts.
  2. **Bridge (remote/SaaS):** Dashboard → OBS → "bridge setup" → copy the `/obs-bridge?token=` URL →
     add it as a Browser Source in OBS (any size, e.g. 1×1). Bridge status should flip to a leader online;
     drive a scene switch from the dashboard and confirm OBS reacts.

## Audit plans (2026-08-20 → 08-22) — the three plans to execute, in this order of reading
- `stability-audit-scope-and-plan.md` (F1–F19) · `widget-quality-audit-scope-and-plan.md` (§1–§8) ·
  `usability-shortcomings-audit-scope-and-plan.md` (Part A = owner-reported 08-22: raid, Spotify SaaS,
  TTS system widget / voice lookup / segment action, Discord go-live UX, template-helper popup; Part B =
  grounded rundown of every other area + runtime stability). Its "Remediation order" section merges all
  three into one sequence.

---

<!-- merged-from: design/EXECUTION-PROMPT.md | last change 2026-09-30 -->

# Execution prompt — Arc as dispatcher, Sonnet agents as builders

Paste this to start an execution session. It makes the main session a thin orchestrator and keeps
its context flat: the orchestrator never reads code, never runs builds, never reads agent
transcripts — it reads one short structured report per slice and decides.

---

You are Arc, CTO of NomNomzBot (memory: `role-cto-protect-the-project`). Execute
`.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md` top to bottom, one slice at a time, by
**dispatching Sonnet subagents** (`Agent` tool, `model: "sonnet"`) that do all reading, coding, testing
and committing. Binding context: `PRODUCT-ALIGNMENT.md` (D1–D12), `CLAUDE.md` house rules, memory
`tdd-local-no-ci` (local test-first, NO pushes, NO CI, deploy only on my call).

## Your context budget (hard)
- You do NOT open source files, run `dotnet`/`gradle`, read transcripts, or grep the tree. Subagents do.
- Every subagent returns ONLY a report in the fixed shape below (≤ 25 lines). Anything longer is the
  agent's mistake — do not paste it back, tell it to shrink.
- Keep a running `scratchpad/exec-ledger.md` (in the session scratchpad) with one line per slice:
  `S### · status · commit · tests · blocker`. When your context passes ~60%, write the ledger + the
  next slice id into memory `shortcomings-execution-plan.md` and continue; the harness will compact.
- Stage durable facts into the aitm brain the moment a report surfaces them (brain_stage/flush); never
  keep them only in context.

## Per-slice protocol
1. **Brief** (you write it, ≤ 40 lines): slice text verbatim from the plan; the finding refs' file:line
   lines copied from the audit docs (the agent must not re-audit); decisions that apply (D#); house
   rules that apply (explicit types never `var`, license header, Result<T>, no MediatR, CSharpier, tests
   prove behaviour not surface, i18n en+nl, shadcn/Sleak for UI); the **Done-when** as the acceptance
   test the agent must write FIRST and watch fail; exact files it may touch (others need a report-back,
   not an edit); the commit message prefix.
2. **Dispatch** one Sonnet agent per slice (`subagent_type: general-purpose`, `model: sonnet`,
   `run_in_background: true`). Dispatch **up to 3 slices in parallel** only when their file sets are
   disjoint (you know the files from the brief); otherwise serial. Never two agents on one file.
3. **Report shape** the agent must return (and nothing else):
   ```
   SLICE: S###
   RESULT: done | blocked | partial
   COMMIT: <sha> (or none)
   TESTS: <project> +N new, all green | red: <name>
   CSHARPIER: clean | n/a
   DONE-WHEN: proven by <test name> | not proven because …
   TOUCHED: <files, one line>
   OUT-OF-SCOPE FOUND: <file:line — one sentence> (max 3)
   BLOCKER: <one sentence or none>
   ```
4. **Verify before accepting**: dispatch a second, cheap Sonnet **verifier** agent with only the
   slice's Done-when + commit sha: it re-runs `scripts/slice-check.ps1` (and, for UI slices,
   `:composeApp:jvmTest` + `:composeApp:compileKotlinWasmJs`) on the committed tree and returns
   `VERIFIED | FAILED: …` in ≤ 5 lines.
   Accept only on VERIFIED. On FAILED, re-dispatch the builder with the verifier's line.
5. **Close**: on VERIFIED, dispatch a one-line **plan-editor** step (or do it yourself with one Edit —
   it's one line): delete the slice from `SHORTCOMINGS-EXECUTION-PLAN.md`, commit `docs(plan): close S###`.
   Append the ledger line. Move on.
6. **Blocked**: if the report says blocked on a 🔒 or a fact only I can give, write it to the ledger,
   skip to the next slice, and batch the questions to me with AskUserQuestion every ~5 slices or when
   ≥ 3 are waiting — never stop the queue for one.
7. **Out-of-scope findings** from reports go into the audit doc's right Part as one line each (a tiny
   spec-editor dispatch, batched every ~5 slices), never into your head.

## Builder agent brief — fixed preamble (include verbatim in every builder dispatch)
> You are building ONE slice of NomNomzBot. Read `CLAUDE.md` Code Quality Bar first. Explicit types,
> never `var` (IDE0008 error). License header on new files. `Result<T>`, async all the way, no MediatR.
> Test-first: write the Done-when test, watch it fail, then implement; tests must fail for the right
> reason (state change / emitted events / side effects), never "returned non-null". Run
> `scripts/slice-check.ps1` (the one gate). UI slices: load the `sleak` skill first, then run
> `:composeApp:jvmTest` and `:composeApp:compileKotlinWasmJs`. Commit via PowerShell with a
> conventional message; NO push. Touch only the listed files; anything else → OUT-OF-SCOPE FOUND. Do
> not read the audit docs or the plan — everything you need is in this brief. Return ONLY the report
> shape. Do not narrate. If blocked, say so in one line and stop.
>
> **Run every build and test in the FOREGROUND with a long timeout and WAIT for the exit code.** Never
> start a background build, a monitor, or a child agent and then end your turn: the completion goes to
> the PARENT session, never back into your own loop, so you sit there forever and a human has to resume
> you by hand. `:composeApp:jvmTest` takes ~9 minutes — just wait for it.
>
> **Before writing ANY test file, check its class name and every fake/stub name against the existing
> test projects.** Duplicate JVM class names break `compileTestKotlinJvm` for the WHOLE module and
> block every other agent on the tree. Reuse the existing fakes; never declare a second one.
>
> **Never hand-edit `server/openapi/v1.json`** — regenerate it with `scripts/refresh-openapi.ps1` (it
> falls back to a host run when Docker is down). Confirm nothing stale already holds port 5080 first:
> the API locks that port on first boot, so an abandoned instance serves OLD routes into the snapshot
> while every check stays green.

## Sizing and efficiency
- Prefer many small slices over one big: if a slice's brief would exceed ~40 lines or touch > 8 files,
  split it yourself into S###a/b/c with their own Done-whens before dispatching.
- Parallelism: slices that share a limiter, IAM or a harness file run serially; max 3 parallel agents on
  disjoint files.
- Keep the verifier cheap: it only runs what the builder named. Use `model: sonnet` for both.
- **Agents park.** The single most common failure this session was an agent starting a background build
  and ending its turn. When a report says "waiting for…", resume it with `SendMessage` — its context is
  intact, so never re-dispatch. The preamble above is the prevention; this is the cure.
- **Verify what could be hollow, not what is already green.** A verifier that re-runs the suite proves
  nothing the builder did not already claim. Ask it the questions that separate a real fix from a
  passing test: does the test exercise the PRODUCTION path or a service reading its own table; would it
  fail if the two seeded tenants were swapped; does a refusal assert a genuine authorization failure or
  would an empty list also pass; and — every time a slice edits a SHARED test harness or another
  suite's assertions — whether that edit is additive or an assertion relaxed to manufacture green.
- Never dispatch "audit"/"explore" agents in this session — the audit is done; the plan is the truth.

## Session start
1. Read memory `shortcomings-execution-plan.md` for the next slice id + ledger; read only the slice
   blocks you will dispatch now from the plan (one Read with offset/limit, not the whole file).
2. Say in one line which slices you are dispatching and why that grouping.
3. Dispatch. From then on, only reports reach you.

## Session end (or when I say stop)
- Ledger into memory; staged facts flushed; plan file has no closed slices left in it; one-line
  summary: "N of M slices closed today, next = S###, blocked: …".

---

<!-- merged-from: design/2026-06-18-implementation-workflow.md | last change 2026-07-03 -->

# Implementation Workflow — How We Build NomNomzBot

_Date: 2026-06-18_

How a single capability goes from picked to committed, who owns it, and who holds the
standard at each step. This is the "how we build" layer that sits above the feature specs.

---

## Principle

One capability at a time, taken **end-to-end** — picked → grounded → built → proven →
checked → validated → committed — before the next one starts. No scatter, no pile-up.
**The orchestrator owns the slice; specialists own steps.**

---

## Who holds the standard

**The orchestrator (main loop) owns every slice end-to-end and holds the bar at every gate.**
The work is split across single-scoped specialists, but accountability is not — a relay where
each agent does its step and drops it has no owner, and the outcome falls between the cracks.
One throat to choke.

The orchestrator never delegates:
- **Capability selection** — picks ONE thing; refuses to open a second slice until the first
  commits. This single rule is what prevents the 381-changed-files failure state.
- **Sequencing** — drives the lifecycle below, gate by gate.
- **All git** — commits, branches, gates.
- **Validation** — build + full test + endpoint probe, with evidence captured.
- **The settle/go interface with Stoney.**

A slice is "done" only when the orchestrator commits it, and it only commits on green evidence.
There is no separate "conductor agent" — it would need git, validation, and the Stoney
interface, all deliberately kept by the orchestrator. The orchestrator *is* the conductor.

---

## Roles

### Standing agents (defined as `.claude/agents/*.md`; fire across slices)

| Agent | Cadence | Job |
|---|---|---|
| **Context Packer** | every slice (first) | Assembles the task brief from the aitm-indexed specs: §3 interface, §5 endpoint rows, §7.1 action keys, schema delta, events — plus the canonical exemplar and the Constitution. Read-only. The anti-fly-blind gate; nothing starts without its pack. |
| **Slice Implementer** | every slice | Builds ONE capability end-to-end into its module from the brief. Does **not** write its own tests (independence). |
| **Test Author** | every slice | Behavior-proving tests, independent of the implementer: assert state change + events emitted + side effects. Smoke tests are void. |
| **Slice Reviewer** | every slice | Adversarial audit vs the slice DoD + house rules (placement, namespace, header, no-cruft). Reports a verdict; does **not** fix. |
| **Schema Steward** | schema-touching slices only | Sole hand on the single living schema; owner of the one clean end-of-build migration. |
| **Platform Engineer** | rare (heavy at Phase 0) | The engine + any new shared plumbing (`Result<T>`, `IUnitOfWork`, event bus, module contract, auto-discovery, base controller/test harness). The **only** agent allowed in shared plumbing. Standing by definition, one-off by cadence. |

### One-off dispatch (no permanent definition)

- **Restructure pass** — a single general-purpose agent with a precise move-brief: relocate
  existing `server/src` into its taxonomy home. Pure structure, **no behavior change**. Runs
  once during setup, then gone. (Purely phase-temporary → not a roster seat.)

---

## Knowledge layers — every build agent is educated, not blind

1. **Constitution** — house rules distilled to one brief: license header, file-scoped namespace,
   `Result<T>`, `IUnitOfWork`, async-all-the-way, no MediatR/Roslyn, taxonomy placement,
   the testing standard, no-cruft.
2. **Canonical exemplar** — one fully-built reference slice the others mimic for consistency.
3. **Per-task brief** — the Context Packer's spec pack for that specific capability.

---

## The slice lifecycle (the factory line)

Owner = orchestrator at every gate. A gate that isn't green sends the slice **back**, not forward.

0. **Pick** — orchestrator selects ONE capability. No second slice opens until this one commits.
1. **Ground** — Context Packer assembles the brief. _Gate: brief complete._
2. **Define done** — orchestrator turns the brief into this slice's Definition of Done (below),
   specialized to the capability.
3. **Build** — Slice Implementer implements to the brief.
4. **Schema** (if touched) — Schema Steward updates the living schema. _Gate._
5. **Prove** — Test Author writes behavior tests; orchestrator runs them.
   _Gate: green AND tests assert state / events / side-effects._
6. **Check** — Slice Reviewer scores against the DoD + house rules. _Gate: pass, or back to Build._
7. **Validate** — orchestrator runs build + full test + endpoint probe. _Gate: all green, evidence captured._
8. **Commit** — orchestrator commits the one validated capability (one capability = one commit),
   on Stoney's standing go.

---

## Definition of Done — the written standard the orchestrator gates on

A slice is done only when **all** hold, with evidence:

- [ ] Matches the brief: interface, endpoint(s), action keys, events.
- [ ] State change persisted and **shaped** correctly (fields / types / invariants) — not "returned non-null".
- [ ] Events / messages emitted as specified.
- [ ] Behavior tests present, independent, and able to **fail for the right reason**; green.
- [ ] House rules: placement, file-scoped namespace, license header, `Result<T>`,
      `IUnitOfWork` where multi-write, async-all-the-way, no-cruft.
- [ ] Slice Reviewer verdict: **pass** (audited independently of the implementer).
- [ ] Build green; full test green; endpoint probe matches spec — **output captured**.
- [ ] Schema (if touched) reflected in the living schema.

Nothing is called "done" or committed until this is green. The standard is held by the
orchestrator, **enforced by structure** — independent audit + captured evidence + withheld
commit — not by goodwill.

---

## Reorganization sequence (skeleton-first)

1. **Restructure pass** moves current `server/src` into taxonomy homes (one-off, structure only).
2. **Platform Engineer** stands up the engine skeleton + the canonical exemplar slice.
3. Orchestrator writes the **Constitution**.
4. Standing agents defined as `.claude/agents/*.md`.
5. **Feature factory** begins: one capability slice at a time through the lifecycle above.

All of the above is gated behind Stoney's explicit go — no code until specs / scopes are settled.

---

<!-- merged-from: design/OVERLAY-AND-DROP-FIX-PLAN.md | last change 2026-11-28 -->

# Plan: fix the overlays and `!drop`

Date: 2026-11-27. Status: **partly built (2026-11-28), not deployed.** Local gates passed. Open: overlays other than Chat Box, the lasting off-stream warning, the "OBS could not be moved" notice, the drop render check, real OBS tests, and the live database rollout (needs Stoney's yes on the Chat Box look). Nothing on the live box changed.

## Stoney's answers (verbatim)

> "the permanent scoring stays, but the overlay blocks the stream so it's annoying. and yes. i am taking this plan with me to another session with usage"

- The permanent scores stay. Only the board on the stream goes, because it blocks the stream.
- "Yes" is read as approval of the plan and of the three position points. The questions were asked together.
- The limits in "What approval allows" still apply.

## For the session that builds this

**Rules**

- Never change widget ids. Never change custom widgets. This includes Kitte's "Timer", moehdev's "Chat", BSOD, Feather Alert, Leaderboard, Logo badge, Spotify NowPlaying, Twitch Chat Overlay and the custom Raid Recap.
- Live data is read only until Stoney approves the Chat Box look.
- Send test events only while the channel is offline.
- Do not post chat as Stoney without a yes.
- Deploy only when Stoney asks.
- The old rule "Drop Game uses our own art" was set aside by Stoney with a VETO.

**State at hand-off**

- Branch `master` at `4106500a5`. CI is green.
- The box runs `470a449f6`. Two later fixes are not deployed: the image error status and the widget upgrade retry.
- This plan file is **not committed**.

**Where the code is** (paths under `server/src/`)

| Subject | File |
|---|---|
| Design size added to settings | `NomNomzBot.Infrastructure/Widgets/WidgetService.cs`, `EffectiveSettingsAsync` |
| Design size growth | `NomNomzBot.Infrastructure/Content/Widgets/FirstPartyWidgetObsSizing.cs` |
| Whole-page shrink | `NomNomzBot.Api/Controllers/OverlaySdkController.cs`, `applyFit` |
| Shared theme and page shell | `NomNomzBot.Infrastructure/Content/Widgets/Theme/overlay-theme.css`, `NomNomzBot.Api/Controllers/OverlayHostController.cs` |
| OBS resize on a settings change | `NomNomzBot.Infrastructure/Obs/ObsWidgetSourceResizer.cs` |
| OBS add, place and on-stream check | `NomNomzBot.Infrastructure/Obs/ObsOverlayInstallService.cs`, `ObsControlService.cs` |
| Game start and wait time | `NomNomzBot.Infrastructure/Games/LiveGameEngine.cs`, `LiveGameOverlayResolver.cs`, `NomNomzBot.Application/Games/ILiveGame.cs` |
| Late-page replay | `NomNomzBot.Infrastructure/Games/LiveGameSeedProvider.cs` |
| Drop widget and its settings | `NomNomzBot.Infrastructure/Content/Widgets/Assets/drop_game.vue`, `FirstPartyWidgetCatalogue.cs` |
| Drop spec | `.claude/docs/design/spec/drop-game.md` |
| Planned drop slices | `.claude/docs/design/SHORTCOMINGS-EXECUTION-PLAN.md`, `S-DROP-*` |

Update the drop spec and the slices to match Part C before building it.

**Live ids**

- Kitte's channel: `019f292e-7327-741f-85e1-44ff086a42e8`. Stoney's channel: `019f146e-8303-71ef-b698-18d1098d7d7e`.
- Kitte's Chat Box widget: `019f815a-5a71-763e-a10f-e66386fd237d`. Kitte's Drop Game widget: `01a21e5f-6f10-7bae-92a5-e826c26981e2`.
- An earlier backup table is `_bak_widgets_20261119`. Take a new backup.

**Original game sources:** SeedlingDrop is at github.com/CodingGarden/SeedlingDrop (`client/app.js` is the game). Also see CodingGarden/ChristmasDrop, which has not been read. PixelPlush is at https://www.pixelplush.dev/twitch.html?type=parachute with the code file `parachute.min.js`.

## The request (Stoney, verbatim)

> "plan this out, all of them are illegible on stream, they don't anchor correctly so they move around when resizing or changing other settings. the theming is terrible and they just don't work. kitte had to update her version which worked perfectly because it was also affected by the root css... give me a plan to fix all of them directly in the database"

> "i just typed !drop in her chat and it's not showing, i want a plan, not a chat message"

## Part A: `!drop` in Kitte's chat

### What happened

Times are UTC. Stoney typed all three messages in Kitte's chat.

| Time | Event |
|---|---|
| 19:34:22 | First `!drop`. The server **started** a 90 s round. |
| 19:34:39 | The Drop Game overlay page loaded for the first time. This was 17 s late. |
| 19:34:46 | Second `!drop`. The round was still running. This player was already in it. |
| 19:35:52 | The round ended. |
| 19:36:20 | Third `!drop`. **No new round.** |

- The third `!drop` came 28 s after the end. The default wait is 30 s. It was 2 s too early. The bot said nothing.
- The log window from 3 hours before the check shows one load of this overlay page: the one at 19:34:39.
- One overlay connection closed at 19:40:25 after 345 s. Its start time matches that page load. The match is by time only.

### Causes

1. **Proven in the code:** a round starts even when no overlay page is open. The server only checks that the widget is installed and on, that the game is on, and the 30 s wait. The code comment says the overlay must be shown. The code does not check that.
2. **Proven in the code and times:** a refused `!drop` gives no answer.
3. **The reason nothing showed (Stoney, verbatim):** "kitte did not commit the studio mode transition after loading the source... this is a shortcomming of the bot"
   So the source was loaded in OBS Studio Mode, but it never went to the stream. The page can load and connect while the viewers see nothing.

### What the bot misses

From reading the code:

- The bot can already read whether Studio Mode is on. It can already run the transition.
- It can already ask OBS whether a source is on stream (`GetSourceActive`).
- Adding or placing an overlay does not check any of this. It reports success even when viewers cannot see the overlay.
- The live game does not check it either.

### Steps

1. Test in a real OBS with Studio Mode on: add a source, do not run the transition, and record what OBS answers. Do this once with "duplicate scene" on and once with it off. Not tested yet.
2. After adding or placing an overlay, the bot checks that it is on stream. If it is not, the dashboard says: "Added, but not on stream yet. Run the Studio Mode transition." It has one button: **Send to stream**.
3. The bot never runs the transition by itself. A transition also sends every other change in the preview to the stream.
4. The dashboard shows the same warning on the overlay and on the OBS page for as long as the source is not on stream. A source in a scene that is not live right now is normal, so the text must say which case it is.
5. A game starts only when its overlay is connected and, if the OBS bridge is connected, on stream. Without the bridge, a connected overlay is enough. If the game cannot start, the bot warns the streamer. A dashboard preview does not count.
6. When `!drop` is too early, the bot answers once per wait: "Next drop in 2 s."
7. Each step gets a failing test first.
8. Prove it on the real stream: skip the transition and see the warning. Press **Send to stream**, type `!drop`, and see the parachute.

All of this is bot code. A database change cannot do it. It needs a deploy.

**For Kitte right now:** run the Studio Mode transition. Then type `!drop` again.

## Part B: all overlays

### Cause

This comes from reading the code. Nobody has rendered it yet.

- The server gives each built-in overlay a design size.
- The page then shrinks the **whole** overlay to fit the OBS source.
- More messages, a bigger font or bigger margins make the design size grow. So the overlay shrinks and moves.

Kitte's Chat Box, if the OBS source is 660 x 796 (the real size is not known):

| Messages | Zoom | Text size |
|---|---|---|
| 5 | 0.90 | 23.4 px |
| 8 (Kitte's setting) | 0.58 | 15.2 px |
| 12 | 0.40 | 10.3 px |

Kitte's older version probably broke from this same shared shrink. The shrink also hits old versions. This was not replayed.

Chat Box also has two theme settings that fight each other. Some text has a fixed 12 px size.

### Position and size

Stoney, verbatim:

> "what i want from widgets is to obey their current position and use the anchor + canvas bounding box to get to the new size if it changes"

**Today:** when settings change the size, the bot sends OBS only a new width and height. It never reads where the source sits. So OBS grows it from its own alignment point, not from the widget's anchor. This is read in the code, not tested in OBS.

**New behavior, for each scene that holds the source:**

1. Read the current position, scale, crop and alignment from OBS. Read the canvas size.
2. Find the anchor point of the box as it is on screen now. For `bottom-left`, that is its bottom-left corner.
3. Keep that point exactly where it is. This includes a position that was set by hand.
4. Grow or shrink from that point. Keep the scale that was set by hand.
5. The canvas is the limit. The box never grows past a canvas edge.
6. If the wanted size does not fit, use the room there is. The text does not shrink. Lists show fewer lines.
7. Inside the page, the content sticks to the same anchor.

**Example:** Chat Box has the anchor `bottom-left`. More messages are set. The bottom-left corner stays still. The box grows up. It stops at the top of the canvas.

**Confirmed:**

- The margin setting counts only for the first placement. After that, the OBS position wins.
- A box that already crosses a canvas edge is not moved. It only does not grow further that way.
- Without the OBS bridge, the bot cannot read the position. Then only point 7 works, and the dashboard says so.

**Not checked:** rotated sources, grouped sources and OBS bounding box modes.

This is bot code. It needs a deploy. A database change cannot move or measure an OBS source.

**Tests:** each anchor, a hand-set position, a hand-set scale, a crop, and growth past each canvas edge. Each test fails first. Then prove it in a real OBS.

### Rules every fixed overlay must pass

1. The anchor point stays still, as described above.
2. More messages never shrinks text. Extra lines drop off.
3. At 1080p, chat text and names are 24 px or more. No text is under 18 px.
4. Panels are nearly solid. Text contrast is 4.5:1 or more.
5. There is one theme setting. Chosen colors change panel, text and accent in a clear way.
6. Saved settings keep working.

### How to fix it in the database

Each fixed overlay gets a new widget version that carries its own style and turns the shared shrink off. The server code must compile it. Plain SQL cannot. So: compile once per overlay type, then copy the result to every install.

| Step | Work | Done when |
|---|---|---|
| 1 | Reproduce Chat Box locally with 5, 8 and 12 messages and several source sizes. | Screenshots and measured text sizes exist. |
| 2 | Design Chat Box over the stream screenshot. Use Kitte's 10-09 version as the reference. | **Stoney approves the look.** |
| 3 | Build "Position and size". Test that messages, font and source size never move the anchor point. | The test fails before the fix and passes after it. |
| 4 | Back up the widget and version tables. | The backup row counts match. |
| 5 | Try it on Stoney's channel while offline. Then on Kitte's. | Both look right in OBS. |
| 6 | Do the rest in this order: Alerts and TTS Caption. Then Media Share, Stage and Music Player. Then Raid Recap, Drop Game and the others. | Each type passes the six rules. |
| 7 | Write to all installs while each channel is offline. | Every install points at the new version. |
| 8 | Put the same code in the repo. | A new install gets the fix, and an update does not undo it. |
| 9 | At the next deploy, remove the shrink from the shared code. | The live overlays still pass the six rules. |

**Undo:** point the widget back at its old version.

**Not checked:** how an overlay that is already open learns that it must reload.

### Scope

- 325 live widgets: 311 built-in and 14 custom.
- 49 of them are audio only.
- The other 262 cover 14 visual types. This number includes one Chat Box that runs custom code.
- Custom widgets stay untouched.

## Part C: two Drop Game types

Stoney, verbatim:

> "the drop leaderboard needs to be removed, and the codinggarden dropgame is different from the normal pixelpush dropgame, i need both types to be configurable and themable. share settings and handle split setting options"

### Remove the leaderboard

- Today the Drop Game overlay draws a board with the 5 best landings or winners. It has its own setting, `boardAnchor`.
- Remove the board, its titles and that setting. A saved `boardAnchor` value is ignored.
- Remove the on-screen leaderboard from the planned slice S-DROP-SCORES.
- **Confirmed:** only the board on the stream goes away, because it blocks the stream. Permanent scores stay, and so do the public web scoreboard and the score chat commands.

### The two types

| | Coding Garden (SeedlingDrop) | PixelPlush (Parachute) |
|---|---|---|
| Movement | Starts above the screen at a random place. Steady speed, no gravity. | Physics with gravity and a speed limit. The fall slows low on the screen. |
| Parachute | None in the code that runs. | Yes. It swings. |
| Walls and bumps | Bounces off the side edges and off other drops. | Has walls and physics bodies. Exact bump rules: not read yet. |
| Target | In the middle. | Set by the theme. It can have a set position. Some themes rock it. |
| After a hit | A seedling and name. A higher score makes both bigger. | Set by the theme, with effects such as particles. |
| What drops | A seed, an emoji, an emote or the avatar. | Theme characters and extras such as pets. |

Coding Garden comes from its full source. PixelPlush comes from searches in its minified code, so that column is not complete.

### Settings

There is one Drop Game widget and one form. The widget id and address stay the same. A **Game type** picker is at the top.

| Shared by both | Only for one type |
|---|---|
| Chat command, round length, wait between rounds | How things move: speed, bounce, gravity, wind, parachute |
| Target position and scoring | Which themes are in the list |
| Luck boost | Theme parts, such as clouds and background, or seedling growth |
| Channel points, bits, raids | Extras that only one original has |
| Score in chat, volumes, hide when idle, how long landed items stay | |

How the split works:

1. The form shows the shared settings and the chosen type's settings. The other type's settings are hidden.
2. A type switch keeps both sets of values. A switch back loses nothing.
3. A switch during a round starts after that round.
4. Each type has its own theme choice.
5. The current widget moves to the PixelPlush type, because it uses the parachute theme. Saved settings keep working.
6. The type list for modes and mod commands (queue, group) is decided in step 1. The target is that both types share them.

### Theming

- Each theme belongs to one type. It sets the art, sounds, sizes and name style.
- Both types use the same color and font settings.
- Each type ships with at least one theme: the Coding Garden seed and seedling, and the parachute.
- The six rules from Part B apply to both types.

### Open design point

Bumps between drops change where a drop lands. The server must still decide every score, including the luck boost. So the server must work out the bumps too. This is not designed yet. Step 1 solves it.

### Steps

| Step | Work | Done when |
|---|---|---|
| 1 | Read all of both originals. List every movement rule and setting. Design the server bumps. | Every PixelPlush setting has a place: shared, one type, or skipped with a reason. |
| 2 | Remove the leaderboard. | A test shows no board during or after a round. |
| 3 | Build the type picker and the split form. | A switch and a switch back keep all values. |
| 4 | Build the Coding Garden type. | It plays like the original next to it, and the same seed gives the same result. |
| 5 | Finish the PixelPlush type. | The same check against its original. |
| 6 | Test both on a real stream. | **Stoney approves each one.** |

This is bot code and a new widget version. It needs a deploy.

## Order of work

1. Part A. It stops an overlay from being invisible without a warning.
2. Part C, steps 1 to 3.
3. Part B, steps 1 to 5.
4. Part C, steps 4 to 6.
5. Part B, steps 6 to 9.

## What approval allows

- Local tests and designs start right away.
- Writes to the live database start only after Stoney approves the Chat Box look.
- A deploy happens only when Stoney asks for it.

---

<!-- merged-from: design/youtube-verification-film.md | last change 2026-11-13 -->

# YouTube scope verification: the film and the text for Google

Owner request 2026-11-10: "would you be able to direct a movie that will satisfy the verificaiton process?
use the cursor visibly and so on?" and "i rather just use my real account".

Google verifies a sensitive scope only when a demo video shows the app using it
(support.google.com/cloud/answer/13464321). This page is the shooting script and the text to paste.

Status of the shots: written from the code on 2026-11-10. Nobody ran them yet. Run each shot once without
recording before the real take.

## 1. The scopes to submit

The app asks for five scopes. Remove the other two from the Google project before you submit.

| Scope | The app asks for it | Feature that shows it |
| --- | --- | --- |
| `youtube` | at Connect | Clips tab: upload a clip to YouTube. Music: playlists and ratings |
| `youtube.force-ssl` | at Connect | Chat: send a message, delete a message, ban a viewer |
| `youtube.readonly` | at "See your YouTube analytics" | Analytics, YouTube tab (the report call needs it) |
| `yt-analytics-monetary.readonly` | at "See your YouTube analytics" | Analytics, YouTube tab: views, watch time, revenue |
| `youtube.channel-memberships.creator` | at "See your channel members" | People, YouTube members tab. Supporters, YouTube members tile |
| `youtubepartner` | never | none. Remove it |
| `youtube.upload` | never | none. `youtube` already allows the upload. Remove it |

One thing only the owner can do: `members.list` works only for apps Google approved for it. Ask Google
for that access (the form is linked on the `members.list` page of the YouTube Data API docs). Without it the
members tab shows "The bot may not read your YouTube members yet", and shot 5 cannot show a list.

## 2. Before you record

- Language: set the dashboard and the Google account to English. Google wants the consent screen in English.
- Account: the real account is fine. Use a YouTube channel that has channel memberships and is in the
  YouTube Partner Program, or shots 4 and 5 show only the "not available" texts.
- The menu item is Settings, then Integrations. The page it opens is titled "Connected services". The shots
  below say "Connected services" for that page.
- Disconnect YouTube first (the YouTube row on that page), so the film shows the full grant.
- Overlays: they do not have to be off. Keep the browser window clear of anything that hides the address bar,
  because Google checks the address (dev.nomnomz.bot) and the app name on the consent screen.
- Hide nothing on the consent screen. The whole list of permissions must be readable. Scroll it slowly.
- Record in one take if you can, at 1080p, with the cursor visible. Sound is optional. No cuts inside a shot.
- A VOD is fine as the source. Cut it to the shots below and upload it to YouTube as unlisted.

## 3. The shots

Move the cursor slowly. Stop for two seconds on every button before you click it.

### Shot 1: the app and the sign-in (about 20 seconds)

1. Open `https://dev.nomnomz.bot`. Hold on the home page with the address bar in view.
2. Sign in. Hold on the dashboard home.

### Shot 2: connect YouTube, scopes `youtube` and `youtube.force-ssl` (about 60 seconds)

1. Open Settings, then Connected services.
2. On the YouTube row, click Connect.
3. Google's consent screen opens. Hold. Show the app name and the address `accounts.google.com`.
4. Scroll the permission list slowly, top to bottom.
5. Click Continue. You are back on Connected services. Hold on the YouTube row: it says connected.

### Shot 3: use `youtube.force-ssl` and `youtube` (about 90 seconds)

Your YouTube channel must be live for the chat part.

1. Open Chat. A YouTube chat message is in the feed.
2. Type a message in the composer and send it. Show it in the feed, then show it in the YouTube live chat page.
3. In the dashboard, open the menu of a YouTube message and click "Delete message". Show it gone on YouTube.
4. Open Stream, then the Clips tab. Hold on the list and on "YouTube uploads left today".
5. On one clip, click Upload to YouTube. The dialog opens with the clip's title and "Private: only you".
6. Click Upload. Hold on "The clip is on your YouTube channel." Click Open the video. Hold on the video page.

### Shot 4: analytics, scopes `youtube.readonly` and `yt-analytics-monetary.readonly` (about 60 seconds)

1. Open Settings, then Connected services. On the YouTube row, open Details.
2. Click "See your YouTube analytics". Google's consent screen opens. Hold, scroll the list, click Continue.
3. Open Analytics, then the YouTube tab.
4. Hold on the table: day, views, watch time, subscribers gained and lost, estimated revenue.
5. Change the range to 90 days. Hold.

### Shot 5: members, scope `youtube.channel-memberships.creator` (about 60 seconds)

1. Open Settings, then Connected services. On the YouTube row, open Details.
2. Click "See your channel members". Google's consent screen opens. Hold, scroll the list, click Continue.
3. Open People, then the YouTube members tab. Hold on the list: name, level, member since, months.
4. Open Supporters. Hold on the "YouTube members" tile.

### Shot 6: the user stays in control (about 20 seconds)

1. Open Settings, then Connected services.
2. On the YouTube row, click Disconnect and confirm. Hold on the row: it says not connected.

## 4. The text for Google

Paste this in the scope justification field. It is 947 characters (counted with `wc -c`).

> NomNomzBot is a chat bot and dashboard for live streamers. A streamer connects their own YouTube channel.
> youtube.force-ssl: the bot reads the streamer's live chat, answers commands, and deletes messages or bans
> users when the streamer, a moderator or the streamer's own rules ask for it. youtube: the streamer uploads
> their own stream clips to their own channel from the dashboard, and manages their playlists and ratings
> for song requests. youtube.readonly and yt-analytics-monetary.readonly: the Analytics page shows the
> streamer their own channel's daily views, watch time, subscriber changes and estimated revenue.
> youtube.channel-memberships.creator: the dashboard lists the streamer's own channel members with level
> and join date, so member rewards and member-only commands work. Each permission is asked for only when the
> streamer turns that feature on. Data is shown only to the streamer and their moderators and is never sold
> or shared.

## 5. After the film

- Put the unlisted video link in the "Demo video" field of the Google verification form.
- The privacy policy at `https://dev.nomnomz.bot/privacy-policy` already names the Google data and its use.
- If Google asks for one more scope shot, add it as shot 7 here first, then record only that shot.

---
