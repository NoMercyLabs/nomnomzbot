# De-bloat log (2026-12-13)

Every removal of an open item carries a sha or a file:line proof. Items without proof stayed. Git history keeps every removed line.

## plan (SHORTCOMINGS-EXECUTION-PLAN.md)

| item | verdict | proof |
|---|---|---|
| S-ADMIN-2..9, S-MOD-REVERSAL-VISIBLE closed narrative | condensed | 78f816eb 6b342371 debe2e42 b2111281 84e6c9be 8010cda2 ddbf75bf f04bf82c d191bc3e b36f42b3 e0e766be 2bfad340 e8edf91a ceb9b7c4 97a25e60 a785f8ce 0c6d017f 922073d7 d1a9b897 5e227dea b165fe50 cdca15cf; PlatformContentController.cs, AdminBillingController.cs |
| S-UF-T1b Edge default | removed | TtsConfig.cs:41; TtsConfigOptions.cs:36; 81180c0e4 |
| S-UF-X4a 403 FORBIDDEN_ACTION | removed | ForbiddenActionResultHandler.cs:31 |
| S-UF-X2c | condensed | ConfirmDialog.vue:44; ChannelManagementView.vue:297,308 |
| S-UF-F7b, F7c | removed (KMP only) | app/ removed 2026-10-21; no splash hold in dashboard/src |
| S-UF-F7a | condensed | views/site/login/i18n/en.json:48 |
| S-UF-A5c | condensed | EventResponsesController.cs:203; fe43ae5a8 |
| S-UF-N1a, A5b, N5b, I3a | removed (KMP only) | no alerts route, no Back sign-out in dashboard/src |
| S-UF-I3b | removed | ChannelManagementView.vue:293-304 |
| S-UF-I3c | condensed | 15fab49ce; ChannelsController.cs:711 |
| S-UF-O1b | removed | ff5d70f58 a3138a0df |
| S-UF-N4b | removed | router/accessGuard.ts |
| S-UF-X8a | removed | 5a3689df0 |
| S-UF-O5b, I3f, I6a, I6d | removed | ObsView.vue:13-14; event-journal/i18n/en.json:316; channel-points/i18n/en.json:4; FeaturesView.vue:98-135 |
| mass-ban "no client for 15 endpoints" | condensed to 6 | dashboard/src/api/massBanOptIn.ts bans.ts protectionStatus.ts lockdown.ts chatFilters.ts |
| about 190 Kotlin refs in slice text | rewritten to Vue paths and vitest | requirements kept |
| 360 slice ids with docs(plan) close commits | checked: no stale rows left | git log --grep 'docs(plan)' |

Open for a later pass: Phase 4 and 6 row-by-row checks, mass-ban block lines ~1600-1800, about 40 lines saying jvmTest or "compose test".

## audits-ledger

| file | item | verdict | proof |
|---|---|---|---|
| stability-audit | section 1 fixed findings | removed | 85e7e3ee de582e91 f707dce4 |
| stability-audit | F5 F15 F2 F8 F6 F7 F9 F10 F17 F18 F19 | kept | file:line in doc |
| widget-quality | drop-game analysis | removed | superseded by SeedlingDrop, spec/drop-game.md |
| widget-quality | ChatScreen.kt item, old verdict table | removed | app/ removed 2026-10-21 |
| code-editor-ide | Volar, @lib, script settings, defineSettings, strict lint, test-event library, preview stage | removed | dc1c0c71f 96191a028 88e1bb9b6 c03cf0686 b9cb58649 efe81f3a6 d3fc1dea9 b663952fb |
| code-editor-ide | web-globals ledger | removed | 1625d49 d77f002 d794787 |
| usability inventory | A2.1, PermissionChangedEvent, AutoMod keys, SendSettingsChanged, Rent leak, lease tests, public-SR spam | removed | AuthService.cs:570, PermissionService.cs:174, AutoModerationHandler.cs:102, WidgetBuildLifecycleHandler.cs:33, JintVueSfcCompiler.cs:115, 68624fd50 |
| usability inventory | all .kt/KMP items | removed | app/ removed 2026-10-21 |
| shortcomings audit | C3 youtube.force-ssl | removed | OAuthProviderRegistry.cs:230-239 |
| shortcomings audit | B3 WarningAcknowledged | removed | WarningAcknowledgedBroadcastHandler.cs:23 |
| shortcomings audit | other server items | kept, not re-verified | |
| capability-ledger | R2 and others | kept | scripts check-coverage.mjs, check-join.mjs, gen-action-table.mjs read R2; no S-CAP commits; S-CAP-SEC-1/2 removed (dropped 2026-11-29) |
| findings-ledger | compliance erasure, rotate-key, cross-tenant-signals UI | removed | dashboard/src/api/adminDataRequests.ts:54, adminSystem.ts:69, adminTrustSafety.ts:115 |
| admin-and-authoring | Swing editor, GDPR console | removed | KMP removed; AdminDataRequestsView.vue |

## decisions-research

| file | item | verdict | proof |
|---|---|---|---|
| OWNER-QUESTIONS-2026-09-30 | options text, KMP-only Q57 (801 to 81) | condensed | KMP removed 2026-10-21 |
| moderation-safety-research | survey, feature tables, closed slices (1890 to 100) | condensed | 69725c253 f3a3525f5 5a624c93c aa9387cb0 205a63f80 212cf764c 78de225ea 768691879 b677d037b 9ca6f6af1 807711043 e57b7b46a c77171578 354fc68a1 930f0a665 |
| massban-research | survey (113 to 36) | condensed | b4469c099 17fc5fa02 |
| ui-restructure-research | sec 1, 9 (KMP), 12, 14 (570 to 354) | removed | KMP removed |
| benchmarks | code-editor 2 rows, dashboard-ia 1, moderation-tools 1, drop-game 8, pipeline-editor 5, chat-display 9 | partial to have | d4b40d4ac b0d078dc1 a3eaa1ae5 69725c253 24cc0ea26 121fba79a ce1eeecd5 fd13bda27; chat-display: dashboard/src/views/dashboard/chat/chatDisplay.ts:20-50 |

## spec-core

| file | item | verdict | proof |
|---|---|---|---|
| 2026-06-16 twins: discord-notifications, event-store, roles-and-permissions | twin removed | folded into spec/discord.md, event-store.md, roles-permissions.md | |
| deployment-distribution | wasmJs/KMP, LanDiscovery | removed | BundleDashboard in NomNomzBot.Api.csproj |
| database-schema | changelog (about 140 lines); F.12/F.13 tables | removed | every table is in the schema body; no ActivePolls in server/src |
| gdpr-and-data, deployment-profile, custom-command-execution twins | kept | unique decisions or outside referrers |

## spec-features

| file | item | verdict | proof |
|---|---|---|---|
| 2026-06-16 twins: economy, moderation, frontend, frontend-structure | removed | spec twins cover them; KMP removed 6c03ba6ad |
| frontend-vue-foundation | KMP verdict, step 8 | removed | 6c03ba6ad |
| frontend-design-system | Kotlin/Compose (421 to 138) | rewritten for Vue | dashboard/src/lib/accent.ts, styles/shadcn.css |
| commands-pipelines | 12.7 slices, 12.8 questions | condensed | ICommandInvoker.cs; AutomationDataDtos.cs:29; ab7ff82e6 306dfd547 |
| spam-defense | SEED-CORPUS, FOLLOWBOT-WIRE, LOCKDOWN-WIRE | removed | 930f0a665 354fc68a1 FollowBotSweepService.cs:93 LockdownService.cs SpamDefenseService.cs:819 |
| music-playback-determinism | S-PD slice table, sec 11 audit | removed | IPlaybackEngine.cs; acbdf1ffd 1cc64b1de 323d37144 |
| moderation | hold-not-enforced note | removed | ChatFilterExecutionHandler; 2272bef47 |
| music-sr | fair-queue bug story | shortened | 0b17eb39a |
| moderation S-MOD-PIPELINE-ACTIONS, S-VIEWER-RESTRICTION-D1 | kept | still open in plan |

## spec-surface

| file | item | verdict | proof |
|---|---|---|---|
| raid-recap | status, benchmark, slices S1 S3-S6 | built; S2 average viewers kept open | StreamRecapService.cs, ShowRaidRecapAction.cs, raid_recap.vue; no AverageViewers in server/src |
| tts | S054 segments | built | Domain/Tts/Interfaces/TtsSegment.cs; moderation retraction kept open |
| broadcaster-liveops | unbuilt mirror, events, service layer | condensed to "decided: no mirror" | no IPollService/ActivePolls in server/src |
| figma-design-system-rules | 470 lines Kotlin/Compose | cut to 12 | KMP removed |
| user-flow-behavioral-spec, ui-placement-ledger | 59 .kt refs | removed, note added | 15ef54d04 |
| webhooks | deviation 10 egress allowlist | removed | EgressAllowlistController.cs:30,60 |
| spec/frontend.md; frontend-structure.md; frontend-data-layer.md | KMP specs (929 lines) | rewritten (24 lines) / removed | 11464cee0 |
| twitch-helix, stream-admin, obs-control | history, duplicates | condensed | 2e555e33c |
| DESIGN-CONSISTENCY-PLAN, twitch-eventsub, widgets-overlays, stream-admin open items, reference open owner questions | kept | no proof of done |

