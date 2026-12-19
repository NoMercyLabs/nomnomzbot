# Open work that the execution plan misses

Date: 2026-12-19. Read-only check on master 181a66e4c. Nothing was built, run or tested.

How to read this:
- "Checked" means I read or searched the code in this run.
- "Source only" means a document says it is open and I did not prove it in code.
- DOCS means `C:/Projects/NoMercyLabs/nomnomzbot/.claude/docs/design`.
- INFRA means `server/src/NomNomzBot.Infrastructure`. API means `server/src/NomNomzBot.Api`.
- "No plan row" means a word search of the plan found no row for it.
- Sizes: S, M, L, XL.

# 1. Missing work

## Group A. The two editors (newest owner request)

- **X-01 Multi-layer overlay editor**
  - Source: DOCS/owner-words.md:374; DOCS/owner-vision-2026-12-15.md, ask 4.
  - Owner: "inventorize everything still needed for a full multi layer obs overlay editor". Vision ask 4 (summary, not a quote): a fully interactive scene editor that beats StreamElements.
  - Area: overlay editor. Files: `dashboard/src/views/dashboard/visual-editor`, INFRA/Obs/LayoutEditor, API `ObsController.cs`.
  - Size: XL. Split it with the lists in `overlay-findings.md`, `over-needs.md` and `spec/overlay-editor.md` in this folder.
  - State: the page is on master behind the flag `visual-editor`. `overlay-findings.md` says it reads OBS and saves nothing.
  - No plan row. S-OVL-SCENES (line 206) is three full-screen widgets, not an editor.

- **X-02 Settings per scene, and overlay sets**
  - Source: `visual-editor-plan.md` sections 4 and 11; memory `overlay-sets-visual-editor-decisions-2026-12-08.md`.
  - Owner: "we need to add more configuration for scenes".
  - Area: overlays, database. Files: INFRA/Widgets, both migration sets. Size: L.
  - Checked: no OverlaySet or SceneOverride model in server/src. No plan row.

- **X-03 Save the visual editor plan where it cannot be lost**
  - Source: `C:/Projects/.work/worktrees/nnz-visual-editor/.claude/docs/design/visual-editor-plan.md`.
  - Checked: git ignores it (`.gitignore:46`) and master does not have it. This was the only copy my search found.
  - Removing that merged worktree deletes the plan, with the decisions of Stoney, Jakob and kittE.
  - Area: docs. Size: S. Do this before any worktree cleanup. Check it for viewer data before a commit.

- **X-04 Pipeline editor: the main way to build does not work for a streamer**
  - Source: DOCS/owner-words.md:374.
  - Owner: "So far I don't like the pipeline editor, it's nothing like the mockup and its still incapable or being useful." And: "a user should not have to manually pick either side."
  - Area: pipelines. Files: `dashboard/src/views/dashboard/pipelines`. Size: XL.
  - `pipeline-findings.md` in this folder says no screen lets you write the check of an If block.
  - The S-PIPE rows are loose parts. No row says "match the mockup" or "write a check".

- **X-05 Turn blocks into a widget, then into code, and back**
  - Source: memory `goal-unified-builder-scenes-marketplace-2026-12-12.md`.
  - Area: overlay editor and code editor. Size: XL. After X-01. No plan row.

- **X-06 Marketplace inside the bot, one click, no download**
  - Source: memory `goal-unified-builder-scenes-marketplace-2026-12-12.md`.
  - Owner: "Nothing requires the user to download something and then import it into the bot".
  - Files: API `MarketplaceController.cs` exists; `BundleManifest.cs` has no scene type (`overlay-findings.md`, OVR-14). Size: L.
  - Plan line 172 covers API integrations in the marketplace. S-PIPE-EXPORT (line 571) covers pipelines only.
  - Missing: whole scenes, widgets, and the permission list before install.

## Group B. Found in code: it looks finished, but does nothing or the wrong thing

- **X-07 Watch time never pays points**
  - Source: DOCS/audits.md, lines 67 to 147.
  - Checked: `ApplyWatchTimeBatchAsync` (INFRA/Economy/CurrencyEarningService.cs:171) has no caller. The rule is still seeded (`EarningRuleSeedOnOnboardingHandler.cs:45`) and offered in `RuleDialog.vue:33`.
  - Area: economy. Size: M. No plan row.

