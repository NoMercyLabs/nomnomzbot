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