## Round 2 plan-1 (SHORTCOMINGS-EXECUTION-PLAN.md, original lines 1-2300)

Reviewed in detail: original lines 1-1130 (about 20 of 60 sections). Not reviewed: the rest of the Phase 4/6 rows, the mass-ban block and everything after original line 1130 (see handoff).

| item | verdict | proof |
|------|---------|-------|
| S-BAN-PURGES-VIEWER-CONTENT owner-words block | deleted, quote moved | close commit 1f24d677a |
| S-BAN-PURGE-FOLLOWUPS | kept, tightened | no dashboard reader of `purge_content_on_timeout` (ViewerContentPurgeSettings.cs:23 only) |
| S-RAID-DEFENCE-SPEC rework and Q1-Q4 | deleted (decisions live in raid-defence-spec-2026-12-12.md) | built in ab2795c4b (RaidWave.cs, RaidDefenceService.cs) |
| S-IDE-PANELS | deleted | d52e72ed8, ToolWindow.vue, ToolStripe.vue |
| S-EDITOR-MONO | deleted, quote moved | a98cfde1f, jetbrains-mono in dashboard/package.json |
| S-REACTION-ALL | deleted, quote moved | e776ec3a4, 1e5bad3ec, db9e6448b, bee9156df (SendRandomMessageAction.cs) |
| S-LIST-SORT | kept, rewritten as open count | `node scripts/list-sort-check.mjs`: 85 of 99 without sort |
| S-GIFT-PLAN | deleted, quote moved | EntitlementGrant.cs:24 (null ExpiresAt = forever) |
| S-INVITE-TIER | deleted, quote moved | 71c7fd014 |
| S-FREE-TIER | deleted, quotes moved | 0552eb778, fd440355d |
| S-JOURNAL-OBS-METERS | deleted | 7261eae94, EventStoreSubscriber.cs:68 (ILiveOnlyEvent) |
| S-CHAT-SAFETY-STATUS | deleted, quote moved | fd1117d9f, ChatController.cs:210 |
| S-CHAT-ASSIGNED-COLOR | deleted, quote moved | 14b1150c6 |
| S-CHAT-HISTORY-REPLAY | deleted, quote moved | 1d32ebfc5, ChatMessageProjection.cs |
| S-ERASURE-HARD-DELETE and its finding | deleted | 5c4017ba0 |
| S-STREAMS-PROJECTION | kept, tightened | scripts/check-history-tables.py:33 still lists Streams as debt |
| S-PRESSABLE-AT-REST | rewritten for Vue (Kotlin/Wasm text removed) | KMP removed 6c03ba6ad |
| S-COMPONENT-INVENTORY, S-LAYOUT-MOCKUPS inputs | `app/` paths changed to `dashboard/src/views` | KMP removed |
| S-SUB-DASHBOARD-HUB | kept, corrected | server `Subscribe` DashboardHub.cs:109; client spec still `JoinChannel` dashboardHub.spec.ts:134 |
| S-TTS-CACHE-EVICT | kept | TtsService.cs:111,171 still `_cache.Keys.First()` |
| S-MUSIC-OWNER-CONTROL-TRUTH, S-VIEWER-TEMPLATE-REFUSAL-NOTICE, S-DISCORD-EVENTS, S-STREAMS-PROJECTION, S-MASSBAN-*, S-SUBATHON-GLOBAL, S-BRICK-*, S-PAYLOAD-*, S-RENAME-EVERYWHERE, S-CTA-PASS, S-OVL-*, S-MOD-* | kept | git grep finds no implementation (no Subathon in server/src, no lookup_user/ask_ai, UnfiredTriggers still in DiscordConfigDefaults.cs:134) |

## Round 2 plan-2 (SHORTCOMINGS-EXECUTION-PLAN.md, original lines 2300-end; about 260 rows, 259 slice/section headers)

Method: every row id searched with `git log -F --grep=<id>` (most closed slices are already deleted, so a row still present is open by the tracker convention); rows with a checkable claim were also grepped in code.

| item | verdict | proof |
|---|---|---|
| S-MASSBAN-RETRY | deleted (built) | b501adc2d; MassBanBatch.cs:91,94 Attempts, NextAttemptAt; MassBanExecutor.cs:102 |
| S-EGRESS-ALLOWLIST-CRUD | deleted (built) | fd54387b6, 0647930de; EgressAllowlistController.cs:39,60,75,93,107; EgressAllowlistCard.vue |
| S-SUSPICIOUS-USERS | narrowed to chat-line marker and live push | 2704ca04e, 655d6b4af, be85763a1; SuspiciousUserHandlers.cs:25,48 |
| S060-remaining (desktop JVM fire-bar) | deleted | KMP app removed; no ProjectEditor in git ls-files |
| Owner call "Sidebar regroup vs frontend-ia (S072)" | deleted (duplicate of the UF S072 call) | S072 row and UF S072 bullet remain |
| Owner call "Drop game mechanic" | decided: SeedlingDrop | spec/drop-game.md; widget-quality-audit Decided |
| UF S-UF-T1b owner call | deleted (built) | TtsConfig.cs:36 default self_host; quote kept in owner-words.md |
| FUTURE INITIATIVE system widget | condensed; two quotes moved to owner-words.md | no open code, still NOT NOW |
| 38 jvmTest / compose test / Kotlin `ChannelsApi` / desktop clauses in Done-when lines | rewritten to dashboard vitest specs (wizard, not controller) | app/ removed 2026-10-21 |
| Cites to W·§1-§8, W·§6, W·§7/§8 i5/i7/i8/i10/i11 (widget-quality audit has open items 1-3 only) | fixed | widget-quality-audit-scope-and-plan.md headings |
| S-JWT-HANDLER | kept | JwtSecurityTokenHandler still in JwtTokenService.cs:137,147, ImpersonationSessionService.cs:47, ImpersonationTokenMinter.cs:66 |
| S-NETBLOCK-LEGS, S-NETBLOCK-REACH | kept | NetworkBlockLeg.cs only writes legs; no backoff in NetworkBlockEnforcementService.cs |
| S-WALLET-UNIQUE | kept | CurrencyAccountConfiguration.cs:27 plain HasIndex |
| S-AGECONSENT-NULLABLE | kept | ViewerAgeConsent.cs:28 non-null Guid |
| S-KEK-LINUX-MAC | kept | OsSecureStoreKeyVault.cs:27,217 says Keychain/libsecret missing |
| S-AUTOMATION-EXPOSE-ALL | kept | AutomationEventRegistry.cs:28 descriptor-only |
| S-TPL-TIMEZONE | kept | TemplateHelperRegistry.cs:614 only time.utc; no city helper |
| S-CHAT-MENTION-TODAY, S-RAID-VET, S-VOD-TRANSCRIPT, S-PINGDISCORD | kept | git grep finds no ChatMentionable / RaidVet / pingdiscord in server or dashboard |
| S-SR-PUBLIC-PAGE | kept | only dashboard/src/api/viewer.ts:52 client; no /sr route view |
| Phase 4 / 4B / 5 / 6 / 6A / 7 rows, all S-UF-* slices, BLOCKED ON THE OWNER, remaining owner calls | kept | no git log or git grep proof of done (N of M: 3 deleted + 1 narrowed of about 260 checked) |

## Round 2 spec-features

Lines before to after: moderation 1088 to 1076, economy 791 to 789, music-sr 1300 (same), twitch-eventsub 613 (same), widgets-overlays 633 (reworded), pipeline-editor 89 to 64, clone-check 60 to 58.