- **X-08 Chat earning uses the wrong role numbers**
  - Checked: `ChatEarningHandler.cs` gives broadcaster 5, moderator 3, VIP 2, subscriber 1. The role ladder used elsewhere has Moderator 10 and Super Mod 20. `CurrencyEarningService.cs:59` compares it with `MinRoleLevel`.
  - Result, if a rule stores ladder numbers: a rule for moderators pays nobody. Confirm what the form saves first.
  - Area: economy. Size: S. No plan row.

- **X-09 Gifted subs and resubs earn nothing**
  - Checked: no economy code names `GiftSubscriptionEvent` or `ResubscriptionEvent`. `EngagementEarningHandler.cs` handles follow, sub, cheer and raid.
  - Area: economy. Size: S. No plan row.

- **X-10 Games and giveaways for 18 and over have no way to say yes**
  - Checked: the server refuses with AGE_CONSENT_REQUIRED (INFRA/Economy/GameService.cs:308 and :552). The routes are in `GamesController.cs:174`. I found no button for it in the dashboard views.
  - S-VIEWER-GAMES (line 288) names consent, but it waits for the games decision. Giveaways need it too.
  - Area: viewer pages. Size: S.

- **X-11 A game with no win chance always loses**
  - Checked: `GameService.cs:396` reads an empty win chance as 0. Use the catalog default, or refuse to enable the game.
  - Area: games. Size: S. No plan row.

- **X-12 "Who may request" for songs is stored and never used**
  - Checked: `MinTrustLevel` exists only in the config DTOs, `MusicConfigService.cs` and tests. `MusicService` never reads it. No music component shows it now; the label text remains.
  - Remove it, or make it work. Check that the permission that replaced it also covers the public song page.
  - Area: music. Size: S. No plan row.

- **X-13 Script web calls skip the allowed-hosts list**
  - Source: DOCS/spec/code-execution.md:26.
  - Checked: `ScriptHostBridge.cs:368` accepts any https address. The dashboard has an allowed-hosts screen, so a streamer can think it protects them. Private addresses are blocked.
  - Area: security. Size: S, after the owner answers the question in the spec. No plan row.

- **X-14 Counts treat one gift bomb as many separate subs**
  - Source: DOCS/audits.md. Checked: `ChannelAnalyticsDailyProjection.cs:123` adds 1 for each gift event, next to the sub events of the receivers.
  - Not proven: the final number for a real gift bomb. Write the failing test first.
  - Area: analytics. Size: S. No plan row.

- **X-15 Background jobs can run twice during a deploy**
  - Checked: of about 50 background workers, only `TimerService` and `WebhookDeliveryWorker` use the run-once guard (`IRunOnceGuard`).
  - Some may be safe for other reasons. Make the list and mark each worker safe or guarded: N of M.
  - Area: runtime. Size: M. No plan row.

- **X-16 Two dead ends in the API**
  - Checked: `DashboardHub.cs:503` TriggerAction always answers "Not implemented" and the dashboard never calls it: remove it. `AuthController.cs:1317` says device login is not there for some providers.
  - Area: cleanup. Size: S. No plan row.

## Group C. Security and trust

- **X-17 Token safety slices were dropped from the plan**
  - Source: DOCS/spec/moderation.md, harm list item 12. DOCS/owner-words.md:272.
  - Owner: "i do encrypt them but i am sooo fucking scared something is going to happen and i loose control".
  - Missing rows: S-TOKEN-KILL-SWITCH, S-TOKEN-KEY-CUSTODY, S-TOKEN-REVOKE-ON-DISCONNECT, S-TOKEN-AUDIT, S-TOKEN-LEAST-SCOPE, S-FEDERATION-SIGNED-REQUESTS. Only S-TOKEN-USE-AUDIT (line 465) and the key ring row are in the plan.
  - Checked: no commit on master names them. Parts exist: disconnect revokes in the vault (`IntegrationsController.cs:272`), and federation messages are signed (`FederationEventSigner.cs`). Re-scope before building.
  - Area: security. Files: INFRA/Identity. Size: L.

- **X-18 Trust page**
  - Source: DOCS/owner-vision-2026-12-15.md, dream session; memory `project-first-small-streamer-testers-2026-12-15.md`.
  - Owner, on trust in the access: "That is very important."
  - Need: what each permission does, everything the bot did and why, and one button to take it all back.
  - Area: settings, public site. Size: M. No plan row.

