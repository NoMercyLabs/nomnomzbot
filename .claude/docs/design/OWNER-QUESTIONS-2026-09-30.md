# Owner questions from the 2026-09-30 documentation realignment

Product or policy choices held back from the realignment. Each line is the question and the recommended answer. Nothing here is confirmed by Stoney yet. Answer by number; an answered line is deleted from this file and applied where it belongs. Options that lost against the recommendation are dropped.

1. Sleak wording in CLAUDE.md: attribute "one primary action per group" to the project and add section eyebrows as Sleak's third core rule. Decide the disabled-button policy separately.
2. "No NoMercyBot left in code": add a carve-out for references to the OLD bot as an import source (`%LOCALAPPDATA%\NoMercyBot`) or history.
3. aitm vs Grimora: confirm which one is in use now. If Grimora replaced aitm, rewrite the HARD aitm memory first.
4. Team & Track section in CLAUDE.md: keep it (resume-later rule, D7 annotation already marks it suspended).
5. CI and local test policy: newest memory wins. Per commit `slice-check`; `verify-tree` at checkpoints; push validated batches in the background; fix red at once. Rewrite the CLAUDE.md CI Gate, watch-ci, build-server and EXECUTION-PROMPT to match.
6. Commit sign-off (`-s`): keep the rule and enforce it with a `.githooks/` hook plus a CLAUDE.md line.
7. License header on EF migrations: exempt generated migrations (IDE0073 none for the Migrations folders).
8. Portable hooks: make scoped-rules checks `$CLAUDE_PROJECT_DIR`-relative, untrack `settings.local.json`, ship `.claude/settings.json`.
9. PRODUCT-ALIGNMENT D3 wording: reword "later announcement-target feature" to "not in scope; tracker idea" (D9 forbids deferred framing).
10. LeadModerator: confirm "Lead Moderator" as the display name everywhere (ladder Moderator < LeadModerator < Editor < Broadcaster), add the glossary row, run S-LEADMOD-APP-RENAME for the remaining "Super Mod" text in server and dashboard (`SHORTCOMINGS-EXECUTION-PLAN.md:1148`, `benchmarks/dashboard-ia.md:45`).
11. Database schema: extendable ("design baseline; code is truth for built tables"), with an Implementation status table. `2026-06-16-database-schema.md:3` still says LOCKED.
12. Data access: bless `IApplicationDbContext` for services; add one slice for the 16 controllers.
13. `docs/bot-capabilities.md`: retire it (git rm, point at FEATURES.md).
14. Channel model (D1): fix the `Channel.cs` comment now; add a slice to drop `Channel.Provider`/`ExternalChannelId` after S019.
15. jsonb: bless the `ProviderCompatibilityExtensions` shim; drop the ban.
16. Legacy tables still mapped: keep/fold/drop per table; retire only `ChannelSubscription` and `Permission` now.
17. Song-request target model: hybrid. Bump band plus `PerStreamLimit`; the sequencer goes to the tracker as an idea.
18. YouTube song requests without a player: refuse until a player exists, then build the IFrame driver as its own slice.
19. Trust scoring: adopt shipped editable `TrustPolicy` weights and one subscriber key.
20. Music action floors: align the docs to the seeds (per 609ae0fc2).
21. Platform-authored "system" widget initiative: delete it (shipped is per-channel copy plus reset-to-default).
22. D9 deferred framing in plan, ROADMAP, commands-pipelines (Cronos, channel.views, economy tokens), event-store 9.1, discord tiered ping, federation reserved handlers, gdpr-crypto, scaling-qos 8.3, chat-decoration 7TV live sync, frontend "mobile later", deployment-distribution SaaS phases 2-3, frontend-ia Templates page: decide each as recommended; global search becomes a tracker idea.
23. Backend libraries: bless the shipped stack (Serilog, xunit 2, Newtonsoft), swap FluentAssertions for AwesomeAssertions, delete dead FluentValidation and Mapster references. (`2026-06-16-decisions-resolved.md` item 7 already says Serilog stays.)
24. Unbuilt infrastructure (HybridCache, OTel, MessagePack backplane, KMS, Garnet, DistributedLock, Cronos, Testcontainers, OpenIddict, DataProtection key ring): mark "not built by decision"; pin StackExchange.Redis explicitly.
25. Error contract: keep the `{status, message, code, args}` envelope; drop RFC 9457 wording.
26. GDPR erasure: implement hashing of platform user ids, with the moderation carve-out (`ErasureService` keeps `TwitchUserId`/`ProviderUserId`).
27. Retention wording: reword "nothing is removed on a timer" (telemetry is pruned).
28. Channel deletion after 30 days: reword the "unrecoverable" dialog now; decide the purge job together with erasure.
29. Lawful basis for D4 free viewer accounts: consent plus contract via ToS.
30. Token custody: fix the web wording now; build OS-keychain custody for desktop as a slice (if a desktop client returns; the KMP app is removed).
31. D12 impersonation on self-host: amend D12 to the shipped rule (not mode-gated, gated by `user:impersonate`).
32. Work queue: `SHORTCOMINGS-EXECUTION-PLAN.md` is the single queue. ROADMAP = unsliced owner-confirm items. HISTORICAL banners on the old build order (deleted) and the 2026-08-22 audit. Order: open runtime/security, stream-facing, admin + authoring, the rest.
33. Postgres row-level security: drop it; add an arch test that confines `IgnoreQueryFilters`.
34. Onboarding spec: rewrite to the as-built `/system/setup` wizard.
35. Pipeline triggers, `wait_for_event`, limits: adopt shipped semantics plus a `MaxTotalActions` slice.
36. Template grammar: single brace is final (`FunCommandPresets` still uses `{{user.name}}`).
37. Commands-pipelines: build `CommandUsage` writes plus regex hardening; drop the 8 unbuilt events.
38. Per-platform targets (D1): define the model in S032 and label docs "Twitch path only" until then.
39. Webhook gaps: rewrite dedupe/retry to as-built; build the taint bag and per-endpoint limits.
40. Who may author code scripts: restore Broadcaster plus permit (seed says Moderator, not grantable).
41. Sandbox hardening (worker process, metering, fetch allowlist, PII allowlist, Wasmtime on SaaS): queue the first three now.
42. Script language: plain JS plus `.d.ts` (executor is JS-only; `Language` defaults to "typescript").
43. Moderation spec: rewrite to as-built.
44. Numeric role levels in request DTOs: replace with names, starting with `ChatFilterDto`.
45. `AppSetting` table: drop it (three specs depend on a table that does not exist).
46. Realtime audience routing and the clock ban: class groups plus a user-lane slice; soften the clock rule.
47. Stream tools: build `set_stream_metadata` as a slice; delete presets, scheduled changes and extensions.
48. TTS: fix the `[Range(1,500)]` cap, drop the audio store, re-key `UserTtsVoice` in Phase 5.
49. Design system: update the spec to shipped; delete the Figma reference note (done).
50. Widgets: document shipped catalogue and surfaces; delete link auto-embed.
51. Discord triggers `new_clip`, `schedule`, `milestone` have no producer: label them in the UI now, build in S056.
52. Event-store unbuilt interfaces (replay, snapshot, shred-linker, idempotency): delete them.
53. Federation inbound route and OpenIddict issuer: out of scope (D8).
54. Live-ops mirror: cut it; add 4 pipeline actions.
55. Spam defence: document shipped; queue replay preview.
56. Stripe metered usage reporting (no-op): delete it for now.
57. EventSub SaaS webhook transport: delete the design (conduit is WebSocket-based, opt-in).
58. Fulfil/refund redemptions: gate the routes with the `reward:redemption:*` keys (routes use `reward:manage` today).
59. Scaling-qos sections 2-5 and 7: cut to tracker ideas.
60. OBS replay buffer and virtual cam floor: change D6 to match `obs:control` (Moderator).
61. Community/dashboard: fix the failing-followers degrade (empty list, 0 count) only; no service layer.
62. Frontend IA: update the spec; merge Alerts into Event Responses.
63. Dev platform editor: vendor Monaco same-origin; cut phases 5-6 to ideas.
64. Live-games startup widget check: delete the sentence (D5 art-gated games).
65. Stream Deck pairing: add D9 (device flow) to `stream-deck.md` and supersede D7.
66. Widget SDK: rewrite the spec to shipped `window.NomNomz`; types from `EventCatalog`.
67. Custom events in the catalog: one `custom.data` entry; Moderator write floor.
68. Backend taxonomy: bless `Contracts/<area>` and `Common`; add a namespace = folder check.
69. Pronouns: proportionate consent, cache fix, document the seeder.
70. Media share: expose `subOnly` plus the tier cap.
71. Sound clips: document shipped; add a write-expensive upload rate limit.
72. Engagement: rename the legacy `ViewerTwitchUserId` columns; always upsert state while triggers are off.
73. Deploy path: CI calls `switchover.ps1`; `ship.ps1` = sync plus verify.
74. Live overlay token: rotate `Channel.OverlayToken` at a quiet moment (stored in plaintext in memory; every OBS source using the old URL must be updated). Stoney picks the timing.
75. wolfwave song-request code: get the grant in writing and check licence compatibility first; ideas only until then.
76. Drop game mechanic: skill-based timing instead of pure RNG.
77. Historical docs: delete the workflow doc (move its DoD into dispatch-a-builder); label saas-flow sections 1-2 TARGET; keep the two frontend history docs.