| item | verdict | proof |
|---|---|---|
| 6 server comments citing widget-quality-audit and editor-expectations sections | reworded | comment text only; the audit sections no longer exist |
| moderation: duplicate "Built today: ChannelModerationStanding" paragraph | deleted | same note under J.12 (line 54) |
| moderation: ChatSettingsUpdatedEvent "not built" and design record | deleted | Domain/Chat/Events/ChatSettingsUpdatedEvent.cs:20, ChatTranslators.cs:541-558, ChatTranslatorsTests.cs:999 |
| economy decision 1 (Guid widening) | narrowed to done | Domain/Platform/ITenantScoped.cs:16 `Guid BroadcasterId` |
| economy decision 3 (cooldown floor, "pending Stoney") | marked built | GameService.cs:83, EconomyDtos.cs:216 |
| widgets-overlays retraction status | narrowed | OverlaySdkController.cs:508 routes Retract to retractTts (3af025ba6); S-RETRACT-b/d stay |
| widgets-overlays "NEW - audit B5" tag | deleted | audit citation only |
| pipeline-editor "have" rows, rows closed in fd13bda27, Kotlin paths | deleted | open rows keep their S-PIPE-* slice |
| clone-check Kotlin and detekt rows | deleted | TypeScript row added for S-GATE-DRY |
| chat-display, dashboard-ia Kotlin rows | deleted or reworded | "have" rows removed; .kt paths removed |
| S-VIEWER-RESTRICTION-D1, S075/S073, S054, S-RETRACT-b/d, S-MOD-PIPELINE-ACTIONS, music-sr target types, webhook and conduit transports | kept | git grep finds no matching type in server/src |
| plan row S-RETRACT-c | observation | TTS retract is built (see above); the plan file belongs to another lane |

## Round 2 ledger-prune (capability-ledger/, 71 files, 5168 lines before; 25 md files and 3 scripts after, 2820 lines tracked)

Proof for all rows: `git grep` of every removed name over `.claude scripts CLAUDE.md .githooks` shows no dangling reference; `node check-coverage.mjs`, `check-join.mjs`, `check-actions.mjs` all pass (check-actions failed before: Chat 5 and Discord 2 actions, doc said 4 and 1; table recounted, total 127). No S-CAP commit exists, so the catalogue slices stay open and their inputs stay.