- **X-19 Sandbox limits for user scripts**
  - Source: DOCS/spec/code-execution.md lines 21 to 31 and 407 to 477.
  - Open: separate worker process, database row security, limit on personal data in script variables, quota reservation. Most wait for an owner answer.
  - Area: security. Size: L. Source only. No plan row.

- **X-20 Security updates for packages**
  - Source: branch `chore/deps-advisories`, 2026-11-28. It took the dashboard from 38 warnings to 16 and the Stream Deck plugin from 9 to 3.
  - The branch is old. Do it again from master. Area: dependencies. Size: M. No plan row.

- **X-21 The live bot says it is not the hosted service**
  - Source: memory `project-stoney-runs-nomnomz-as-saas.md`. Owner: "I'm hosting the SaaS".
  - The setting is `self_host_full`. That hides the Billing page and skips the pipeline limit.
  - Area: deployment. Size: S. Needs his yes. Source only. No plan row.

## Group D. One feature reach everywhere, and the code editor

- **X-22 Every surface reaches every feature**
  - Source: DOCS/spec/action-reach.md:61-69; DOCS/owner-words.md:255.
  - Owner: "every user surface should expose every feature we have".
  - Nine S-REACH slices have no plan row (DOCS/research.md:247 says so too).
  - Checked: widgets and scripts already have `actions.invoke` (`OverlaySdkController.cs:518`). Left to re-check: grants per action, automation API, Stream Deck, dashboard chat line.
  - Size: L.

- **X-23 One test system with realistic data on every surface**
  - Source: DOCS/owner-words.md:216.
  - Owner: "We need to standardize all test events with realistic fake data using the official shapes, all properly browsable and filterable and orderable uniformly across all places they are used."
  - Checked: `TestEventPicker.vue` is used in 2 places, the editor test form and the script test card.
  - Area: code editor, pipelines, overlays, rewards, timers. Size: M. The old slice S-TEST-SURFACES is not in the plan.

- **X-24 Code editor rows that fell out of the plan**
  - Source: DOCS/audits.md:230-249; owner-words.md:217, :218, :225.
  - Owner: "the sdk reference bar needs an overhaul". "lets put the run and test to the left side". "we should just have a drag and drop system, just like VS Code".
  - Rows gone: S-SDK-REF, S-TEST-EDITOR-LEFT, S-PROJECT-ASSETS, S-IDE-NAV, S-IDE-E2E, S-SDK-STRICT, S-SETTINGS-PER-USE, S-PREVIEW-LOOK.
  - Much looks built under other names: file tree, search, media files, history, strict rules. First step: check each one, then keep only the leftovers.
  - Size: M.

- **X-25 Missing pipeline building blocks**
  - Source: DOCS/research.md, old-bot gap list, numbers 5, 7, 8, 9, 12, 19, 20.
  - Checked as missing: read a value from JSON, `update_reward`, lists of records, find in a list, wait until a clock time.
  - Source only: typed failure reasons, list of commands.
  - Area: pipelines. Files: INFRA pipeline actions and templating. Size: M. Not found as plan rows.

## Group E. Viewer and streamer experience

- **X-26 Giveaway winner in chat and on screen**
  - S065-remaining is plan line 692, so this is covered. Listed only to say: checked, nothing handles `GiveawayDrawnEvent` and no giveaway widget exists. Not counted.

- **X-27 Review screen after a raid wave**
  - Source: DOCS/spec/moderation.md:477-481.
  - Checked: the server has `IRaidDefenceService.ReleaseAllAsync`. No API route and no dashboard text uses raid defense.
  - Need: the banner, the list, and the button "Friendly raid: release all".
  - Area: moderation. Size: M. Check for overlap with the S-MASSBAN screen rows.

- **X-28 Overlays other than Chat Box: readable and fixed in place**
  - Source: DOCS/audits.md, overlay-and-drop-fix-plan, part B; owner-words.md:347.
  - Owner: "all of them are illegible on stream, they don't anchor correctly so they move around when resizing or changing other settings."
  - The resize calculator is on master (`INFRA/Obs/AnchorResizeCalculator.cs`). Open per the source: the other overlays, the notice when OBS could not be moved, real OBS tests, the live rollout.
  - Size: L. The live database step needs his yes on the look.

- **X-29 Two drop game types**
  - Source: DOCS/audits.md, same plan, part C. Both types, with shared settings and own settings.
  - Checked: the `S-DROP` rows exist for parts, and luck is still a stub (rows line 489). The bump rule, which decides scores, is not designed.
  - Size: L. Fold into the S-DROP rows.

