# Interface Spec Set — Index

Every subsystem spec binds to the locked schema `../2026-06-16-database-schema.md` (Domains A–R) and the same
conventions: namespace `NomNomzBot.*`, .NET 10 / EF Core 10, `Guid BroadcasterId`, `Result<T>`,
`StatusResponseDto<T>`/`PaginatedResponse<T>`, Newtonsoft app-JSON, deployment-profile DI adapters. The
subsystems have shipped, so the live route list is `server/openapi/v1.json` and each spec's §5 table.

`_GAP-AUDIT.md` is the readiness gate; open work lives in `../ROADMAP.md` and `../SHORTCOMINGS-EXECUTION-PLAN.md`.
`data/spam-seed-corpus.md` is seed data.

| Subsystem | Doc | Owns (schema domains) |
|---|---|---|
| Platform conventions | `platform-conventions.md` | P.11–P.13, Q.3, O.9 (cross-cutting) |
| Identity & Auth | `identity-auth.md` | A.1–A.5, E.1–E.4, Q.1 (co-own) |
| Roles & Permissions | `roles-permissions.md` | B.1–B.5, C.1–C.5, O.9 |
| Twitch Helix | `twitch-helix.md` | (projection over A.2/F.x/E.1) |
| Twitch EventSub | `twitch-eventsub.md` | F.4, F.7–F.9, O.1, O.1a, O.4, Q.3 |
| Rewards | `rewards.md` | F.5, F.6 |
| Analytics | `analytics.md` | M.1–M.4, M.7, M.8 |
| Commands & Pipelines | `commands-pipelines.md` | G.2, G.2a, G.3, H.1–H.7, I.1, I.2, M.5 |
| Pipeline Control Flow | `pipeline-control-flow.md` | H.2 PipelineStep (ParentStepId/BlockKind/BlockConfigJson) |
| Pipeline Tree Model & Editor | `pipeline-tree-and-editor.md` | H.2/H.3 deltas |
| Quotes | `quotes.md` | G.5 |
| Giveaways | `giveaways.md` | G.6–G.10 |
| Engagement Triggers | `engagement.md` | G.11, G.12 |
| Custom Events & Data Sources | `custom-events.md` | G.13 |
| Per-Viewer Data Store | `per-viewer-data.md` | G.14 |
| Custom Code (T3) | `custom-code.md` | H.5, H.6, H.7 |
| Chat-message decoration | `chat-decoration.md` | — (enriches the chat fragment tree) |
| Moderation | `moderation.md` | J.1–J.11, O.8 |
| Spam & Bot Defense | `spam-defense.md` | extends J.* |
| Economy | `economy.md` | K.1–K.11, L.1–L.3 |
| Live Games | `live-games.md` | K.9a GameSession |
| Music & Song Requests | `music-sr.md` | L.4–L.9, E.5, E.6 |
| Media Share | `media-share.md` | L.10, L.11 |
| TTS | `tts.md` | P.1–P.5 |
| Widgets & Overlays | `widgets-overlays.md` | P.6–P.9 |
| OBS Control | `obs-control.md` | P.14 |
| VTube Studio Control | `vtube-studio.md` | P.19 |
| Sound System | `sound-system.md` | P.18 |
| Stream Admin + IPC | `stream-admin.md` | F.10, F.11, A.5, C.x, P.12, P.13 |
| Platform Admin | `platform-admin.md` | — (Plane-C admin surface; `saas` mode, NoMercy Labs only) |
| Discord | `discord.md` | P.10 |
| Supporter Events | `supporter-events.md` | P.15, P.16 |
| External Automation API | `automation-api.md` | P.17 |
| Stream Deck Integration | `stream-deck.md` | — (reuses P.17; generic device pairing) |
| Stream Deck Plugin | `streamdeck-plugin.md` | — (client artifact) |
| Music Automation Controls + control grid | `music-automation-controls.md` | L.x music ops; `MusicControlLayout` |
| GDPR & Crypto | `gdpr-crypto.md` | O.5–O.7, O.10, Q.1, Q.2, O.1a |
| Monetization & Billing | `monetization-billing.md` | N.1–N.7 |
| Event Store | `event-store.md` | O.1–O.4, O.1a, Q.3 |
| Federation & OIDC | `federation-oidc.md` | D.1–D.3 |
| Scaling, Fairness & QoS | `scaling-qos.md` | O (`CommandLogEntry`) |
| Webhooks | `webhooks.md` | H.8–H.10 |
| Import/Export & Marketplace | `marketplace.md` | H.11 |
| Code-execution sandbox | `code-execution-sandbox.md` | — (security deep-dive over H.5–H.7) |
| Backend structure (rulebook) | `backend-structure.md` | — |
| Rollout & Updates (rulebook) | `rollout-updates.md` | — |
| Deployment & Distribution (rulebook) | `deployment-distribution.md` | — |
| Onboarding & Setup | `onboarding-setup.md` | `DeploymentProfile.SetupCompletedAt` |
| Integration OAuth (Spotify/YouTube) | `integrations-oauth.md` | — |
| Community & Dashboard | `community-dashboard.md` | — (read-only aggregation) |
| Pronoun Provider | `pronouns.md` | A.1 `Users.AltPronounId` |
| Broadcaster Live-Ops | `broadcaster-liveops.md` | — (Twitch is the system of record) |
| Dashboard Chat Client | `chat-client.md` | — |
| Chat Box redesign | `chat-box-redesign.md` | — (overlay look, built, not rolled out) |
| Developer Platform | `dev-platform.md` | — (unifying layer over custom-code, sandbox, widgets, automation) |
| Platform Identity | `platform-identity.md` | A.x `UserIdentity`, `PlatformConnection` |
| Widget SDK | `widget-sdk.md` | — |
| Frontend Vue foundation (stack, V rows, client contract, first-run gate) | `frontend-vue-foundation.md` | — |
| Frontend Vue components / page map | `frontend-vue-components.md`, `frontend-vue-page-map.md` | — |
| Frontend IA | `frontend-ia.md` | — |
| Frontend Design System | `frontend-design-system.md`, `frontend-design-system.catalogue.md` | — |
| Editor UX rules | `editor-ux-rules.md` | — |
| Role login scopes | `role-login-scopes.md` | — |
| Template helpers catalogue | `template-helpers-catalog.md` | — |
| Capability parity research plan | `capability-parity-research-plan.md` | — |
| Drop game | `drop-game.md` | — |
| Raid recap | `raid-recap.md` | — |

**Conventions (glossary, binding — `../PRODUCT-ALIGNMENT.md`):** **channel** = the tenant (`BroadcasterId`), one channel spanning many **platform connections** (Twitch/Kick/YouTube/X); **broadcaster** = the human owner role; **event response** = "when X do Y" config, an **alert** is only the on-air notification it produces; **widget** = the artifact, **overlay** = the OBS page rendering widgets, **system surface** = a channel-owned non-gallery page; spell **Gate-1 / Gate-2 / Plane-C** exactly so; the bot **types** in chat and **speaks** via TTS.

All cross-spec seams the 2026-06-16 consistency review found (interface ownership, schema gaps, naming, DTO and adapter-pair completeness) were resolved, one canonical owner per seam; the review text is in git history.