| file | verdict | proof |
|---|---|---|
| R3-vendor-* (17 files: twitch, kick, kick-endpoints, youtube-data-api, youtube-methods, youtube-quota, youtube-discord, youtube-discord-confirm, discord-endpoints, discord-gateway, discord-permissions, discord-table, spotify-table, spotify-confirm, obs-spotify, obs-probe, vts-x, vts-events, vts-confirm, x-confirm, x-live-index, x-discord-index) | deleted, conclusions merged into new R3-vendor-gaps.md | open gaps re-probed with git grep in server/src: kick rewards, extension analytics, drops, `drop.entitlement.grant`, `conduit.shard.disabled`, discord gateway, spotify me/top, obs persistent data, VTS events still 0 hits; `liveChat/moderators` and `membershipsLevels` now have hits, noted as drift in the new file; positive-control lists (what is built) dropped |
| gen-discord-table.mjs, gen-spotify-table.mjs | deleted with their generated tables | both only wrote the deleted tables from the vendor OpenAPI documents; the new file names the source documents |
| R4-action-table.md, gen-action-table.mjs | deleted | derived from source plus the ledger; the per-area counts live in R6-join-actions.md, checked by check-actions.mjs |
| R4-action-to-route-first-pass.md, R4-matrix-by-domain.md, R2-domain-inventory.md, R2-reverse-map.md | deleted | raw name-match and count dumps; the one conclusion (name divergence 28 of 126 actions, 74 of 257 events, 8 of 42 commands) is in R9-slice-list.md |
| R5-trace-* (5) | deleted | decisions D4 (currency) and the one-owner findings are in R9-slice-list.md |
| R6-permission-first-cut, R6-permission-settlement, R6-script-reach-correction, R6-join-action-checks, R6-join-obs-floors, R6-no-key-routes | deleted | the key-bypass findings are void by the owner decision 2026-11-29 (scripts run as the streamer, no per-action check); the one-key rule (D9), reach (D10) and the 66 no-key routes are in R9-slice-list.md; R6-join-actions.md lost its stale key-bypass columns |
| R0-prior-art, R1-* (3), R1b-* (4), raw/counts.json, raw/rest-vs-openapi.json | deleted | built-claim verdicts and extraction counts; picker, Stream Deck, editor and SDK findings are in R9-slice-list.md; the dump is regenerated by `CapabilityRawExtractTests` (code, untouched); R0 "new surfaces" moved to R9-slice-list.md and the research plan reference updated |
| R7-R9-proposal.md | deleted | tree, design option C, parity test and slice order are decisions D2, D3 and slices 1-8 in R9-slice-list.md |
| R9-slice-list.md | rewritten | decisions D1-D10, settled facts, slices; S-CAP-SEC lines and the "why this file" paragraph removed |
| 8 verbatim Stoney quotes from R0-prior-art and R6-permission-settlement | moved | owner-words.md, entries 2026-11-28 to 2026-06-22 (2 non-verbatim memory summaries dropped) |
| domains/*.md (20), R2-rest-ledger.md, R6-join-fixed-script-grants.md, check-*.mjs | kept | read by check-coverage.mjs and check-join.mjs; 17 dangling references inside domains/ repointed to R9-slice-list.md or R3-vendor-gaps.md |

## Round 2 plan-1b

| item | verdict | proof |
|---|---|---|
| S-MOD-FILTER-TEST | deleted (built) | ChatFilterTry.vue mounted in ChatFilterEditor.vue:88; useTestChatFilter chatFilters.ts:149; ChatFiltersController.cs:159; c1b323b64 |
| S-DROP-TYPES | deleted (built) | DropPackTests.cs:281-302, OverlaySettings.spec.ts:601-740, DropGameTests.cs:526-532, seedlingdrop pack.json |
| S-PIPE-UNDO-DUPLICATE (2nd copy) | deleted (duplicate); 1st trimmed | useStepDraft.ts, useStepDrag.ts, 42751ad54, 8efe7dd4e |
| S-EDITOR-PREVIEW-SIZES, -DIRTY-AUTOSAVE, -SNIPPETS | trimmed to what is left | usePreviewStage.ts:20-26, useCodeDraft.ts + c05d27dfb, monaco/emmet.ts |
| S-RETRACT-c | deleted (built) | OverlaySdkController.cs:442-453 retractTts; 3af025ba6. spec/tts.md:4,144,301 still says open (spec lane) |
| S-CRUD-COMPLETE gap table (85 rows) | replaced by pointer | crudBaseline.ts is the live list (about 48 endpoints) |
| 2 empty headings (FINDING 2026-12-04, OWNER BUG 2026-10-08) | deleted | no body, no quote inside |
| S-TOKEN-DP-RING-REMOVE, S-OVERLAY-RESYNC, S-OVERLAY-UNDECLARED, S-MOD-RISK-WEIGHTS, S-MOD-BAN-RATE-STEPUP, S-MOD-NUKE-SCREEN, S-FOLLOWBOT-AUTOBAN, S-SPAM-AUTOBAN, S-MASSBAN-*, S-MOD-FILTER-LOOKALIKE, other S-DROP-*, S-PIPE-STEP-IO | kept open | git grep found no implementation |
| S-SELFHOST-ESBUILD, S-EDGE-TTS-BLOCKED, S-WRONGSONG-*, S-SR-SEARCH-MATCH, S-CHAT-MENTION-LOGIN | kept | inconclusive, no proof |
| UI validation round, S-PAGE-*, S-VIEWER-*, S-SR-*, S-OVL-*, S-PAYLOAD-*, S-ROLE-*, S-SPAM-*, S-DISCORD-*, S-PROD-ENV, rest of item 2 | not checked, kept | time budget used |

## Round 2 spec-prune

Counts: spec/ files 78 -> 72 (excluding the 5 files of the other lane: 73 -> 67). Top-level design/*.md 45 -> 38 before the other lanes' changes. Reference/ untouched (CLAUDE.md lists all 11 paths).

| file | verdict | proof |
|---|---|---|
| spec/_READINESS.md | deleted | status table of "Ready" rows, superseded by `_GAP-AUDIT.md` (own text, line 7). Dangling: CLAUDE.md:192 still names it (rule text, not changed; manager to decide) |
| spec/_BUILD-ORDER.md | deleted | one-shot implementation sequence for a pass that shipped (every phase subsystem has its spec and code); refs in rollout-updates.md fixed (slice-check.ps1 replaces the gate) |
| spec/figma-design-system-rules.md | deleted | owner decision 49 in OWNER-QUESTIONS; its 7 rules survive as one sentence in frontend-design-system.md DS1 |
| spec/frontend.md | folded | content now frontend-vue-foundation.md section 6 (direct connect, typed client, first-run gate); refs fixed in deployment-distribution, frontend-ia (2), onboarding-setup, obs-control, backend-structure, reference/frontend-architecture.md |
| spec/music-control-grid.md | folded + cut 191 -> 30 lines | now music-automation-controls.md section 7 (decisions G1-G8, slices, tests). Dropped: the 23-row ledger copy and the dashboard gap table (stale snapshot, re-derivable from `tools/streamdeck/music/src/actions`), open Q1-Q4 replaced by chosen defaults. Unbuilt: `git grep -i MusicControlLayout -- server dashboard` is empty. Stoney's quote moved to owner-words.md |
| spec/_INDEX.md | cut 321 -> about 95 lines | removed the 2026-06-16 consistency report A-H and the 12 readiness resolutions (all marked RESOLVED, full text in git), the #Iface/#PipeActions count columns ("nominal, not a contract"), rows of deleted files; added rows for specs that had none |
| 2026-06-16-twitch-rebuild.md | deleted | marked "implemented; see spec/"; facts are in twitch-helix.md (adaptive limiter, circuit breaker, scopes) and twitch-eventsub.md; refs fixed in both specs and IPlatformApi.cs (comment only) |
| 2026-06-16-widgets.md | deleted | self-marked "built, background only"; authoritative widgets-overlays.md and widget-sdk.md; ref removed in widgets-overlays.md header |
| 2026-06-16-monetization.md | deleted | self-marked "implemented"; prices and no-free-tier in monetization-billing.md section 10 item 2, founders badge section 3.4; the surviving product model (premium gates, no AI headline, invite-only launch) added to section 10 |
| 2026-06-16-onboarding.md | deleted | guidance level, DB recommendation, instant value, two-account model are in onboarding-setup.md lines 9-13; refs removed |
| 2026-06-16-tts-stream-admin-devmode.md | deleted | TTS BYOK and opt-out censor in tts.md (`ProfanityCensorEnabled`, BYOK cipher columns); IPC dev mode in stream-admin.md:8,37; stream presets and scheduled changes marked for deletion by OWNER-QUESTIONS 47 |
| EXECUTION-PROMPT.md, 2026-06-18-implementation-workflow.md | deleted | no referrers (git grep); orchestrator workflow now lives in the dispatch-a-builder and commit-a-slice skills and the global agent rules |
| sleak-review-2026-08-22.md | kept | SHORTCOMINGS-EXECUTION-PLAN.md:7 names it as source K; it is Compose-era (needs a plan-lane decision) |
| stream-deck.md + streamdeck-plugin.md, music-automation-controls.md | kept separate | 15 to 20 code comments cite them by name and section (git grep); a fold needs a code-comment pass |
| capability-parity-research-plan.md, frontend-design-system.catalogue.md, chat-box-redesign.md, editor-ux-rules.md, role-login-scopes.md | kept | live research or unbuilt/unrolled work; no proof of done |
| check scripts | run | check-page-map.py OK. check-research-coverage (3 problems), check-benchmark-ledger (2), check-parity-ledger (legacy repo not found) fail on files this lane did not touch (moderation-safety-research, ui-restructure-research, pipeline-editor benchmark) |

## Round 3 plan-2 (SHORTCOMINGS-EXECUTION-PLAN.md from "Phase 0" down; 240 slice rows, all 240 checked at id level, about 45 checked in code)

| item | verdict | proof |
|---|---|---|
| S057 Discord live-role sync | deleted (built) | DiscordController.cs:345-370 live-role POST/PUT/DELETE; LiveRolePanel.vue + LiveRolePanel.spec.ts; c8d6b5de5, f72612bc2 |
| S100-remaining | deleted (duplicate pointer) | its own text says tracked as S-CUSTOMDATA-PUSH |
| S054 | trimmed | ITtsService.cs:33-37 SynthesizeSegmentsAsync; `BypassQueue` and sub-streak preset: git grep finds none, kept |
| S068 | corrected | IMusicHistoryReader.cs:18 and MusicController.cs:388 exist; no `!songhistory` builtin (git grep songhistory), kept |
| S-COVERAGE-REMAINDER | trimmed | IYouTubeLiveChatClient.cs:130,141 liveChatModerators.list/insert; Discord webhook management still no hit |
| S-JWT-HANDLER | kept | git grep JwtSecurityTokenHandler: 3 files in server/src |
| S-UF-F4a | kept | AuthService.cs:169 forceVerify: false; no BOT_IS_STREAMER |
| S-UF-A1a/A1b | kept | EditorFooter.vue has no spinner/Try again contract; no "stays open" test |
| S067, S043, S069, S-SR-PUBLIC-PAGE, S-MOD-PIPELINE-ACTIONS, S-WALLET-UNIQUE, S-AGECONSENT-NULLABLE (ViewerAgeConsent.cs:28 non-null Guid), S-KEK-LINUX-MAC, S-AUTOMATION-EXPOSE-ALL (registry uses descriptors only), S024, S044, S056, S097, S101, S-RETIRE-LEGACY (PermissionsController, IPermissionService, ChannelSubscription still present) | kept | git grep finds the open symbol or no built one |
| S-UF-* sampled strings ("Did you mean", "ready again in", "Waiting for OBS", "Mod home", "Ban across all", template picker) | kept | git grep finds none in dashboard/src or server/src |
| other S-UF-*, S0xx, S1xx rows | kept, not checked in code | time budget used |

## Round 3 plan-2b (plan from "Phase 0" down: 2187 -> 2168 lines)

N of M checked in code: about 95 of 238 slice rows (45 by plan-2 plus about 50 here). The other rows were kept, not checked in code (time budget used). Method: one batched `git grep -ohE` per group of symbols; a symbol with no hit in server/src or dashboard/src keeps the row.

| item | verdict | proof |
|---|---|---|
| S087 IAM mutation audit | deleted (built) | 6bbf229eb, bbe2fc8ab; IamAuditLog writes in PlatformIamService.cs, AdminService.cs |
| S094 Billing roles | deleted (built) | IamPermissionKeys.cs:31-32 billing:write and billing:refund; IamCatalogSeeder.cs:175 platform-billing; 69a34db41 |
| S093 break-glass alerts | trimmed | IamBreakGlassAlertHandler.cs, AdminAuditBroadcastHandler.cs |
| S112 version stamping | trimmed | Program.cs:705 /health/version; f27a6e9ba |
| S-READINESS-REMAINDER volume slider | trimmed | NowPlayingCard.vue:52,85 volume emit; MusicController.cs:546 |
| S059 retraction | trimmed to alert queue + SDK surfaces | b06a32fbd RetractedChatFeedHandler.cs; 3af025ba6 OverlaySdkController.cs:442 |
| S025 login any platform | trimmed to first-login channel create | 2a1e1bc14 KickLoginProvider.cs, TwitterLoginProvider.cs; AuthController.cs:1000 |
| S-UF-X6a chat poll push | trimmed to the guard test | 83b1d9d47; liveSync.ts:112 |
| S-VOD-TRANSCRIPT, S-MUSIC-LOUDNESS-LEVEL | condensed (also moved a Wasm quote to the VOD row) | quotes now in owner-words.md |
| S-UF-V4a | kept (partly built) | RewardRedeemedHandler.cs:403 cancels only for auto-accept; no "Your points are back" chat line for unrunnable rewards, no attention item |
| S-UF-X1a, X1b, X2a-X2d, A2a, A3a, X3a, X5a, I6f, V1a-V1c, T6a, F1a, F1b, F5a, F5c, V6a, A7g, A8b | kept | git grep finds none of DelayedSend, ConfigRestore, ViewerPickerField, EmptyFirstUse, ChatPreviewPanel, templates/preview, command.role, me/first-run, "Where voices come from", "Random Responses" |
| S019-remaining, S024, S-VIEWER-RESTRICTION-D1, S-COMMUNITY-MULTIPLATFORM, S031 | kept | Channel.cs:40 Provider; no IViewerMergeParticipant; ChannelModerationStanding still present |
| S-BOT-IMPORT, S-CONTRIB-GUIDE, S-RETIRE-LEGACY, S097, S091 | kept | only the StreamElements importer exists; no SystemPreset or PlatformNotice; no Nightbot importer |
| other rows | kept, not checked in code | time budget used |

## Round 3 plan-1

Plan lines 4388 -> 4264. Mass-ban quote blocks moved to owner-words.md. N of M checked: about 120 of 272 slice IDs checked against code and git log; the rest kept, not checked in code (time budget used).

| item | verdict | proof |
|---|---|---|
| S-DISCORD-BOT-TOKEN | deleted (built) | b13383f5b; `discord.bot_token` in ProviderCredentialService.cs |
| S-DISCORD-LIVE-PRESENCE | deleted (built) | 42a2a59a9; DiscordPresenceGatewayHostedService.cs, DiscordPresencePost.cs |
| S-OBS-BENTO, S-OBS-LIVE-FULL-HEIGHT | deleted (built) | 60cc48d88, b07d349e4 |
| S-PANEL-THIRD-COLUMN, S-MEDIA-SHARE-PLAYBACK, S-OBS-07 | deleted (built) | 6547b84b7, 9b562946f, dbd6ac421, 38f64f801 |
| S-OVERLAY-OBS-SETUP-HINTS | deleted (built) | RequiredOverlaysPanel.vue:15; ee5cea186, 5474483bc |
| INCIDENT 2026-11-26 EventJournals | deleted (built) | 330fc6646, b239c07bb; EventJournalRetentionService.cs |
| S-RAID-DEFENCE-SPEC | replaced by pointer to raid-defence-spec-2026-12-12.md | a906a6e12, ab2795c4b |
| S-FILTER-LINKPOLICY, S-RAID-VET | trimmed to the remainder | 17a4e5370 ChatLinkAllowlist.cs; a906a6e12 ModToolsPanel.vue |
| mass-ban quote blocks | condensed | quotes now in owner-words.md |
| S-MASSBAN-SKIP-BANNED, S-SHOUTOUT-AS-BOT, S-TTS-CACHE-EVICT, S-OPENAPI-NULLABLE-REF-OPTIONAL, S-PROD-ENV, S-USER-HUB, S-VIEWER-*, S-SR-FALLBACK*, S-OBS-03, S-DISCORD-NETWORK | kept | git grep finds no implementation (TwitchChatApi.cs:73-100 and TtsService.cs:111 still old) |

## Round 3 plan-1b (plan above Phase 0, continued)

Plan lines 4264 -> 4133 (other worker also edits below Phase 0). N of M checked: about 190 of 397 id strings (many are cross-references, not slices); the rest kept, not checked in code (time budget used). Quotes of deleted items are in owner-words.md.

| item | verdict | proof |
|---|---|---|
| S-UNBAN-APPEAL-SPAM-VERDICT | deleted (built) | 608132f3f; UnbanAppealSpamVerdictHandler.cs; AddUnbanAppeals migration in both sets |
| admin change wins over shipped widget (2026-11-26) | deleted (built) | 6381bd75a |
| S-OVL-RECOLOR | deleted (built) | ba45914cc |
| S-SR-PERMIT | deleted (built) | PermitBuiltinSongRequestTests.cs, 33ca3d634 |
| S-ACCESS-READONLY | deleted (built) | ReadOnlyScope in dashboard/src (60 hits, 27 in views) |
| S-SO-SUGGEST | deleted (built) | f93251fb4, 7bd21fad0; ShoutoutSuggestionService.cs; dashboard/src/api/shoutouts.ts |
| S-LAYOUT-MOCKUPS, S-LAYOUT-MOCKUPS-R2 | deleted (KMP-era mockup work; Vue dashboard shipped) | bdb16a7cd (IA spec approved) |
| S-SPAM-FALSE-CONTENT, S-SPAM-STAFF-TRUST | deleted (built) | 43e9f5ea3 (CapabilityGateTests.cs:127 asp.net), fae9c76b8 |
| S-MENTION-USER-COLOR | deleted (built) | MentionColorAdapter.cs:23,82 |
| S-WRONGSONG-LAST-STREAM | deleted (built) | 5ea861c9b; MusicPipelineActionsTests.cs:1568 |
| S-SCALE-BACKPLANE | narrowed | Redis backplane built 938df6c91; no MessagePack in Api |
| S-GATE-DRY | narrowed | dashboard jscpd gate f51dd88b4; no C# clone check in slice-check.ps1 |
| S-CRUD-COMPLETE gap table | read in full vs crudBaseline.ts | 76 lines, 43 endpoints, 47 entity rows; plan line corrected from "about 48" |
| S-BRICK-* (9), S-SUBATHON-GLOBAL, S-IMPORT-FIREBOT, S-RENAME-EVERYWHERE (rename shipped for scripts, overlays, pipelines: 56f7682c0, fd54673ca; timers and others unproven), S-OVL-SCENES/CAM-FRAME/ALERT-SHAPES, S-SR-VOTESKIP/PRIORITY/BUMP*, S-LIST-SORT, S-SUB-DASHBOARD-HUB, S-ACCESS-NAV/PAGES, S-MOD-LISTEN, S-PRESSABLE-AT-REST, S-CHAT-DISPLAY-OPTIONS, S-SELFHOST-ESBUILD, S-EDGE-TTS-BLOCKED, S-WRONGSONG-SPOTIFY, S-SR-SEARCH-MATCH, S-CHAT-MENTION-LOGIN, S-ROLE-* | kept | git grep finds no implementation, or only part |

## Round 3 plan-1c (plan above Phase 0, remaining ids)

Plan lines 4133 -> 4123. N of M checked: 330 of 330 unlogged ids by one git log subject search (first 2 hits; almost none had a non-docs hit, so kept); about 30 also checked in code. Weak spot: an id absent from a commit subject can still be built (S-PAYLOAD-FULL-TRACK was), so the kept rest is "not proven done", not "proven open".

| item | verdict | proof |
|---|---|---|
| S-PAYLOAD-FULL-TRACK | deleted (built) | 8bc2d33fe; SongRequestQueueSnapshotItem has Artist, Album, ImageUrl, TrackUri, Provider, Cost; MusicServiceQueueSnapshotTests.cs |
| S-IA-SPEC, S-IA-ROUTES, S-IA-GUARD (order line) | closed, order line trimmed | bdb16a7cd, 3d7d80cbd, 49cffc281 |
| S-IA-COMPACT | narrowed to icon rail | BottomBar.vue:72 More drawer |
| S-IA-NAV/PEOPLE/LIBRARY/DECK/PALETTE, S-DROP-*, S-PAR-CMD-*, S-MOD-EVENTSUB-FLOOR, S-MOD-EVERY-PAGE | kept | git grep: no "Lead Moderator", no Deck page, no SeedlingDrop server code; moderator topic path partial (TwitchEventSubHostedService.cs:1994) |
| S-ADMIN-2/9, S-CHATFILTER-ENUM-WIRE/HOLD, S-DROP-NOBOARD, S-LIVE-EVERYWHERE, S-MASSBAN-P1-REMOVE | kept | only cross-references inside other rows; their own rows are already gone |

## Round 3 plan-2c (plan from "Phase 0" down, rows not named in plan-2 or plan-2b)

N of M: 216 of 216 rows checked at id level (git log by id: 9 hits, all doc-only commits, none prove code). About 120 of the 216 were also checked in code by batched `git grep -F` of distinctive symbols (one node script, no per-id loop). 3 edits; the rest stay open because the symbol is absent.

| item | verdict | proof |
|---|---|---|
| S-CUSTOMDATA-PUSH | trimmed to the left-over check | CustomDataSourceService.cs:378 sets InboundWebhookEndpointId; 16a312e44, 71a900e3d |
| S-UF-A8a "Lua" copy | deleted (built) | git grep -w -i lua in dashboard/src (not schema.d.ts) and server/src: no hit |
| S-UF-A1d | trimmed | "Who can trigger it" and "Run pipeline (optional)": no hit in dashboard/src; BlastList.vue exists; "Add" verb and guard test stay |
| S-JWT-HANDLER, S-UF-F4a, S-MOD-PIPELINE-ACTIONS, S-PINGDISCORD, S-KEK-LINUX-MAC | kept | JwtSecurityTokenHandler still in ImpersonationSessionService.cs:47; no BOT_IS_STREAMER, add_chat_filter_hit, apply_heat, pingdiscord; OsSecureStoreKeyVault.cs:27 says libsecret/Keychain are follow-up |
| S-UF-V1a/V1b/V1d, V4a | kept | no "ready again in", {command.role}, "Did you mean"; "Your points are back" only in the permission-gate and music slots |
| S-UF-I* (I1a-d, I3d, I4a-c, I5a-c, I6b/c/e/f, I7a) | kept | no "Needs reconnecting", ZonePicker, LastSucceededAt, test-post, "Individual permissions", "Turn on economy" |
| S-UF-A2a/A2b/A3a/A4c/A5d/A7f, X1a/X1b/X2a/X2b/X3a/X4b/X5a/X7a | kept | no templates/preview, "Insert variable", DelayedSend, restore/, useSubmit, toast.action, errorCopy, ViewerPickerField, retired-alias guard |
| S-UF-T* (T1a-d, T2b/c, T3b, T4a-c, T5b, T6a/b, T8b, T9a-d, T11a-d) | kept | no "Where voices come from", VoicePickerField, supportsTts, TtsSilence; CueId is null at TtsSpeakBroadcastHandler.cs:96 |
| S-UF-F* and H* (F1a/b, F2a/b, F3a/b, F5a-c, F6, F7a, H1a-d, H2, H3a-d, H4) | kept | no "POST /me/channel", "What do you want to do", FirstReplyConfirmedAt, StreamPreset |
| S-UF-M*, N* (M1a-M8b, N1b/N1d/N2a/N2b/N3a/N3b/N4a/N5a) | kept | no CommandPalette, Ctrl+K, spike signal, SongRequestBlock, queue summary push |
| S-UF-O*, V2-V7 (O2-O5c, V2a-V7b) | kept | no PreviousBridgeToken, "Update all sources", PointsBuiltin, GreetingGate; TestFollower still in WidgetTestSamples.cs:158 |
| S062, S065-remaining, S085-remaining, S-REPLAY-LIVE, S-FUNPRESET-BRACES, S-SCHEDULE-TZ, S-TPL-TIMEZONE, S-APPTESTS-FLAKE, S-READINESS-REMAINDER, S-COVERAGE-REMAINDER | kept | GiveawayDrawnEvent has no consumer; no ZonePicker; vts_move_model has no screen control |
| S023-remaining, S026, S032, S071-S084, S090-S096, S102-S110, S113, S-BOT-IMPORT, S-CONTRIB-GUIDE, S-RETIRE-LEGACY, S-WALLET-UNIQUE, S-VIEWER-RESTRICTION-D1, S-COMMUNITY-MULTIPLATFORM, S-CONDUIT-LIVE | kept | umbrella rows naming open work, no contrary proof; S-CONDUIT-LIVE already narrowed in 68a526262, 8c5f08da8 |

## Round 3 spec-read

Partial: tts, moderation and two economy blocks done. The rest of economy (3.2, 3.4-3.7 listings), music-sr and twitch-eventsub are not read in full yet.

| item | verdict | proof |
|---|---|---|
| tts.md S-RETRACT-c open note, unbuilt TtsUtteranceRetractedEvent | rewritten to built state | 3af025ba6; no TtsRetract in server/src |
| moderation.md section 2 event catalogue, 3.2/3.7/3.9/3.10 interfaces, section 4 DTO blocks, section 5 request design, section 7 DI block | deleted | 0 hits in server/src for ModerationActionAppliedEvent, IAutoModConfigService, IChatControlService, IModerationDirectoryService, AutoModConfigDto |
| moderation.md S-VIEWER-RESTRICTION-D1, S075/S073 | kept | ViewerRestrictionDto, DiscoverModeratedChannelsAsync: 0 hits |
| economy.md 3.3 and 3.8 interface listings | one-line built note | ICurrencyEarningService 5 files, IEconomyLeaderboardService 7 files in server/src |

## Round 3 spec-surface

| old file | new file | lines before | lines after |
|---|---|---|---|
| frontend-design-system, .catalogue, frontend-ia, frontend-vue-components, -foundation, -page-map, community-dashboard, onboarding-setup, editor-ux-rules | spec/frontend.md | 2092 | 2090 |
| integrations-oauth, discord, webhooks, obs-control, stream-deck, streamdeck-plugin, vtube-studio, media-share | spec/integrations.md | 2470 | 2469 |
| platform-admin, admin-console-map, deployment-distribution, rollout-updates, scaling-qos, backend-structure, marketplace, monetization-billing, analytics, stream-admin | spec/platform-ops.md | 3890 | 3889 |

| cut | verdict | proof |
|---|---|---|
| vue-foundation Vue-go narrative and quotes | quotes moved to owner-words.md, one line kept | Kotlin app removed, commit 6c03ba6ad |
| "Status: Implementable" boilerplate, "Closes gap" lines, analytics M2 audit-correction text, duplicate C# conventions lines | deleted | audit history; rules live in CLAUDE.md |

Notes: design/README.md did not exist at run time, so no old-name mapping rows were added (each section name equals the old short name). scripts/check-page-map.py now reads the `## page-map` section of spec/frontend.md. `.claude/rules/scoped-rules.json:196` and `.claude/docs/reference/*` still cite frontend-design-system.md by short name (rule text, and another lane).

## Round 3 spec-read-2

| item | verdict | proof |
|---|---|---|
| economy.md interface listings (currency config, account, catalog, game, age consent, savings jar), section 4 DTO records, ICommandAction block (752 to 453 lines) | cut to pointers | 6d25d8e96; files exist in server/src (CurrencyConfigService.cs, CurrencyAccountService.cs, CatalogService.cs, GameService.cs, AgeConsentService.cs, SavingsJarService.cs, DTOs/Economy/*.cs) |
| music-sr.md IMusicService, IMusicConfigService, IMusicProvider, ISongRequestPageTokenService, IFairQueue, IMusicProviderManageApi listings, trust "code reconciliation" note (1300 to 1052 lines) | cut to pointers or tables | 1cc2610c8; Application/Music/Services/IMusicService.cs, Domain/Music/Interfaces/IMusicProvider.cs, Application/Contracts/Music/IMusicProviderManageApi.cs |
| music-sr.md unbuilt bump, raffle, sequencer, registry designs | kept | no BumpAsync or BumpSource in server/src; no proof of supersession |
| music-sr.md section 4 DTO block, section 7 DI target block, twitch-eventsub.md | not done | see spec-read-2 handoff |

## Round 3 design-root

| old file | new file | lines before | lines after |
|---|---|---|---|
| ui-restructure-research, capability-parity-research-plan, old-bot-pipeline-capability-analysis, youtube-verification-film, youtube-without-oauth-or-key, OWNER-QUESTIONS, user-flow-behavioral-spec (7 files) | design/research.md | 2503 | 2485 |
| requests/2026-11-17-music-favorites-sponsorblock-crossfade | dropped (built: a68a6b0ae, 0fffa404e, cc9cdf17f, 97e3aa75c); quotes in owner-words.md | n/a | 0 |
| benchmarks/*.md (11) | design/benchmarks.md (check-benchmark-ledger.py and test now read sections) | 884 | 884 |
| sleak-review, usability-inventory x3, usability-shortcomings, stability, widget-quality, code-editor-ide audit plans, ui-page-drawings, ui-placement-ledger, DESIGN-CONSISTENCY-PLAN, OVERLAY-AND-DROP-FIX-PLAN, GOAL-BRIEF, BUILD-TODO, ROADMAP (15) | design/audits.md | 2619 | 2612 |
| reference/*.md (11) | .claude/docs/reference.md | 667 | 666 |
| dashboard-owner-words | owner-words.md (all quotes kept) | n/a | merged |

Notes: design/README.md does not exist, so no mapping rows were added. The section names in the new files equal the old short names. Spec files still cite old names and are left to the spec lane: spec/frontend.md (240, 325, 651, 663, 878), spec/_INDEX.md:77, spec/_GAP-AUDIT.md:8, spec/_INDEX.md:8, spec/pipeline-tree-and-editor.md:9, spec/roles-permissions.md:29. scoped-rules.json line 632 rule text still says benchmarks/<topic>.md (rule text not changed).

## Round 3 spec-features (file merge)

README.md was missing when this lane finished: mapping is here. Section names in each new file equal the old short names (raid-defence, massban-research, moderation-safety-research, shared-game-platform are the short names of the dated design-root files).

| old files | new file | before | after |
|---|---|---|---|
| spec/moderation, spam-defense, data/spam-seed-corpus, raid-recap, raid-defence-spec-2026-12-12, massban-research-2026-12-12, moderation-safety-research-2026-10-10 | spec/moderation.md | 2374 | 2346 |
| spec/music-sr, music-automation-controls, music-playback-determinism | spec/music.md | 1613 | 1482 |
| spec/economy, rewards, giveaways, engagement, drop-game, live-games, 2026-11-05-shared-game-platform, quotes, pronouns | spec/economy-engagement.md | 2647 | 2533 |
| spec/tts, sound-system | spec/voice-sound.md | 782 | 749 |
| spec/widgets-overlays, chat-decoration, chat-box-redesign, chat-client | spec/widgets-chat.md | 1510 | 1493 |

music-sr cuts (proof: git grep in server/src): built provider remote/manage DTOs and SongRequestPageDto (MusicProviderManageDtos.cs, SongRequestPageDto.cs), built route table (MusicController.cs), DI target block (ISongRequestSequencer, INowPlayingFeed, IMusicProviderRegistry have zero hits, so kept as one paragraph), decisions 1-2 (Channel.cs:198 SongRequestPageToken, IMusicProvider.cs:379-384 TrackInfo flags). Other sources: merge only (blank-line and rule collapse), no deeper content review.
Consumers fixed: scripts/render-recap.py, reference.md, SHORTCOMINGS-EXECUTION-PLAN.md (8 full paths), audits.md (3), benchmarks.md (1). Short-name refs in code comments, generated schema.d.ts/openapi and about 45 "Paper: moderation-safety-research-2026-10-10.md" plan lines stay: they resolve through the section names.

## Round 3 audits-ledger

| old file | new file | lines before | lines after |
|---|---|---|---|
| capability-ledger/R9-slice-list, R3-vendor-gaps, R6-join-actions, R6-join-fixed-script-grants, domains/*.md (20) | capability-ledger/capability-ledger.md | 1033 | 1007 |
| capability-ledger/R2-rest-ledger.md | kept (read by check-coverage.mjs, check-join.mjs) | 1686 | 1686 |
| LEGACY-PARITY-LEDGER.md, ledgers/eventsub-fixtures-vs-docs.md | parity-ledger.md | 410 | 410 |

Cuts: domain draft "Built ... Status: DRAFT" preambles (kept only in tts and discord, where the line names domains the coverage check needs). No draft was dropped as finished: every S-CAP slice is still unbuilt (R9: `git log --grep=S-CAP` finds none), so the drafts' gap lists stay open. EventSub fixtures "Source of the fixtures" line dropped (the test file names the source).
Consumers fixed: check-coverage.mjs, check-join.mjs, check-actions.mjs (read sections of capability-ledger.md), scripts/check-parity-ledger.py (default path), SHORTCOMINGS-EXECUTION-PLAN.md (2), audits.md, research.md, owner-words.md (2), EventSampleFieldCoverageTests.cs (comment). Checks: check-coverage (996 routes, 137 domains), check-join, check-actions all OK; check-parity-ledger_test, check-benchmark-ledger_test, check-page-map OK. New: scripts/gen-inventory.mjs writes design/INVENTORY.md.

## Round 3 spec-core

| old file | new file | lines before | lines after |
|---|---|---|---|
| commands-pipelines, pipeline-control-flow, pipeline-tree-and-editor, custom-events, automation-api, template-helpers-catalog, 2026-06-16-custom-command-execution | spec/pipelines-commands.md | 4586 | 4489 |
| code-execution-sandbox, custom-code, widget-sdk, dev-platform | spec/code-execution.md | 2613 | 2529 |
| 2026-06-16-database-schema, event-store, per-viewer-data, gdpr-crypto, 2026-06-16-gdpr-and-data | spec/data-schema.md | 3409 | 3304 |
| twitch-eventsub, twitch-helix, platform-conventions, platform-identity, supporter-events, broadcaster-liveops, 2026-06-16-stack-and-dependencies | spec/twitch-platform.md | 2813 | 2376 |
| identity-auth, roles-permissions, role-login-scopes, federation-oidc, 2026-06-17-saas-architecture-flow, 2026-06-16-deployment-profile, 2026-06-16-decisions-resolved | spec/identity-access.md | 2342 | 2289 |
| spec/_INDEX, spec/_GAP-AUDIT | design/README.md (index, schema-domain owners, old-name map) | 91 | 55 |

| cut | verdict | proof |
|---|---|---|
| twitch-eventsub built interface, event, enum and DTO code listings (613 to about 330 lines) | cut to one-line pointers | server/src: Contracts/Twitch/I*.cs, Domain/Twitch/Events/EventSubConnectedEvent.cs, Domain/Platform/Enums/EventSubTransportKind.cs, DTOs/Twitch/EventSub/*.cs |
| twitch-eventsub migration note, DbSet list, DI pseudocode, dependency table | deleted | EventSubSubscription.cs and EventSubSubscriptionConfiguration.cs exist; deps live in server/Directory.Packages.props |
| twitch-eventsub webhook controller and verifier (5.2, 3.6) | kept as unbuilt design | no EventSubWebhookController or HmacWebhookSignatureVerifier in server/src |
| Status, Conventions (binding), Grounding, Sources-of-truth, dated "Source: design dialogue" lines, "---" rules | deleted (duplicate boilerplate; conventions live in CLAUDE.md) | no verbatim quotes in them |

### Round 4 spec-a (partial)

| cut | verdict | proof |
|---|---|---|
| pipelines-commands 0 status table, history; 3.x signature blocks; 4.x DTO code; 5 route table; 7 DI listing; 8-9 | cut to one-line pointers (4489 to 4174) | all files exist under server/src/NomNomzBot.Application (Commands/Services, Abstractions/Pipeline, Commands/Dtos), Api/Controllers/V1/*Controller.cs, server/openapi/v1.json |
| code-execution: sandbox §0-§14, custom-code §1-§9, widget-sdk §1-§12, dev-platform §1-§10 | restated code and built phases cut to pointers; open owner questions and the D2-vs-in-runtime-TS conflict kept (2529 to 663) | `Infrastructure/DevPlatform/EventCatalog.cs`, `Api/Controllers/V1/SdkController.cs`, `OverlayHub.cs`, `CodeScriptEvents.cs`; `Script*Event` types and `@nomnomzbot/widget` do not exist (grep, find) |
| data-schema 3304 to 461 | column tables, DTO/service blocks, 124-module ITenantScoped list, stale "SQLite not wired / jsonb" claims cut; open items kept (legacy tables, RLS, NOT BUILT list, unbuilt event-store parts) | `UseSqlite` in Infrastructure/DependencyInjection.cs; entities in Domain/*/Entities; migration paths exist; no owner quotes in file |
| pipelines-commands finish: tree-editor §3.4-7 (26-behavior map, keyboard table, migration), custom-events, automation-api (entity, DTO, interface and route blocks) | restated code cut to pointers; decisions kept as "Decision:" lines; 4174 to about 540 lines | server/src/NomNomzBot.Infrastructure/CustomEvents/, AutomationApi/ exist; open items (S-CUSTOMDATA-PUSH, S-AUTOMATION-EXPOSE-ALL, unbuilt validations) kept |
| template-helpers-catalog rows 7.1-7.19, lanes, benchmark, row count | cut (registry is the source; lanes built) | Platform/Templating/Helpers/, ITemplateHelperProvider, RewriteRetiredTemplateKeys migration exist; naming, argument syntax, cut table, viewer text, D1-D3 kept |
| custom-command-execution red-team resolved #1-#4, #6, #9 | removed | TenantResolutionMiddleware, AesGcmFieldCipher, PipelineEngine, EgressAddressGuard, ErasureService; #2 RLS half, #5, #7, #8 stay open |