- **X-30 Ideas from the dream session**
  - Source: DOCS/owner-vision-2026-12-15.md, dream session. Marked there as "ideas, not yet plan rows".
  - Remixed commands with credit; a first-stream buddy; a card after each stream and a yearly recap; squads with a shared goal bar; the mouth mascot that reacts.
  - Checked: no plan row names remix, wrapped or mascot. S-COLLAB-TOGETHER (line 43) covers part of squads.
  - Size: L in total. Put them in the idea list, each with an owner go.

- **X-31 First minutes of a new streamer**
  - Source: `C:/Projects/.work/handoff/lanes/codex-onboarding-verdict*`.
  - Owner: "Sure, let me turn it on. Like, that's the feeling I want to give".
  - Missing next to S-UF-F rows and S-GUIDED-NEW-STREAMER: cards you switch on, the "make the bot a mod" moment, and the line "You can undo this anytime" (checked: that text is not in the dashboard).
  - Size: M.

- **X-32 A public features page**
  - Source: memory `goal-dedicated-features-page.md`. Owner: "i don't want to make this page just yet, but keep it in mind".
  - Size: M. Parked until he says go. No plan row.

- **X-33 Homepage proof from real streamers**
  - Source: `C:/Projects/.work/handoff/lanes/next-stream-asks-2026-12-15.md`.
  - Ask QTkittE, aaoa and Mo if the site may name them. Size: S. People must do this. S-MARKETING-WHY (line 44) does not name it.

- **X-34 Open game platform for other developers**
  - Source: DOCS/owner-words.md:302-303. Owner: "I want an open system anyone can join, hooking up their own systems".
  - Size: XL. Idea list. Source only; not checked against every S-DROP row.

## Group F. Design, upkeep and records

- **X-35 Phone and rail faults from the 2026-12-18 screen check**
  - Source: DOCS/sleak-ui-inventory-2026-12-18.md, ranks 1 to 3.
  - The rail blocks the click on Settings (High). Bottom bar labels are cut off. The chat header is too full on a phone.
  - Area: shell. Files: `NavRail.vue`, `BottomBar.vue`. Size: S. S-IA-COMPACT is marked done, so nothing holds these faults. The `ui-shell.md` list may hold them too: merge.

- **X-36 Design kit and icon work**
  - Source: DOCS/audits.md:307-381: kit gaps, 18 partly matched controls, 11 not checked, and aaoa's 15 points.
  - Size: L. Source only. Merge with the 500-principle check instead of a separate track.

- **X-37 Average viewers per stream**
  - Source: DOCS/spec/moderation.md:472. Checked: no AverageViewers in server/src.
  - S-ANALYTICS-ASK (line 42) needs such numbers. Area: analytics, both migration sets. Size: S. No plan row.

- **X-38 Two record checks are red**
  - Checked: `scripts/check-benchmark-ledger.py` reports 57 problems. The benchmark rows point at slices that left the plan, mainly S-LAYOUT-MOCKUPS.
  - Size: S. No plan row.

- **X-39 Kick ads, next ad time, and the clip shoutout proof**
  - Source: DOCS/RE-EVALUATION-2026-12-13.md, "Keep" items.
  - Checked: `!soclip` is built. Its proof with a fake live stream is still asked. No Kick ads code found.
  - Source only: the next ad time must survive a restart. Size: S.

- **X-40 Old owner questions**
  - Source: DOCS/research.md:350-431. 77 questions, each with a recommended answer.
  - His rule now is that a choice with a recommendation is ours. Apply the safe ones and ask only the few that change policy, money or data.
  - Size: M. Only a few are in the plan (lines 925 to 930).

## Looked at and dropped: the code shows these are done

- Shop purchases run their target (`CatalogService.cs`, RunDirectTargetAsync).
- Reward permission is enforced (`RewardPermissionGate.cs`).
- The banned list reads Twitch live (`ModerationService.cs:1009`).
- A widget key no longer receives the whole event feed (`OverlayHub.cs`, OnConnectedAsync).
- Missing games are added to old channels (`GameService.cs`, ListGamesAsync).
- The shared bot can be disconnected only by a platform admin (`AuthController.cs`, DisconnectBot).
- The speech character budget is on master (7d8a32209).
- Song crossfade, SponsorBlock, skin tones, favorite emotes and one global overlay color exist.
- YouTube: quota budget, bans, badges, shared events and shoutouts landed. No umbrella row is needed.

