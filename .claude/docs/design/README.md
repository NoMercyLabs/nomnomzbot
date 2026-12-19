# Design docs: index and old-name map

Internal design and planning notes. The published docs are a separate repo (`nomnomzbot-docs`). The binding product statement is `PRODUCT-ALIGNMENT.md`. The live route list is `server/openapi/v1.json`. Open work lives in `SHORTCOMINGS-EXECUTION-PLAN.md`; every old gap-audit band is resolved, so there is no separate gap audit.

Glossary (binding, from `PRODUCT-ALIGNMENT.md`): channel = the tenant (`BroadcasterId`), one channel spanning many platform connections (Twitch, Kick, YouTube, X). Broadcaster = the human owner role. Event response = a "when X do Y" config; an alert is only the on-air notification it produces. Widget = the artifact, overlay = the OBS page rendering widgets, system surface = a channel-owned non-gallery page. Spell Gate-1, Gate-2 and Plane-C exactly so. The bot types in chat and speaks via TTS.

Spec conventions: namespace `NomNomzBot.*`, .NET 10 / EF Core 10, `Guid BroadcasterId`, `Result<T>`, `StatusResponseDto<T>` / `PaginatedResponse<T>`, Newtonsoft app JSON, deployment-profile DI adapters. Each spec binds to the locked schema in `spec/data-schema.md`.

## Files

| File | What it holds |
|---|---|
| `PRODUCT-ALIGNMENT.md` | Binding product decisions D1-D12, glossary, domain table |
| `SHORTCOMINGS-EXECUTION-PLAN.md` | The one work queue: 26 steps, landing rules, open decisions, every package left (remaining work only) |
| `plan-2026-12-19/` | Sources of that queue: the old plan rows with their checked status, the UI inventory, and the findings on both editors |
| `owner-words.md` | Stoney's verbatim quotes, dated |
| `debloat-log.md` | What each de-bloat round cut, with proof |
| `research.md` | Research that led to decisions |
| `benchmarks.md` | Competitor and feature benchmarks (read by `scripts/check-benchmark-ledger.py`) |
| `audits.md` | Usability, stability and design audits and plans |
| `parity-ledger.md`, `capability-ledger/` | Legacy-parity and capability ledgers (scripts read them) |
| `../reference.md` | Repository layout, tech stack, architecture, env vars, common tasks |
| `spec/*.md` | The spec files below |
| `spec/pipeline-editor.md`, `spec/overlay-editor.md` | Design and build slices of the two visual editors (PE and OE packages) |

## Spec files and the schema domains they own

| Spec | Owns (schema domains) |
|---|---|
| `spec/pipelines-commands.md` | G.2, G.2a, G.3, H.1-H.7, I.1, I.2, M.5, G.13, P.17 |
| `spec/code-execution.md` | H.5-H.7 plus the sandbox security deep-dive, widget SDK, developer platform |
| `spec/data-schema.md` | All domains A-R; event store O.1-O.4, per-viewer data G.14, GDPR and crypto O.5-O.7, O.10, Q.1, Q.2 |
| `spec/twitch-platform.md` | F.4, F.7-F.9, O.1a, O.4, P.11-P.13, P.15, P.16, A.x UserIdentity, PlatformConnection |
| `spec/identity-access.md` | A.1-A.5, B.1-B.5, C.1-C.5, D.1-D.3, E.1-E.4, O.9 |
| `spec/moderation.md`, `spec/economy-engagement.md`, `spec/music.md`, `spec/voice-sound.md`, `spec/widgets-chat.md` | Feature lane (J, K, L, P.1-P.9, P.18, G.5-G.12) |
| `spec/frontend.md`, `spec/integrations.md`, `spec/platform-ops.md` | Frontend, integrations (P.10, P.14, P.19, H.8-H.10), platform ops (N.1-N.7, H.11) |
| `spec/data/spam-seed-corpus.md` | Seed data |

## Old short name to new file

Section names inside a merged file equal the old short name, so a citation such as "see `event-store.md`" is the `## event-store` section of the new file. Code comments that cite a spec by short name stay valid through this table.

| Old short name | New file |
|---|---|
| commands-pipelines, pipeline-control-flow, pipeline-tree-and-editor, custom-events, automation-api, template-helpers-catalog, 2026-06-16-custom-command-execution | `spec/pipelines-commands.md` |
| code-execution-sandbox, custom-code, widget-sdk, dev-platform | `spec/code-execution.md` |
| 2026-06-16-database-schema, event-store, per-viewer-data, gdpr-crypto, 2026-06-16-gdpr-and-data | `spec/data-schema.md` |
| twitch-eventsub, twitch-helix, platform-conventions, platform-identity, supporter-events, broadcaster-liveops, 2026-06-16-stack-and-dependencies | `spec/twitch-platform.md` |
| identity-auth, roles-permissions, role-login-scopes, federation-oidc, 2026-06-17-saas-architecture-flow, 2026-06-16-deployment-profile, 2026-06-16-decisions-resolved | `spec/identity-access.md` |
| frontend-design-system, frontend-design-system.catalogue, frontend-ia, frontend-vue-components, frontend-vue-foundation, frontend-vue-page-map, community-dashboard, onboarding-setup, editor-ux-rules | `spec/frontend.md` |
| integrations-oauth, discord, webhooks, obs-control, stream-deck, streamdeck-plugin, vtube-studio, media-share | `spec/integrations.md` |
| platform-admin, admin-console-map, deployment-distribution, rollout-updates, scaling-qos, backend-structure, marketplace, monetization-billing, analytics, stream-admin | `spec/platform-ops.md` |
| ui-restructure-research, capability-parity-research-plan, old-bot-pipeline-capability-analysis, youtube-verification-film, youtube-without-oauth-or-key, OWNER-QUESTIONS, user-flow-behavioral-spec | `research.md` |
| benchmarks/*.md (11 files) | `benchmarks.md` |
| sleak-review, usability-inventory, usability-shortcomings, stability, widget-quality, code-editor-ide audit plans, ui-page-drawings, ui-placement-ledger, DESIGN-CONSISTENCY-PLAN, OVERLAY-AND-DROP-FIX-PLAN, GOAL-BRIEF, BUILD-TODO, ROADMAP | `audits.md` |
| docs/reference/*.md (11 files) | `../reference.md` |
| dashboard-owner-words | `owner-words.md` |
| moderation, spam-defense, spam-seed-corpus, raid-recap, raid-defence-spec, massban-research, moderation-safety-research | `spec/moderation.md` |
| music-sr, music-automation-controls, music-playback-determinism | `spec/music.md` |
| economy, rewards, giveaways, engagement, drop-game, live-games, shared-game-platform, quotes, pronouns | `spec/economy-engagement.md` |
| tts, sound-system | `spec/voice-sound.md` |
| widgets-overlays, chat-decoration, chat-box-redesign, chat-client | `spec/widgets-chat.md` |
| LEGACY-PARITY-LEDGER, eventsub-fixtures-vs-docs | `parity-ledger.md` |
| capability-ledger R3/R6/R9 and domains/*.md | `capability-ledger/capability-ledger.md` |
| spec/_INDEX, spec/_GAP-AUDIT | this file |