Consumers fixed: CLAUDE.md, agents/spec-editor.md, reference.md, research.md, SHORTCOMINGS-EXECUTION-PLAN.md, capability-ledger.md, spec/integrations.md, spec/platform-ops.md (full paths only). Short-name citations in code comments stay (README maps them). Still citing old full paths and owned by spec-features: spec/economy-engagement.md (453, 1809, 2117), spec/moderation.md (14-16, 33). INVENTORY.md rows for removed files are stale until gen-inventory.mjs runs again.

## Round 4 plan

| section | verdict | proof |
|---|---|---|
| SHORTCOMINGS-EXECUTION-PLAN.md, mass-ban section (old lines 901-1383, 63 rows) | all rows kept as open, each cut to 1-3 lines (file refs, fix, key done-when); 483 to 150 lines | no step-up, outbound-filter or revoke-all code in server/src (git grep 2026-12-13); detail stays in spec/moderation.md and owner-words.md; every slice ID kept |
| line 443 "So:" derivation | reworded to "Arc's reading:" | check-owner-words.py ok |
| SHORTCOMINGS-EXECUTION-PLAN.md, line 330 to end (phases 0-7, owner calls) | every row cut to one line "ID - what - status"; no row proven done, none deleted; file 3528 to about 855 lines | design prose stays in spec/*.md; S-PAR-CMD-* and S-SDK-NPM IDs kept in full; check-page-map, check-owner-words, check-english-docs ok |
| plan part 3 quotes | long quotes cut from rows (S-DISCORD-EVENTS, S-SR-OWNER-HANDOVER, 2026-10-19 night) point to owner-words.md | not re-verified one by one; see handoff if gaps remain |

Part 2: plan 3698 to 3528 lines. Lines 24-330 condensed (S-SUBATHON, S-BRICK-*, S-MASSBAN-*, request headers); every ID kept, all verbatim quotes moved to owner-words.md. Left: from "viewer feedback 2026-12-10" on (about 3300 lines); no row has a completion sha, so only condensing.

Plan 4107 to 3698 lines (target 1500 not reached). Cause: no remaining row has a completion commit (67 of 575 IDs appear in git log, all docs or partial commits), so no row has proof to delete; the rest of the cut needs per-row condensing. Left: Phase 4 (2162-3339), Phase 6, Phase 7, Editor and Pipeline lanes, S-SPAM, S-SR-* rows.

### Round 4 spec-b (partial)

| cut | verdict | proof |
|---|---|---|
| twitch-platform twitch-helix 3.1-3.4b (26 sub-client signature blocks, per-method tables) | cut to one pointer plus non-obvious facts (2376 to 1892) | all `ITwitch*Api.cs` exist in server/src/NomNomzBot.Application/Contracts/Twitch/; scopes live in `[RequiresTwitchScope]` |
| platform-ops, integrations, rest of twitch-platform | not started (0 of 2 files) | reading cost 41k tokens per 800 lines; handoff in scratchpad |
| integrations 2469 to 181: entity, DTO, signature, route and DI listings cut to code pointers; decisions and open items kept (webhook idempotency, rate tiers, retry cap, taint, policy split, S110, pairing row) | cut | every cited class exists under server/src/NomNomzBot.Infrastructure (Discord, Webhooks, Obs, Vts, MediaShare, Integrations) and tools/streamdeck |
| media-share overlay "NOT BUILT" claim | corrected, S104 kept | `media_share` at FirstPartyWidgetCatalogue.cs:308; widget events not found in server/src |
| webhook "Streamlabs ships on this seam" and design-time 5-attempt schedule as settled | dropped as settled, kept as open | no Streamlabs adapter; no MaxAttempts in code |
| platform-ops 3889 to 357: entity, DTO, signature, route and DI listings of marketplace, billing, analytics, stream-admin, platform-admin cut to code pointers; decisions and open items kept | built parts pointed at code | git grep 2026-12-13: IBundleImportService, ISubscriptionService, IPlatformAnalyticsService, IIpcDevModeService exist |
| platform-ops stream tools (IStreamToolsService, presets, schedules, set_stream_metadata) | kept as open design | git grep found no match in server/src |
| platform-ops open and unchecked | scaling log-first design, G2-G16 admin gaps, S-KEK-LINUX-MAC, KMS adapter kept open; PlatformSource backfill and legacy ChannelSubscription retirement marked "not checked" | no code match or not verified |

### Round 4 spec-b (twitch-platform, finished)

- twitch-platform 1892 to about 455 lines: entity, DTO, signature, route and DI listings cut to code pointers (Supporters, LiveOpsController, StartRaidAction, IRunOnceGuard verified to exist).
- Open items kept: webhook path, IAppSettingsService, RLS, RedisEventBus, S024, S019-remaining, S031, S032, login-flag delta.
- Dependency table cut to pins, accepted and avoided lists; no Stoney quotes found in removed text.

### Round 4 spec-c (economy-engagement)

| Cut | What | Proof |
|---|---|---|
| economy-engagement 2533 to 182 | entity, DTO, signature, route and DI listings cut to code pointers | paths exist: Application/Economy/Services, Application/Rewards/Services, Application/Giveaways, Application/Engagement, Games/ILiveGame.cs, QuoteService.cs, PronounSeeder.cs, Api/Controllers/V1 |
| drop-game tables | cost and PixelPlush tables cut to the measured result | Infrastructure/Games/Catalog/DropBumpSimulation.cs |
| shared-game-platform | narrative cut to conclusions, marked "not re-read line by line" | not verified |
| open items kept | S-WALLET-UNIQUE, S023-remaining, adjust-floor owner question, S065-remaining, S-DROP-PACK-EAGLE, live-games tier candidates | no proof of done |

Quotes moved to owner-words.md: drop game, continuous cycle, Heist/Crash, landing feel, open ecosystem, ambitious default.

### Round 4 spec-c (frontend)

| Cut | What | Proof |
|---|---|---|
| frontend.md 2090 to 482 | token, variant and component tables cut to pointers; KMP-era patterns dropped; page-map kept intact for the script; community, onboarding and editor rules condensed | dashboard/src/components/ui, src/layouts, src/styles exist (ls 2026-12-13); check-page-map.py OK |
| open items kept | S-IA-MOD-FLOORS, S-IA-GUARD, S-IA-SETUP, participant pages, V19, V25 keychain, editor-ux-gates suite, Deck route | git grep 2026-12-13 found no code |
| not in server/ | ICommunityService, IDashboardService, ISetupService, SetupStage kept as target design, marked not found | git grep 2026-12-13 |

Quotes moved to owner-words.md: navigation juggling, shield mode toggle, TTS tabs, font per language, Lead Moderator, risky items, V0, moderator permissions, V14, V21, V22, V23, V24.

### Round 4 spec-c (moderation)

| Cut | What | Proof |
|---|---|---|
| moderation.md 2346 to about 640 | 7 bundled specs condensed; entity, DTO, interface, route listings cut | headings kept: design/README.md:56 map, code cites of sections 2 and 3.x |
| spam-seed-corpus | 176-term lists cut to the measured result (135 entries) | SpamCorpusSeeder in Infrastructure |
| raid-recap | stat ledger, API and widget text cut to decisions; marked built | commits 56c6f9d20, e4b7cdf60; raid_recap.vue, StreamRecapService.cs |
| raid-defence | header "nothing built" replaced: backend built | commits ab2795c4b, a906a6e12; RaidDefenceServiceTests.cs |
| massban-research | P1 removal marked done | commit 8ba831eda, ModerationControllerRemovedScopeTests.cs |
| S-CHAT-HISTORY-REPLAY | dropped as open | commit 1d32ebfc5 |
| open items kept | S-SPAM-NETWORK, S-VIEWER-RESTRICTION-D1, S-MOD-PIPELINE-ACTIONS, S075, raid-defence API route and dashboard UI, Q1 to Q4, average viewers, open S-MOD-* and S-TOKEN-* slices | no proof of done |

### Round 4 spec-c (identity-access)

identity-access.md 2289 to 352 lines. No doc or script references it (grep).

| Cut | What | Proof |
|---|---|---|
| roles-permissions | entity, DTO, interface code blocks and the 222+25 key and 27 permission tables cut to rules plus pointers | `ActionDefinitionSeeder.cs`, `IamCatalogSeeder.cs`, `AuthorizationEvents.cs`, `PermissionLevel.cs` |
| role-login-scopes | "draft" status dropped; Twitch login and View as marked built; code inventory table cut | `TwitchLoginRole.cs`, `TwitchLoginScopes.cs`, `LoginView.vue:131-148`, `HttpViewAsScope.cs`, `ViewAsBanner.vue` |
| open scope question | settled as "minimal set, widen per feature" | `TwitchLoginScopes.cs`, `FeatureScopeMap.cs` |
| federation-oidc | DTO, interface, DI tables and sequence detail cut; built vs not built split | built: `Contracts/Federation/*`, `FederationController.cs`; not built (kept open): handshake, remote bus and adapters, OpenIddict issuer, OIDC client registrar, mTLS, outbound dispatcher |
| saas-flow, deployment-profile, decisions-resolved | diagrams cut; properties and binding decisions kept | none needed |
| open items kept | Kick, YouTube, X role split; S-ROLE-LOGIN-TOKEN; S-ROLE-SCOPE-UPGRADE; S-RETIRE-LEGACY; S-JWT-HANDLER; unbuilt federation parts | no proof of done |

Quotes moved to owner-words.md: 2 (2026-10-11 role login, 2026-10-16 view as). The 2026-10-19 OBS quote was already there.

Quotes moved to owner-words.md: link answers, aidan, emoji, raid recap, rate defense, mass-ban research, thecodedrift, hate-raid goal, flag+notify.

## Round 4 audits-research (audits)

audits.md 2612 to 471 lines. No script reads audits.md (grep scripts/, .githooks, .github).

| section | verdict | proof |
|---|---|---|
| sleak-review | 14 findings cut to 10 bullets; marked "re-check on Vue" | pre-Vue pixels, no code proof |
| usability-inventory 09-24 scope plan + findings-ledger L2-L17 | ledger merged into B2-B8 (same findings twice), ledger-only items kept; fixed items already listed with proof stay out | `AuthService.cs:570`, `PermissionService.cs:174`, `AutoModerationHandler.cs:102-103`; open: `SCOPES_REQUIRED` and `IEventHandler<CatalogItemPurchasedEvent>` not found, `ApplyWatchTimeBatchAsync` only defined (git grep 2026-12-13) |
| admin-and-authoring, shortcomings plan, stability F-table, widget-quality, code-editor-ide | trimmed to open items, ids kept | not re-verified items marked as such |
| ui-page-drawings, ui-placement-ledger | drawings and about 500 table rows cut to rules plus pointers | S-IA-* still open in the plan (lines 654-706) |
| design-consistency-plan, overlay-and-drop-fix-plan | icon, route, screen tables cut to counts; done parts removed | `ObsControlService.cs:718,1205`, `DropGameIdleBoardTests.cs:42-48`, `PageBody.vue:29`; Subathon not found (git grep) so kept open |
| goal-brief, build-todo, roadmap | shortened, owner calls kept | no proof of done |

Quotes moved to owner-words.md: 8 (clearance to execute 2026-10-11; overlay-and-drop answers and requests). Unresolved: cut tables are re-derivable from code, not re-verified row by row; check-research-coverage fails on research.md (no "Coverage ledger" section, not touched by this lane).

### Round 4 audits-research (research)

| Cut | What | Proof |
|---|---|---|
| research.md 2485 to 560 | six papers condensed to decisions and sources; "Today" narratives, pixel layouts and history dropped | UI paper sections 1, 9, 12, 14 already gone (KMP app removed 2026-10-21) |
| open items kept | old-bot gaps 5-9, 12, 19, 20; all 77 owner questions; S-UF-* items; capability-parity R2-R9; youtube-verification-film unrun shots | no sha proves them done |
| unresolved | check-research-coverage.py fails: no "Coverage ledger" section (failed before this round; an earlier round removed the ledger) | script output |

Quotes moved to owner-words.md: none (all verbatim quotes kept in place).