# 2. SHIPPED rows I do not believe

There are 54 SHIPPED rows. I disbelieve 4 and doubt 2.

- **S-SUB-DASHBOARD-HUB (line 255): not believed.** `watchChannels` is the only way to `Subscribe`, and only a test calls it. Every real page uses `JoinChannel`, which sends every class. The code is there; nobody uses it. Set to PARTLY.
- **S-GATE-YAGNI (line 382): not believed.** The check runs only with `-CommitCheck` (`slice-check.ps1:235`). Nothing passes that switch: not the hooks, not CI, not a skill. Set to PARTLY.
- **S-SR-WRONGSONG-CHECK (line 311): not believed as written.** The row says the song is also removed from Spotify's queue. The code skips it when it starts. If Spotify cannot remove a queued song, change the row text. Join it with S-WRONGSONG-SPOTIFY, which is OPEN.
- **S-TTS-SAMPLES-PREGEN (line 263): not believed as written.** Only free voices are made in advance (`TtsVoiceSampleWarmer.cs`, FreeProvider "edge"). Paid voices are made on the first press. This may be the right choice for cost. Write it in the row and tell Stoney.
- **S-IA-COMPACT (line 398): doubt.** Both bars exist, but the screen check of 2026-12-18 found the rail fault in X-35. Built, not proven.
- **S-PAGE-ADMIN-PLATFORM-DEFAULTS (line 270): doubt.** The error text is fixed, as the row asks. His wider complaint about that page is not covered by it.

Rows I doubted first and now believe, after reading code:
- S-UF-V1a: built-in cooldowns per viewer are in `ChatMessageHandler.cs`.
- S-TTS-CACHE-EVICT: `TtsClipCache.cs` drops the least recently used clip.
- S-WIDGET-MAX-HEIGHT: the setting is in at least 8 widgets, not only Chat Box.
- S112: both ready checks are in `Program.cs`.
- S-MOD-IMPERSONATION-LIMITS: mass ban and nuke both refuse.
- S-UF-A7d, S-UF-A4c, S-UF-M7c, S-SR-FIRST-BUMP.

For the other 39 rows I read the row and its quoted evidence only. I found no reason to doubt them, but I did not open each proof.

# 3. Contradictions

- **C-01 Pipeline editor shape.** Older decision (2026-08-24): a tree of blocks, not a node canvas. Newest words (2026-12-19): "it's nothing like the mockup" and "a user should not have to manually pick either side". These fit together: keep the tree, match the mockup, no ports. Every S-PIPE and S-UF-A7 row must be read again with that rule.
- **C-02 Games page.** S-GAMES-SOON (line 257) follows "ALL games don't work and make no sense so remove them and mark as comming soon" (2026-10-20). But the Games page is live and a test says it is built (`gamesPage.spec.ts:20`). No newer quote was found. One owner answer settles S-GAMES-SOON, S-VIEWER-GAMES and the drop rows.
- **C-03 Outside libraries.** S-EDITOR-EXTERNAL-LIBS (line 539) adds a library by web address. Newest words (2026-12-07): "I think it's better to only allow our own assets for the time being." Park the row.
- **C-04 Language of the bot.** Line 926 still asks if the bot replies in other languages. The 2026-12-15 vision asks for every language the market really uses. The "if" is answered. Only "what selects the language" is left, and that is ours to decide.
- **C-05 Speech in the browser.** S-UF-T1c must not bring back browser speech. Decision of 2026-10-05, enforced by `scripts/check-no-speech-synthesis.py`: bot speech is server audio only.
- **C-06 Automatic bans.** Owner (2026-10-10): "i do want to have hate raids and follow bots and best viewer spam to be autoban". theCodeDrift (2026-10-12) prefers flag and notify. The spam spec says a follow spike gives zero bans. The owner's words win for those three cases. The rule across channels stays restrict only.
- **C-07 Undo or wait.** S-UI-DELETE-WAITS makes a delete wait for the server. S-UF-X2a and S-UF-A1c ask for an instant delete with Undo. Pick one rule: instant with Undo when it can be undone, wait when it cannot.
- **C-08 Confirm in moderation.** S-UF-M5a says routine actions need no confirm. Commit c53eed388 kept one. Decide it once, with C-07.
- **C-09 Swear words.** S-PROFANITY-OFF-STILL-BLOCKS (line 245) is OPEN. `TtsDispatchService.cs:181` and `:237` censor only when the setting is on, and a waiting branch tests that. The block may come from another filter. Land the test, then look at the spam and chat filters.
- **C-10 Scaling question.** The S035 question about a shared connection layer is old: row line 402 says the Redis layer is built.
- **C-11 Numbers.** The plan says 85 of 99 lists have no sort. The rows check measured 59 of 97. Use the script, not the text.
- **C-12 Coming-soon pages.** Library and Gallery are in the sidebar (`navigation.ts:261`, `:267`) and open an empty page. X-01 and X-06 change what Gallery means. Decide that before S-IA-GALLERY and S-OVL-GALLERY.

The same work under two names. Keep one row each:
- S-IA-PALETTE and S-UF-N2a.
- S-IA-PINS and S-UF-N1d.
- S-SR-VIEWER-BLOCK and S-UF-M8b.
- S-LOCALE-INFRA and S-UF-I3d.
- S-SUBATHON-GLOBAL at lines 131 and 525.
- S-LIST-SORT and the order rows.
- S-BOT-IMPORT and S-IMPORT-FIREBOT: one parent, one child.
- The shared empty, error and undo rows (S-UI) and S-UF-X1b, X2a, X3a, X4b.

# 4. Unmerged branches and leftovers

Nothing was changed. Every delete needs Stoney's yes.

## Land these
- `board/r3-s-access-pages-part-tts-21` (e3f6fbe63): speech rules and pronunciation are read-only without the write right. 6 files. Not in master. Land it as part of S-ACCESS-PAGES.
- `board/r3-s-mod-text-gate-part-reward-24` (ca04251ba): tests only. Not in master. Land it; it proves the reward part of S-MOD-TEXT-GATE.
- `board/r3-s-profanity-off-still-blocks-13` (de120216b): tests only. Not in master. Land it; see C-09.

## Finish this one
- Worktree `C:/Projects/.work/worktrees/board-s-payload-full-objects-guard-3`: its branch is in master, but 4 files are staged and not committed (goal and voice trigger widget handlers, with tests). Do not remove it. Finish or save the work first.

## Do again
- `chore/deps-advisories` (a982f2523): not in master and old. Start again from master (X-20), then drop it.

## Keep, then decide
- `wip/pc-main-uncommitted-2026-12-14` (5c94db73a) and `devbox/rescue-windows-local` (dcdd176b1): Stoney's old uncommitted work. The two differ by one skill file, so one copy is enough.
  - 34 files are the same as master. 69 and 68 differ. 2 exist only there: `fix-overlays-and-drop.md` and `WidgetServiceFixedOverlayTests.cs`.
  - The resize calculator and the game start gate are already in master. Compare the rest during X-28.
- `wip/visual-editor-handoff` (f6c3b8796): mockups with real viewer data. Never push it. The editor itself is in master. Keep it local until X-01 no longer needs the mockups.
- Worktree `nnz-visual-editor` (ab427e546): merged and clean, but it holds the only plan copy (X-03). Save the plan and the other ignored notes first.
- `stash@{0}`: 52 files, on old commit 43b9e35d. I did not compare it with master. Look at it before any drop.
- `origin/claude/nomnomzbot-user-flow-7ep6zr` (ec816bab3): the user-flow plan. The S-UF rows replaced it. Drop it after a yes.

## Already in master, safe to delete after a yes
- `codex/tts-balance`: one patch looks different, but the same feature is in master as 7d8a32209.
- `backup/master-pre-sync-2026-11-19`, `codex/tts-style`, `deploy/music-fixes-live`, `feat/admin-eventsub-section`, `feat/drop-game-garden`.
- `feat/overlay-recap`, `feat/overlay-themes`, `feat/reward-auto-accept`, `fix/google-privacy-sitemap`, `fix/widget-test-preview`.
- `fix/youtube-cannot-break-spotify`, `worktree-agent-a5e1d655e6d315fcf`.
- `origin/ci/theme-color`, `origin/docs/lean-claude-md`, `origin/feat/rules-gate-infra`, `origin/wip/paused-admin-walk`.
- 148 lines in the list of merged local branches (this includes master itself). Most are old board branches.
- Worktree `.claude/worktrees/prepush-gate` (d22316ce7): merged. Check that no gate script uses it first.

## Loose files in the main folder
- `--interval` and `package-lock.json` in the repo root are not tracked and look like accidents. Not opened. Ask the session that made them.
