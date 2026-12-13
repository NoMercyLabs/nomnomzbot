# Benchmarks (one section per topic)

> Merged on 2026-12-13 from 11 files. Benchmarks merged; scripts/check-benchmark-ledger.py splits on the file markers. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bfb5d30f2`.

Sources:

- `design/benchmarks/chat-display.md` (2026-10-12)
- `design/benchmarks/clone-check.md` (2026-10-11)
- `design/benchmarks/code-editor.md` (2026-10-07)
- `design/benchmarks/dashboard-ia.md` (2026-10-11)
- `design/benchmarks/drop-game.md` (2026-11-13)
- `design/benchmarks/moderation-tools.md` (2026-10-10)
- `design/benchmarks/overlay-widgets.md` (2026-11-17)
- `design/benchmarks/page-layouts.md` (2026-10-12)
- `design/benchmarks/pipeline-editor.md` (2026-10-07)
- `design/benchmarks/song-request-playback.md` (2026-10-19)
- `design/benchmarks/spotify-youtube-crossfade.md` (2026-11-24)

<!-- file: benchmarks/chat-display.md -->
<!-- merged-from: design/benchmarks/chat-display.md | last change 2026-10-12 -->

# Benchmark: chat display options and reading accessibility

Method, 2026-10-12. Twitch's help page returned only a "Loading" shell to a plain fetch, so it was read in a real browser (Chrome DevTools MCP, page text). Chatterino's wiki lists no settings, so its rows come from the settings source file `Settings.hpp`. FrankerFaceZ's home page names only broad areas, so its rows come from `src/modules/chat/index.js`. 7TV's site lists emote features only and no chat display settings (fetched, nothing to source); it is not used for rows. The NoMercy docs rows come from the files in `C:/Projects/NoMercy/docs/nomercy-docs/src` read this run. Grimoira `doc` found nothing for these terms, and its `workspace_search` was unavailable ("set CLAUDE_PROJECT_DIR"), so the code was found with a scoped grep.

Ours = `app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/feature/chat/` read this run. Today no chat display option is user-settable: a grep of the app for text scale, font scale, reduce motion, dyslexia and high contrast found only `FallbackFonts.kt`. Every "have" below therefore means "rendered, fixed, no user control", and the control is the slice.

## Products

- Twitch chat settings (Chat Basics) https://help.twitch.tv/s/article/chat-basics
- Chatterino 2 settings source https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp
- FrankerFaceZ chat settings source https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js
- NoMercy docs reading menu (A11yMenu) https://docs.nomercy.tv

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| Show or hide timestamps | Twitch "Show Timestamp"; Chatterino `showTimestamps` | https://help.twitch.tv/s/article/chat-basics | fixed HH:mm per line `ChatScreen.kt:392-393`, no toggle | partial | S-CHAT-DISPLAY-OPTIONS |
| Timestamp format (12h, 24h, seconds) | Chatterino `timestampFormat`; FFZ `chat.timestamp-format` | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | local 24h only `ChatScreen.kt:1244` | partial | S-CHAT-DISPLAY-OPTIONS |
| Timestamp size | FFZ `chat.timestamp-size` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | none | not-doing | Timestamp size follows the one font size; a second size control adds clutter for no reading gain |
| Show or hide badges | Twitch "Customizable Badge"; Chatterino `showBadges*` | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | badge strip 18 dp `ChatScreen.kt:456-457`, no toggle | partial | S-CHAT-DISPLAY-OPTIONS |
| Hide badges by kind (sub, vanity, third-party) | Chatterino `showBadgesSubscription`, `showBadgesVanity`, `showBadgesFfz`, `showBadgesSevenTV` | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Show or hide avatars | Chatterino and FFZ do not; NoMercy mockup need | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | avatar before badges `ChatScreen.kt:448-449`, no toggle | partial | S-CHAT-DISPLAY-OPTIONS |
| Platform icon per line (multi-platform) | none of the four; ours only | https://help.twitch.tv/s/article/chat-basics | not in the feed line | missing | S-CHAT-DISPLAY-OPTIONS |
| Name colour: on / adjusted / off | Chatterino `colorUsernames`, `colorizeNicknames` | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | name colour shown as sent, no control | partial | S-CHAT-DISPLAY-OPTIONS |
| Readable colours (adjust hard-to-read names) | Twitch "Readable Colors" | https://help.twitch.tv/s/article/chat-basics | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Minimum contrast for name colours | FFZ `chat.adjustment-mode`, `chat.adjustment-contrast` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Bold names | Chatterino `boldUsernames` | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | none | not-doing | Bold name is a fixed design-system weight; the owner asked for fonts and size, and weight adds no access gain |
| Font family | Chatterino `chatFontFamily`; FFZ `chat.font-family`; NoMercy docs font menu | https://docs.nomercy.tv | app theme font only, no choice | missing | S-CHAT-DISPLAY-OPTIONS |
| Dyslexia-friendly font (Hyperlegible, Lexend) | NoMercy docs `FONTS` list | https://docs.nomercy.tv | none (`FallbackFonts.kt` is glyph fallback only) | missing | S-CHAT-DISPLAY-OPTIONS |
| Monospace font | NoMercy docs `FONTS` list | https://docs.nomercy.tv | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Font size, several steps | Twitch "Font Size" (four sizes); Chatterino `chatFontSize`; FFZ `chat.font-size`; NoMercy docs 100/112/125/150 percent | https://help.twitch.tv/s/article/chat-basics | fixed sizes, no control | missing | S-CHAT-DISPLAY-OPTIONS |
| Whole row scales with font size (name, emote, badge) | Twitch "all other elements scale proportionally" | https://help.twitch.tv/s/article/chat-basics | badge 18 dp and emote 24 dp are fixed | missing | S-CHAT-DISPLAY-OPTIONS |
| Line and message spacing | Chatterino `separateMessages`; NoMercy docs "Wide" spacing | https://docs.nomercy.tv | fixed row padding | missing | S-CHAT-DISPLAY-OPTIONS |
| WCAG 1.4.12 text spacing preset | NoMercy docs `data-spacing='wide'` (letter 0.12em, word 0.16em, line 2) | https://docs.nomercy.tv | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Alternating row backgrounds | Chatterino `alternateMessages` | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Emote size | Chatterino `emoteScale`; FFZ emote scale | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | `emoteSize: Dp = 24.dp` parameter `ChatMessageFragments.kt:48`, not user-set | partial | S-CHAT-DISPLAY-OPTIONS |
| Animated emotes on or off | Twitch "Animated Emotes"; Chatterino `animateEmotes`; FFZ `chat.emotes.animated` | https://help.twitch.tv/s/article/chat-basics | `AnimatedNetworkImage` always animates `ChatMessageFragments.kt:64` | partial | S-CHAT-DISPLAY-OPTIONS |
| Follow the system reduced-motion setting | NoMercy docs `prefers-reduced-motion` rule | https://docs.nomercy.tv | not checked in the app | missing | S-CHAT-DISPLAY-OPTIONS |
| Deleted messages: hide, strike, show | Chatterino `hideModerated`; FFZ `chat.filtering.remove-deleted`, `chat.filtering.display-deleted` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | deleted mark on the line `ChatController.kt:279`, one fixed look | partial | S-CHAT-DISPLAY-OPTIONS |
| Click to reveal a deleted message | FFZ `chat.filtering.click-to-reveal` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Highlight messages that mention you | FFZ `chat.filtering.highlight-mentions` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | mentions coloured in text `ChatMessageFragments.kt:86`, no row highlight | partial | S-CHAT-DISPLAY-OPTIONS |
| Custom highlight colour | FFZ `chat.filtering.mention-color` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | none | not-doing | The highlight uses the design-system accent tint; a free colour picker can break contrast, so we offer on/off and strength only |
| High contrast mode | NoMercy docs syntax theme "High contrast" | https://docs.nomercy.tv | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Narrow reading width (about 65 characters) | NoMercy docs `data-reading-width='narrow'` | https://docs.nomercy.tv | feed fills the panel | missing | S-CHAT-DISPLAY-OPTIONS |
| Read aloud with speed control | NoMercy docs `ReadAloud` (0.75, 1, 1.25, 1.5) | https://docs.nomercy.tv | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Settings kept per user, applied before first paint | NoMercy docs: one attribute on html plus one localStorage key each | https://docs.nomercy.tv | no per-user chat settings | missing | S-CHAT-DISPLAY-OPTIONS |
| Settings reachable from the page, not only a menu | NoMercy docs A11yMenu popover; Twitch chat settings gear | https://help.twitch.tv/s/article/chat-basics | none | missing | S-CHAT-DISPLAY-OPTIONS |
| Hide commands from the feed | Chatterino `hideModerationActions` style filters; ours | https://raw.githubusercontent.com/Chatterino/chatterino2/master/src/singletons/Settings.hpp | "Hide commands" button in the mockup header | partial | S-CHAT-DISPLAY-OPTIONS |
| Rich link previews in chat | FFZ `chat.rich.enabled` | https://raw.githubusercontent.com/FrankerFaceZ/FrankerFaceZ/master/src/modules/chat/index.js | none | not-doing | Link previews fetch third-party pages from the viewer's browser; privacy cost outweighs the gain for a moderation feed |
| Light, dark and system theme | NoMercy docs `THEMES` | https://docs.nomercy.tv | app theme (design system tokens) | have | |

---

<!-- file: benchmarks/clone-check.md -->
<!-- merged-from: design/benchmarks/clone-check.md | last change 2026-10-11 -->

# Benchmark: clone check for S-GATE-DRY

Method: docs of each tool fetched 2026-10-11, and the tools run live on this tree the same day (worktree of master b51643bc7). Goal from the plan entry S-GATE-DRY: find a copied block of 15 or more lines in the slice's touched C# and Kotlin files against the whole tree, name both places, and run on Windows in scripts/slice-check.ps1 and the app gate.

Live runs (all on Windows 10, Node 22.14.0, Java 21.0.5):
- jscpd 5.4.1 (npm install into a scratch folder). Probe: a new untracked file holding 25 lines copied from an existing C# file. `jscpd --changed --min-lines 15 --min-tokens 50 --format csharp server/src ZzCloneProbe.cs` exit 1, 13 s, output: `Clone found (csharp) [NEW]`, `ZzCloneProbe.cs [1:5 - 25:65] (25 lines, 94 tokens)` and `NomNomzBot.Infrastructure\Platform\Eventing\TwitchEventSubHostedService.cs [61:5 - 85:65]`, `Found 1 clones (1 new).` The probe file was deleted after the run.
- jscpd plain run, same limits, Migrations ignored: C# 2471 files, 443 clones, 8378 duplicated lines (2.51 percent), 0.6 s scan; Kotlin 907 files, 509 clones, 10381 duplicated lines (4.35 percent), 0.8 s scan. So a gate with no baseline fails on day one.
- PMD CPD 7.28.0 (latest release 2026-09-25, from the GitHub releases API). C# whole tree: 38 files skipped with `Lexical error` (raw string literals and `$$` strings), then `java.lang.OutOfMemoryError: Java heap space` at the default heap and again with `PMD_JAVA_OPTS=-Xmx6g` (whether the variable took effect: not checked). No report. Kotlin whole tree with `-Xmx4g`, `--minimum-tokens 80`: exit 4, 32.6 s, 1131 duplications, 0 files skipped, report is the whole tree (no filter to touched files).
- ReSharper CLI: `dotnet jb --help` (pinned 2026.2.1) lists only `inspectcode` and `cleanupcode`; `dotnet jb dupfinder --help` prints `Command dupfinder is not found`.
- detekt and SonarScanner: docs only. Neither was run (detekt is not in app/build.gradle.kts or the version catalog, checked by grep; SonarScanner needs a server in every documented example).

## Products

- jscpd 5.4.1 https://github.com/kucherenko/jscpd
- PMD CPD 7.28.0 https://pmd.github.io/pmd/pmd_userdocs_cpd.html
- ReSharper command line tools 2026.2.1 https://www.jetbrains.com/help/resharper/ReSharper_Command_Line_Tools.html
- detekt 2.0.0-alpha.6 https://detekt.dev/docs/intro
- SonarScanner CLI with SonarQube Server https://docs.sonarsource.com/sonarqube-server/latest/analyzing-source-code/scanners/sonarscanner/

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| Find exact copied blocks in C# | jscpd, PMD CPD, SonarScanner | https://github.com/kucherenko/jscpd | no clone check in scripts/slice-check.ps1 (gates only CodeRedundancy and LanguageUsage, lines 277-282) | missing | S-GATE-DRY |
| Find exact copied blocks in Kotlin | jscpd, PMD CPD, SonarScanner | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | app has no lint and no clone check | missing | S-GATE-DRY |
| Set the floor in lines (we need 15 lines) | jscpd | https://github.com/kucherenko/jscpd | no clone check; jscpd 5.4.1 help lists `-l, --min-lines` | missing | S-GATE-DRY |
| Set the floor in tokens only (no line option) | PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | no clone check; PMD offers only `--minimum-tokens` | missing | S-GATE-DRY |
| Floor fixed by the product (100 tokens over 10 lines) | SonarScanner | https://docs.sonarsource.com/sonarqube-server/latest/user-guide/code-metrics/metrics-definition/ | no clone check; cannot be set to 15 lines | missing | S-GATE-DRY |
| Report only clones that touch changed files, scan the whole tree | jscpd | https://github.com/kucherenko/jscpd | no clone check; jscpd `--changed` proven live: probe copy named both places in 13 s | missing | S-GATE-DRY |
| Name both places with file and line range | jscpd, PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | no clone check; both tools print both files and lines in the live runs | missing | S-GATE-DRY |
| Fail the gate on new clones only (baseline) | jscpd | https://github.com/kucherenko/jscpd | no clone check; today the tree holds 443 C# and 509 Kotlin clones at 15 lines | missing | S-GATE-DRY |
| Baseline file rebuilt when HEAD moves | jscpd | https://github.com/kucherenko/jscpd | none; jscpd wrote .jscpd-baseline.json at the repo root, so it needs a gitignore line | missing | S-GATE-DRY |
| Exit code on duplicates | jscpd, PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | Invoke-Native in scripts/slice-check.ps1:44 judges exit codes | partial | S-GATE-DRY |
| Machine-readable report (json, sarif) | jscpd, PMD CPD, ReSharper inspectcode | https://github.com/kucherenko/jscpd | slice-check.ps1:265 reads the ReSharper XML report | partial | S-GATE-DRY |
| Runs on Windows from PowerShell | jscpd, PMD CPD, ReSharper CLI | https://github.com/kucherenko/jscpd | slice-check.ps1 already runs dotnet tools and gradlew.bat on Windows | partial | S-GATE-DRY |
| C# 14 raw string literals parse | jscpd | https://github.com/kucherenko/jscpd | jscpd scanned 2471 C# files and printed no error in the live run (skips not checked file by file) | missing | S-GATE-DRY |
| C# raw string literals fail the lexer (38 files skipped) | PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | live run: 38 files skipped with Lexical error; a gate that skips files cannot find a copy of them | not-doing | PMD skips 38 C# files in the live run, so the gate would miss copies in them |
| Memory use on the full C# tree | PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | live run: OutOfMemoryError at the default heap and at -Xmx6g | not-doing | PMD ran out of memory on the C# tree in two runs, so it cannot gate the server |
| Restrict the report to touched files | PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | live Kotlin run printed 1131 whole-tree duplications; the gate must filter the output itself | missing | S-GATE-DRY |
| Ignore generated folders (Migrations, bin, obj) | jscpd, PMD CPD | https://github.com/kucherenko/jscpd | no clone check; jscpd `--ignore` globs used in the live run; PMD has `--exclude` | missing | S-GATE-DRY |
| Respect .gitignore by default | jscpd | https://github.com/kucherenko/jscpd | jscpd 5.4.1 help lists `--no-gitignore`; the live run used it | missing | S-GATE-DRY |
| Fail when nothing was scanned | jscpd | https://github.com/kucherenko/jscpd | no clone check; jscpd has `--fail-on-empty` | missing | S-GATE-DRY |
| Ignore renamed identifiers and literals (type 2 clones) | jscpd, PMD CPD | https://pmd.github.io/pmd/pmd_userdocs_cpd.html | no clone check; PMD lists no Kotlin support for these flags | missing | S-GATE-DRY |
| Semantic clones with an embedding model | jscpd | https://github.com/kucherenko/jscpd | not wanted; the model download is 548 MB per jscpd 5.4.1 help | not-doing | The gate needs copied blocks only, and a 548 MB model download is too heavy |
| Dead code, complexity and health score in the same tool | jscpd | https://github.com/kucherenko/jscpd | dead-code is the job of S-GATE-YAGNI | not-doing | S-GATE-YAGNI owns unused code; this gate does one job |
| Duplicate finder in ReSharper CLI | ReSharper CLI | https://blog.jetbrains.com/dotnet/2021/08/12/sunsetting-dupfinder-command-line-tool/ | dotnet jb dupfinder: Command dupfinder is not found | not-doing | JetBrains removed dupFinder from release 2021.3; pinned 2026.2.1 has none |
| Clone inspection inside jb inspectcode | ReSharper CLI | https://www.jetbrains.com/help/resharper/InspectCode.html | gate reads CodeRedundancy and LanguageUsage only; the inspection list page was not fetched (404), so this row is not checked | not-doing | The CLI help lists no duplicate command and the jb report categories gated today hold no clone check |
| Clone detection rule in detekt | detekt | https://detekt.dev/docs/rules/complexity | none; the complexity page lists 15 rules and only StringLiteralDuplication is close | not-doing | detekt has no clone rule; StringLiteralDuplication finds repeated strings only |
| Server-side duplication metrics and dashboard | SonarScanner | https://docs.sonarsource.com/sonarqube-server/latest/analyzing-source-code/scanners/sonarscanner/ | none; every documented example passes sonar.host.url and a token | not-doing | Needs a SonarQube server and Java 21, and the 10-line floor cannot be set to 15 |
| Runtime and install cost | jscpd, PMD CPD | https://github.com/kucherenko/jscpd | jscpd needs Node (22.14.0 here, CI not checked); PMD needs Java 21 (here) and a 4 GB heap | partial | S-GATE-DRY |

## Result

Ledger gate: `python scripts/check-benchmark-ledger.py` printed `check-benchmark-ledger: 0 problem(s)`.

Only jscpd met every part of the goal in a live run. PMD CPD works for Kotlin only. ReSharper CLI and detekt have no clone finder. SonarScanner needs a server.

Open points for the slice (not checked): Node on the CI runner; the cost of `--changed` when HEAD moves (13 s for C#, about 2 s for Kotlin here); the right token floor that matches 15 lines (the live run used 50 tokens with a 15 line floor).

Proposal, not settled: pick jscpd 5.4.1 with `--changed --min-lines 15`, because it alone named both places, filtered to the touched files against the whole tree, parsed all C# and Kotlin files, and ran on Windows in the live runs.

---

<!-- file: benchmarks/code-editor.md -->
<!-- merged-from: design/benchmarks/code-editor.md | last change 2026-10-07 -->

# Benchmark: widget code editor

Method: product docs fetched 2026-10-07 (one source URL per row). Ours = server/src/NomNomzBot.Api/Assets/editor/ (editor.js, preview.js, preview-sdk.js, index.html), read this run. Rows marked "Monaco default" rely on Monaco's built-in behaviour and were not exercised live (not checked live). Re-checked 2026-10-07 in a real browser (Chrome DevTools MCP): Firebot docs loaded live; the CodeSandbox live docs sit behind a Cloudflare challenge that never cleared, so they were read through web.archive.org copies. A CodeSandbox row whose page has no matching line has Source "not checked".

## Products

- VS Code https://code.visualstudio.com/docs/editor/codebasics
- VS Code REST Client (.http files) https://marketplace.visualstudio.com/items?itemName=humao.rest-client
- CodePen https://blog.codepen.io/documentation/
- StackBlitz https://developer.stackblitz.com/guides/user-guide/what-is-stackblitz
- CodeSandbox https://codesandbox.io/docs/learn/vm-sandboxes/preview
- StreamElements custom widget editor https://docs.streamelements.com/overlays/custom-widget
- Streamer.bot https://docs.streamer.bot/guide/actions
- Firebot https://docs.firebot.app/v5/core/events

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| Multi-cursor editing | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:635 (multiCursorModifier ctrlCmd) | have | |
| Find and replace in file (regex, case) | VS Code | https://code.visualstudio.com/docs/editor/codebasics | Monaco default find widget, editor.js:610 | have | |
| Code folding | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:627 | have | |
| Minimap toggle | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:1164 toggleMinimap | have | |
| Split editors side by side | VS Code | https://code.visualstudio.com/docs/editor/codebasics | one editor, one active tab (index.html:170-171) | missing | S-EDITOR-SPLIT-VIEW |
| Completions, parameter info, hover docs | VS Code | https://code.visualstudio.com/docs/editor/intellisense | editor.js:630-633, SDK types editor.js:603 | have | |
| Snippets (user and built-in) | VS Code | https://code.visualstudio.com/docs/editor/userdefinedsnippets | no snippet provider in editor.js | missing | S-EDITOR-SNIPPETS |
| Emmet abbreviation expand in HTML/CSS | VS Code | https://code.visualstudio.com/docs/editor/emmet | no emmet in editor files | missing | S-EDITOR-SNIPPETS |
| JSON schema completion and validation for JSON input | VS Code | https://code.visualstudio.com/docs/languages/json | event JSON is a plain textarea, index.html:106; Monaco tab in progress | partial | S-EDITOR-JSON-SCHEMA |
| Rename symbol across files | VS Code | https://code.visualstudio.com/docs/editor/refactoring | Monaco TS service, editor.js:601; .vue models via vue-script-model.js (not checked live) | partial | S-EDITOR-CODE-NAV |
| Quick fix lightbulb and code actions | VS Code | https://code.visualstudio.com/docs/editor/refactoring | Monaco default for TS, editor.js:601 (not checked live) | partial | S-EDITOR-CODE-NAV |
| Command palette | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:1046 commands, 1665 F1 and Ctrl+Shift+P | have | |
| Quick open file by name | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:1668 Ctrl+P opens files palette | have | |
| Search across files | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:808 runSearch, case-insensitive substring, 200 hits max | partial | S-EDITOR-SEARCH-REPLACE |
| Replace across files | VS Code | https://code.visualstudio.com/docs/editor/codebasics | runSearch only lists hits, editor.js:808-847 | missing | S-EDITOR-SEARCH-REPLACE |
| Go to definition, peek, find references | VS Code | https://code.visualstudio.com/docs/editor/editingevolved | Monaco TS service, editor.js:601 (cross-file not checked live) | partial | S-EDITOR-CODE-NAV |
| Outline / go to symbol in file | VS Code | https://code.visualstudio.com/docs/editor/editingevolved | Monaco default Ctrl+Shift+O (not checked live); no outline view in index.html | partial | S-EDITOR-SEARCH-REPLACE |
| Breadcrumbs | VS Code | https://code.visualstudio.com/docs/editor/editingevolved | none in index.html:169-173 | missing | S-EDITOR-CODE-NAV |
| Problems panel with click-to-reveal | VS Code | https://code.visualstudio.com/docs/editor/editingevolved | editor.js:657 renderProblems, 765 sidebar, 799 revealMarker | have | |
| Problem count in status bar | VS Code | https://code.visualstudio.com/docs/editor/editingevolved | index.html:202 problemCount | have | |
| Build errors shown as editor markers | CodePen | https://blog.codepen.io/documentation/console/ | editor.js:1188 showBuildErrors, 1214 setModelMarkers | have | |
| File tree with new, rename, delete | StackBlitz | https://developer.stackblitz.com/guides/user-guide/what-is-stackblitz | editor.js:386, 395, 408, tree 429-523 | have | |
| Asset upload (images, sounds, fonts) | CodePen | https://blog.codepen.io/documentation/adding-external-resources/ | no upload or drop handler in editor.js, preview.js | missing | S-EDITOR-ASSETS |
| External library by URL or search | CodePen | https://blog.codepen.io/documentation/adding-external-resources/ | fixed map only: react, vue (preview.js:28-33) | partial | S-EDITOR-EXTERNAL-LIBS |
| npm dependencies panel | CodeSandbox | not checked (the archived Preview and overview pages carry no dependency text) | fixed esm.sh map, preview.js:28-33 | partial | S-EDITOR-EXTERNAL-LIBS |
| Live preview updates as you type | CodePen | https://blog.codepen.io/documentation/ | editor.js:370 schedule() on content change | have | |
| Preview in sandboxed iframe | StackBlitz | https://developer.stackblitz.com/guides/user-guide/what-is-stackblitz | index.html:184 sandbox allow-scripts | have | |
| Preview error overlay with stack | CodeSandbox | not checked (the archived Preview page does not mention an error overlay) | index.html:186-193 previewError | have | |
| Preview size presets (phone, 1080p, custom) | StackBlitz | https://developer.stackblitz.com/guides/user-guide/what-is-stackblitz | none; preview pane only resizes by splitter (editor.js:729) | missing | S-EDITOR-PREVIEW-SIZES |
| Preview background (transparent, stream frame, chroma) | StreamElements | https://docs.streamelements.com/overlays/custom-widget | none in index.html:178-196 | missing | S-EDITOR-PREVIEW-SIZES |
| Hide or show preview, resizable panels | CodePen | https://blog.codepen.io/documentation/full-screen-editing/ | editor.js:720 setPreviewCollapsed, splitters 729, 1690 | have | |
| Fire an event sample at the widget | StreamElements | https://docs.streamelements.com/overlays/custom-widget-events | fire bar, preview.js:291-406, index.html:93-110 | have | |
| Edit event data before firing | Streamer.bot | https://docs.streamer.bot/guide/actions | plain textarea, index.html:106; Monaco tab in progress | partial | S-EDITOR-EVENT-TAB |
| Saved named test cases per widget | VS Code | https://code.visualstudio.com/docs/debugtest/debugging-configuration | none; sample edited in memory only, preview.js:360 | missing | S-EDITOR-TEST-CASES |
| Run a command/trigger with chosen user role and args | Streamer.bot | https://docs.streamer.bot/guide/actions | index.html:126-138, editor.js:1348-1440 | have | |
| Request file with Send Request CodeLens | REST Client | https://marketplace.visualstudio.com/items?itemName=humao.rest-client | none; no CodeLens provider in editor.js | missing | S-EDITOR-RUN-CODELENS |
| Environments and variables for test data | REST Client | https://marketplace.visualstudio.com/items?itemName=humao.rest-client | WIDGET_SETTINGS only, preview.js:103 | partial | S-EDITOR-TEST-CASES |
| Request history, re-run an earlier send | REST Client | https://marketplace.visualstudio.com/items?itemName=humao.rest-client | none; fire log keeps current run only, preview.js:436 | missing | S-EDITOR-RUN-TIMELINE |
| Inspect variables of a run | Streamer.bot | https://docs.streamer.bot/guide/actions | test-run result panel, editor.js:1427-1440 | partial | S-EDITOR-RUN-TIMELINE |
| Test effect list with the event's own metadata | Firebot | https://docs.firebot.app/v5/core/events (Simulate Event button; it fills placeholder data) | sample per event type, preview.js:302 | partial | S-EDITOR-REAL-SAMPLES |
| Record what the widget would send to the bot | Streamer.bot | https://docs.streamer.bot/guide/actions | preview log kinds fired/action/claim, preview.js:420-434; actions recorded only | partial | S-EDITOR-REAL-ACTIONS |
| Action history with status and duration | Streamer.bot | https://docs.streamer.bot/guide/actions | log has no duration or status, preview.js:436 | missing | S-EDITOR-RUN-TIMELINE |
| Console capture with levels and time | CodePen | https://blog.codepen.io/documentation/console/ | preview.js:453-499, index.html:114-120 | have | |
| Console clear button | CodePen | https://blog.codepen.io/documentation/console/ | preview.js:493-499 | have | |
| Type code into the console (REPL) | CodePen | https://blog.codepen.io/documentation/console/ | read-only list, index.html:120 | missing | S-EDITOR-CONSOLE-REPL |
| Console filter by level or text | CodeSandbox | not checked (the archived overview says only: browser devtools are available, so you get the browser console inside the editor) | none in index.html:114-120 | missing | S-EDITOR-CONSOLE-REPL |
| Logpoints (log without editing code) | VS Code | https://code.visualstudio.com/docs/debugtest/debugging | none | missing | S-EDITOR-CONSOLE-REPL |
| Breakpoints, call stack, watch | VS Code | https://code.visualstudio.com/docs/debugtest/debugging | none | not-doing | Browser devtools already debug the sandboxed iframe; a debugger is a large build (proposed, Stoney to confirm) |
| Test explorer with run icons in gutter | VS Code | https://code.visualstudio.com/docs/debugtest/testing | none | missing | S-EDITOR-RUN-CODELENS |
| Widget settings form from fields definition | StreamElements | https://docs.streamelements.com/overlays/custom-widget | settings reach preview (preview-sdk.js:38, preview.js:103); no form or Fields tab | partial | S-EDITOR-FIELDS-TAB |
| Field types (text, number, boolean, color) | StreamElements | https://docs.streamelements.com/overlays/custom-widget | none in editor files | missing | S-EDITOR-FIELDS-TAB |
| Editor theme choice, remembered | VS Code | https://code.visualstudio.com/docs/editor/profiles | editor.js:856-863, 1019 localStorage | have | |
| Word wrap toggle | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:1157 toggleWrap | have | |
| Font size and tab size settings | CodePen | https://blog.codepen.io/documentation/pen-editor/ | fixed fontSize 13, tabSize constant, editor.js:616, 636 | missing | S-EDITOR-EDITOR-SETTINGS |
| Custom keyboard shortcuts | VS Code | https://code.visualstudio.com/docs/editor/settings-sync | fixed shortcuts, editor.js:1665-1686 | missing | S-EDITOR-EDITOR-SETTINGS |
| Settings sync across devices | VS Code | https://code.visualstudio.com/docs/editor/settings-sync | theme in localStorage only, editor.js:1019 | not-doing | Browser-local choices are enough for a streamer editor; account sync is out of scope for now |
| Format document | VS Code | https://code.visualstudio.com/docs/languages/json | editor.js:1615, 1050 | have | |
| Save with Ctrl+S, compile result shown | CodePen | https://blog.codepen.io/documentation/autosave/ | editor.js:1557, 1174, 1218 | have | |
| Autosave of drafts | CodePen | https://blog.codepen.io/documentation/autosave/ | save only on Ctrl+S or button, editor.js:1557 | missing | S-EDITOR-DIRTY-AUTOSAVE |
| Warning when leaving with unsaved changes | CodePen | https://blog.codepen.io/documentation/autosave/ | editor.js:1230-1262 | have | |
| Version history with rollback | VS Code | https://code.visualstudio.com/docs/editor/codebasics | editor.js:1264-1340, rollback 1275 | have | |
| Diff view between versions or saved copy | VS Code | https://code.visualstudio.com/docs/editor/codebasics | no createDiffEditor in editor files | missing | S-EDITOR-VERSION-DIFF |
| Share link to a widget | StackBlitz | https://developer.stackblitz.com/guides/user-guide/what-is-stackblitz | none; bundle metadata only, editor.js:1585 | missing | S-EDITOR-SHARE-FORK |
| Fork or duplicate a widget | StackBlitz | https://developer.stackblitz.com/guides/user-guide/what-is-stackblitz | none in index.html | missing | S-EDITOR-SHARE-FORK |
| Import and export a widget | Streamer.bot | https://docs.streamer.bot/guide/actions | bundle view only, index.html:160-161 | partial | S-EDITOR-SHARE-FORK |
| In-editor docs for the widget SDK and events | StreamElements | https://docs.streamelements.com/overlays/custom-widget-events | SDK types only, editor.js:603; no docs pane | partial | S-EDITOR-EVENT-CATALOG-VIEW |
| Shortcut list for newcomers | VS Code | https://code.visualstudio.com/docs/editor/codebasics | shortcuts only in tooltips, editor.js:167-175 | partial | S-EDITOR-EDITOR-SETTINGS |
| Workspace-level config file (per-project settings) | VS Code | https://code.visualstudio.com/docs/editor/workspaces | none | not-doing | A widget is one bundle; per-project config files add nothing the Fields tab will not cover |
| Element inspector: click an element in the preview to open its source line | CodeSandbox | https://web.archive.org/web/2026/https://codesandbox.io/docs/learn/vm-sandboxes/preview (click an element on the preview to open the matching code in the editor) | no inspector in index.html or preview.js (grep inspect: no match) | missing | S-EDITOR-ELEMENT-INSPECTOR |

## Ranking

1. S-EDITOR-EVENT-TAB - firing real event JSON is the core test loop; a Monaco tab with schema, completion and validation replaces the textarea (index.html:106).
2. S-EDITOR-TEST-CASES - saved named test cases make a repeat check one click; today every edit is lost on reload.
3. S-EDITOR-JSON-SCHEMA - a schema from the event types stops bad samples before they fire.
4. S-EDITOR-REAL-ACTIONS - actions are only recorded, so a streamer cannot see TTS or chat output actually happen.
5. S-EDITOR-FIELDS-TAB - widgets are configured by streamers; they must test settings in the preview without code.
6. S-EDITOR-PREVIEW-SIZES - widgets run in a stream scene at fixed sizes; the preview must show them.
7. S-EDITOR-REAL-SAMPLES - samples that carry the exact fields Twitch sends catch missing-field bugs.
8. S-EDITOR-CONSOLE-REPL - typing a call into the live widget context finds bugs without edit and reload.
9. S-EDITOR-RUN-TIMELINE - status and duration per fire show which step failed and how slow it was.
10. S-EDITOR-ASSETS - widgets need images and sounds; no upload means no real test of a styled alert.

---

<!-- file: benchmarks/dashboard-ia.md -->
<!-- merged-from: design/benchmarks/dashboard-ia.md | last change 2026-10-11 -->

# Benchmark: dashboard information architecture (who finds what, where)

Method: sources are the three lane notes (L4a desktop bots, L4b web bots, L4c platform tools), read 2026-10-11, and every row keeps a source URL the lane read. Ours comes from the app census in the research paper ui-restructure-research-2026-10-11.md (section 1 for today, sections 3 to 8 for the target). "none in census" means the page census lists no such surface. Lane gaps (login walls, unread pages) stay marked unverified in the lane notes and are not used as proof here.

## Products

- Streamer.bot (desktop) https://docs.streamer.bot/guide/actions
- Firebot (desktop) https://docs.firebot.app/quickstart
- Mix It Up (desktop) https://mixitup.bot/docs/getting-started
- SAMMI (desktop) https://sammi.solutions/docs
- Aitum Nexus (desktop) https://app.aitum.help/
- Lumia Stream (desktop) https://lumiastream.com/
- Fossabot (web) https://fossabot.com/docs/getting-started.md
- Nightbot (web) https://docs.nightbot.tv/setup
- StreamElements (web) https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview
- Streamlabs Cloudbot and dashboard (web) https://support.streamlabs.com/hc/en-us/articles/24731458781851
- Moobot (web) https://moo.bot/docs
- Wizebot (web) https://wizebot.tv/en/services
- Botrix (web) https://botrix.live/assets/i18n/en/menu.json
- Sery_Bot (chat commands, no dashboard) https://docs.sery.bot/
- Twitch Stream Manager https://help.twitch.tv/s/article/stream-manager?language=en_US
- Twitch Mod View https://help.twitch.tv/s/article/mod-view?language=en_US
- Twitch Creator Dashboard https://help.twitch.tv/s/article/creator-dashboard?language=en_US
- YouTube Studio Live Control Room https://support.google.com/youtube/answer/2907883
- Kick creator dashboard and moderator dashboard https://help.kick.com/en/articles/7120642-understanding-your-kick-creator-dashboard
- Twitch Chat and Events (OBS dock) https://help.twitch.tv/s/article/creator-chat-and-events?language=en_US

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| One left sidebar with collapsible groups as the main nav | Streamer.bot | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/assets/view-actions.png | 9 sidebar groups in ShellNav.kt:113-202; Setup group starts collapsed (ShellScreen.kt:893) | have | - |
| Sidebar groups named by the job the user does | Firebot, Lumia Stream | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/directives/sidebar/sidebar.js | Groups follow the kind of thing (Chat has 12 pages, Music 6); target is 8 job groups | partial | S-IA-NAV |
| Live page is the first link, set-up pages below it | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/services/sidebar-manager.service.js | Home is first (Dashboard, read-only for Moderator); no live layout shaped by role and stream state | partial | S-IA-ROLE-HOMES |
| Flat nav of 34 pages with no groups | Mix It Up | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.WPF/MainWindow.xaml.cs | - | not-doing | A flat list of 34 pages does not guide users; we group pages by job |
| User hides or reorders nav pages with a drag handle and a checkbox | Mix It Up | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.WPF/Controls/MainControls/MainMenuControl.xaml | none in census | missing | S-IA-PINS |
| Sidebar contracts to an icon rail and remembers the state | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/services/sidebar-manager.service.js | none in census | missing | S-IA-COMPACT |
| Nav item hidden when the user is below its read floor | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/directives/sidebar/sidebar.js | Read floor per page in ShellNav.kt:113-202; page hidden below it | have | - |
| Tabs inside one page instead of many small pages | Nightbot, Streamlabs | https://support.streamlabs.com/hc/en-us/articles/50635570817435 | 22 keyed tab rows today; 11 old pages become tabs in the target | partial | S-IA-NAV |
| Settings as a left list of categories with a description | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/controllers/settings.controller.js | Settings page exists in Setup; target is 6 tabs | partial | S-IA-SETUP |
| Account settings behind the avatar menu | Streamlabs | https://support.streamlabs.com/hc/en-us/articles/42197722049947 | Profile menu holds identity, theme, language and the switch into Admin | have | - |
| Language and dark or light theme in the profile menu | StreamElements, Moobot | https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview | Language and theme live in the profile menus of both shells (paper-1 sections 1.3 and 2) | have | - |
| Help icon on every page that opens its own docs page | Mix It Up | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.WPF/Controls/MainControls/MainMenuControl.xaml | none in census | missing | S-IA-NAV |
| Language picker that serves 30 or more languages | Wizebot | https://panel.wizebot.tv/ | Language is chosen in 3 places; owner asked for a font per language | partial | S-KMP-FONTS |
| Role ladder with plain role names | Twitch Creator Dashboard | https://help.twitch.tv/s/article/Managing-Roles-for-your-Channel?language=en_US | Ladder Viewer to Broadcaster; the UI still says "Super Mod" instead of Lead Moderator | partial | S-IA-SPEC |
| Numbered user levels shown to streamers | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474423416722-StreamElements-Chatbot-Complete-Guide-Resources | - | not-doing | Users see role names, never numbers (settled rule in the product statement) |
| Permission list shaped like the nav (Read and Modify per module) | Botrix | https://botrix.live/assets/i18n/en/routes/subusers.json | Each page has a read floor and a manage floor; no per-user view of them | partial | S-IA-PEOPLE |
| Action disabled with the reason when the user is below the manage floor | Streamlabs, Botrix | https://support.streamlabs.com/hc/en-us/articles/6094149476123 | Settled rule: hide below read floor, disable with reason below manage floor | have | - |
| Roles manager sits next to the people it governs | Twitch Creator Dashboard | https://help.twitch.tv/s/article/Managing-Roles-for-your-Channel?language=en_US | Roles page is in Setup today; target moves it to People | partial | S-IA-PEOPLE |
| Moderator view is a subset of the streamer view | Twitch Stream Manager, Twitch Mod View, Kick | https://help.twitch.tv/s/article/mod-view?language=en_US | One shell for every role; a role sees a subset (settled rule) | have | - |
| Moderator lobby that lists the live channels you moderate | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | none in census | missing | S-IA-ROLE-HOMES |
| Channel switcher at the top of the nav | Fossabot, Moobot, Twitch Mod View | https://fossabot.com/docs/commands/custom-commands.md | Multi-Chat page covers many channels; old addresses have no channel (#/slug) | partial | S-IA-ROUTES |
| One queue for held messages, reports and unban requests | Twitch Stream Manager, Twitch Mod View | https://help.twitch.tv/s/article/stream-manager?language=en_US | Moderation Queue page exists; target merges held messages, reports, appeals and unbans | partial | S-IA-PEOPLE |
| Mod action log with filters | Twitch Stream Manager, Kick | https://help.kick.com/en/articles/10162074-moderation-features-guide | History page lists moderation actions; target is a People tab with platform filter | partial | S-IA-PEOPLE |
| Moderation settings and live mod tools reachable from one place | Twitch Creator Dashboard, Kick | https://help.kick.com/en/articles/7120642-understanding-your-kick-creator-dashboard | Moderation has 4 routes on 1 screen; Community and Roles sit elsewhere | partial | S-IA-PEOPLE |
| Viewer card beside chat with history, notes, points and roles | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Community page lists viewers; card in a side panel is the target | partial | S-IA-PEOPLE |
| Grid of buttons for live use, apart from the set-up screens | SAMMI, Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/templates/_control-deck.html | none in census | missing | S-IA-DECK |
| Button grid for phone or tablet with a QR code to connect | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/templates/_control-deck.html | none in census | missing | S-IA-DECK |
| Remote apps that press the deck buttons from any device | SAMMI | https://github.com/SAMMISolutions/docs/blob/3f8819d/doc_posts/_components/deck-app.md | none in census | missing | S-IA-DECK |
| Quick triggers: pin any command as a button on the home page | Aitum Nexus | https://app.aitum.help/commands/quick-triggers | none in census | missing | S-IA-DECK |
| Quick commands pinned into slots of a dashboard window | Mix It Up | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.Base/ViewModel/Dashboard/QuickCommandsDashboardControlViewModel.cs | none in census | missing | S-IA-DECK |
| Quick Actions panel with search and categories | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | none in census | missing | S-IA-DECK |
| User picks which quick actions appear | Twitch Stream Manager | https://help.twitch.tv/s/article/how-to-use-polls?language=en_US | none in census | missing | S-IA-DECK |
| Stream Deck plugin that shows the same buttons | Aitum Nexus, SAMMI, Mix It Up | https://github.com/SAMMISolutions/docs/blob/3f8819d/doc_posts/_integrations/elgato_stream_deck.md | Stream Deck spec exists (spec/stream-deck.md) and POST /automation/v1/invoke exists; no Deck page yet | partial | S-IA-DECK |
| Pop-out window for a second monitor | Twitch Stream Manager, YouTube Live Control Room | https://support.google.com/youtube/answer/2907883 | none in census | missing | S-IA-DECK |
| Dashboard window with several layouts and a pick-list per slot | Mix It Up | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.Base/ViewModel/Dashboard/DashboardWindowViewModel.cs | none in census | missing | S-IA-DECK |
| One-click panic button for chat modes | Streamlabs | https://support.streamlabs.com/hc/en-us/articles/4406124398235 | none in census | missing | S-IA-DECK |
| Shield mode toggle in the chat header | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | none in census | missing | S-IA-NAV |
| Shield mode swaps the page to a preset layout | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | none in census | missing | S-IA-ROLE-HOMES |
| Same action by panel and by chat command | Twitch Stream Manager, Twitch chat | https://help.twitch.tv/s/article/chat-commands?language=en_US | 36 built-in commands exist; Deck buttons bind the existing action catalogue | partial | S-IA-DECK |
| Catalogue of action types shared by commands and buttons | Mix It Up | https://github.com/MixItUpBot/Desktop/tree/c5a3497/MixItUp.Base/Model/Actions | Existing action catalogue; Deck buttons bind to it (paper-1 section 4) | have | - |
| Search palette over pages and tabs | Twitch Creator Dashboard | https://help.twitch.tv/s/article/creator-dashboard?language=en_US | none in census | missing | S-IA-PALETTE |
| Search that finds and runs buttons, triggers and commands | SAMMI | https://github.com/SAMMISolutions/docs/blob/3f8819d/doc_posts/_components/core.md | none in census | missing | S-IA-PALETTE |
| Favourites the user chooses | Streamer.bot | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/01.actions.md | none in census | missing | S-IA-PINS |
| Layout choice stored on the account, not in the browser | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | none in census | missing | S-IA-PINS |
| Default layout per role | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | none in census | missing | S-IA-PINS |
| Reset to default after customising | Twitch Stream Manager, Kick | https://help.kick.com/en/articles/7120642-understanding-your-kick-creator-dashboard | none in census | missing | S-IA-PINS |
| Named layouts the user switches from a title drop-down | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | - | not-doing | Home layout follows role and stream state; pins replace hand-built layouts |
| Free drag-and-resize panels in an edit mode | Twitch Mod View, Kick | https://help.kick.com/en/articles/10162074-moderation-features-guide | - | not-doing | Fixed layout per role keeps one tested shell; the Deck covers custom actions |
| Home board where the user picks which widgets show | Moobot | https://moo.bot/docs/adjusting-your-moobot-dashboard | - | not-doing | A new user must see a full home, not a partial board; layout is fixed per role |
| Triggers, actions and overlays made in one place | Streamer.bot, Aitum Nexus, Mix It Up | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/01.actions.md | Commands, Pipelines, Widgets sit in the Chat group; target is one Build group | partial | S-IA-NAV |
| Default commands and custom commands in separate tabs | Nightbot, StreamElements | https://docs.nightbot.tv/control-panel/commands | Commands page exists; target has Custom and Built-in tabs (36 built-in) | partial | S-IA-TRIGGERS |
| Stream events answered on one page | Mix It Up, StreamElements | https://support.streamelements.com/hc/en-us/articles/10474423416722-StreamElements-Chatbot-Complete-Guide-Resources | Alerts and Event Responses both answer stream events | partial | S-IA-TRIGGERS |
| Chat triggers, voice triggers and timers as tabs | Nightbot, Firebot | https://docs.nightbot.tv/control-panel/timers | Three separate pages today; target is one page with 3 tabs | partial | S-IA-TRIGGERS |
| Overlay gallery with a link and test button per overlay | StreamElements, Streamlabs | https://support.streamlabs.com/hc/en-us/articles/24731458781851 | Widgets page with 23 widget kinds; target is Overlays with Gallery and My overlays | partial | S-IA-GALLERY |
| Start from a template in every create flow | SAMMI, StreamElements | https://support.streamelements.com/hc/en-us/articles/10474662182162-Quick-Start-Guide | none in census | missing | S-IA-GALLERY |
| Import and export of shareable bundles | Streamer.bot, SAMMI | https://github.com/Streamerbot/docs/blob/main/streamerbot/4.examples/starter-pack.md | Bundles page in Setup; target moves it to Gallery | partial | S-IA-GALLERY |
| Starter content in a new channel | Streamer.bot, Mix It Up | https://github.com/Streamerbot/docs/blob/main/streamerbot/4.examples/starter-pack.md | none in census | missing | S-IA-STARTER |
| Sounds, files, quotes and random responses in one library | Streamer.bot, Mix It Up | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/assets/credits_1.png | Sound Clips, Assets, Pick Lists and Quotes are 4 pages; Sound Clips and Assets share sounds:read | partial | S-IA-LIBRARY |
| One home for each feature and each setting | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474423416722-StreamElements-Chatbot-Complete-Guide-Resources | Ko-fi sits on Webhooks and Supporters; Twitch app credentials sit in 3 places | partial | S-IA-GUARD |
| Song queue and settings as tabs of one page | Nightbot, StreamElements | https://docs.nightbot.tv/control-panel/song-requests | Music and Song Requests are 2 entries for one flow | partial | S-IA-MEDIA |
| TTS controls split into tabs by type | Lumia Stream, Mix It Up | https://github.com/lumiastream/lumia-translations/blob/main/src/translations/en.translations.json | TTS is one page; owner asked for tabs split by type | partial | S-IA-MEDIA |
| Request queue with approve or deny | Fossabot | https://fossabot.com/docs/mediarequest/moderation.md | Media Share page exists; target tabs Queue and Settings | partial | S-IA-MEDIA |
| Public viewer pages for points, store, songs and leaderboard | Botrix, StreamElements | https://support.streamelements.com/hc/en-us/articles/10474806635410-Manage-Your-Public-StreamElements-Profile | Viewer shell has 6 pages (ParticipantNav.kt:115-133) | partial | S-IA-ROLE-HOMES |
| Public commands page with search and role filter | Fossabot, Nightbot | https://fossabot.com/xqc/commands | Public viewer pages stay plain server HTML (OverlayHostController.cs:35, Program.cs:965-970) | partial | S-IA-ROLE-HOMES |
| Separate login for viewers on a separate host | Wizebot | https://panel.wizebot.tv/ | - | not-doing | One sign-in screen serves every role; only the shell differs |
| All settings only by chat command, no screen | Sery_Bot | https://docs.sery.bot/commands/channel-settings/ | - | not-doing | Users need an overview on screen; chat commands stay a second door |
| One always-visible place for connection status | Streamer.bot, SAMMI | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/assets/view-actions.png | none in census | missing | S-IA-SETUP |
| One-click power button to connect all services | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/directives/sidebar/sidebar.js | none in census | missing | S-IA-SETUP |
| Connect step shown inline on the feature page | Aitum Nexus | https://app.aitum.help/concepts/Integrations | OBS page holds the connection form today; target shows the connect step inline | partial | S-IA-SETUP |
| Integrations as the one home for every credential | Mix It Up, Aitum Nexus, Lumia Stream | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.WPF/Controls/MainControls/ServicesControl.xaml.cs | Integrations exists in Setup; Twitch app credentials also in the wizard and Settings | partial | S-IA-SETUP |
| First-run wizard | Firebot, Mix It Up, Lumia Stream | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/directives/modals/misc/setup-wizard-modal.js | A setup wizard exists | have | - |
| Sign in with the platform and land in the dashboard | Fossabot, Nightbot | https://fossabot.com/docs/getting-started.md | A sign-in screen exists and leads into the shell | have | - |
| Wizard teaches the model with a worked example | Mix It Up | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.WPF/Windows/Wizard/NewUserWizardWindow.xaml | none in census | missing | S-IA-STARTER |
| Empty state that explains the feature and offers one primary action | Firebot | https://github.com/crowbartools/Firebot/blob/master/src/gui/app/templates/_control-deck.html | none in census | missing | S-IA-STARTER |
| Quick tour button inside the product | Moobot | https://moo.bot/docs/adjusting-your-moobot-dashboard | none in census | missing | S-IA-STARTER |
| Set-up checklist before going live | Streamer.bot | https://github.com/Streamerbot/docs/blob/main/streamerbot/1.get-started/2.setup/1.broadcasters.md | none in census | missing | S-IA-ROLE-HOMES |
| Mobile moderator view with reorder or hide of widgets | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | none in census | missing | S-IA-COMPACT |
| Phone layout with a short bottom bar and a More sheet | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Target: sidebar 840dp and up, icon rail 600 to 839, bottom bar under 600 | missing | S-IA-COMPACT |
| Phone layout of the full bot dashboard (no web bot documents one) | Streamlabs, Moobot, Wizebot, Botrix | https://moo.bot/docs | none in census | missing | S-IA-COMPACT |
| Platform chips that filter chat and feeds | StreamElements, Lumia Stream | https://support.streamelements.com/hc/en-us/articles/10474542090770-Activity-Feed-Overview | none in census | missing | S-IA-PLATFORM |
| One place to edit title and game | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview | Stream group has Alerts, Analytics, Schedule; no stream info editor | missing | S-IA-STREAM |
| Edit stream info per platform with an All platforms option | Mix It Up, Streamer.bot | https://mixitup.bot/docs/getting-started | none in census | missing | S-IA-PLATFORM |
| Action disabled with the reason when a platform lacks it | Aitum Nexus | https://app.aitum.help/getting-started | none in census | missing | S-IA-PLATFORM |
| Activity feed from every platform in one place | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474542090770-Activity-Feed-Overview | none in census | missing | S-IA-PLATFORM |
| Sidebar group per platform | Streamer.bot | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/assets/view-actions.png | - | not-doing | One uniform dashboard for all platforms; no per-platform page tree |
| Reward pages per platform | Mix It Up, Lumia Stream | https://github.com/MixItUpBot/Desktop/blob/c5a3497/MixItUp.WPF/MainWindow.xaml.cs | - | not-doing | Channel Points covers rewards; platform limits show as disabled actions |
| Global platform switch in the avatar menu | Streamlabs | https://support.streamlabs.com/hc/en-us/articles/50635570817435 | - | not-doing | Platform chips filter each view; one global switch hides other platforms |
| Live data without a refresh | YouTube Live Control Room | https://support.google.com/youtube/answer/2853833 | 22 of 70 app controllers listen for live changes (ConfigChangeRefresh.kt:21-33) | partial | S-IA-LIVE-EVERYWHERE |
| Attention inbox on the home page | Moobot, Twitch Stream Manager | https://moo.bot/docs/adjusting-your-moobot-dashboard | Dashboard page exists, read-only; no inbox | partial | S-IA-ROLE-HOMES |
| Stream health panel | Twitch Stream Manager, YouTube Live Control Room | https://support.google.com/youtube/answer/2853833 | none in census | missing | S-IA-ROLE-HOMES |
| Activity feed with filters | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | none in census | missing | S-IA-ROLE-HOMES |
| Start polls and predictions from presets | Twitch Stream Manager | https://help.twitch.tv/s/article/channel-points-predictions?language=en_US | none in census | missing | S-IA-STREAM |
| Raid, ad, marker and clip actions on one Interactions tab | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | none in census | missing | S-IA-STREAM |
| Schedule inside the stream page | YouTube Live Control Room | https://support.google.com/youtube/answer/2907883 | Schedule is its own page today | partial | S-IA-STREAM |
| Scene and source control on the live page | Streamer.bot | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/01.core/assets/view-actions.png | OBS page exists; the connection form on it moves to Integrations | partial | S-IA-STREAM |
| VTube Studio hotkeys next to the other live controls | Aitum Nexus | https://app.aitum.help/ | VTube Studio page exists in Connect; target moves it to Live | partial | S-IA-STREAM |
| Analytics tabs for stream, chat and growth | Twitch Creator Dashboard | https://help.twitch.tv/s/article/creator-dashboard?language=en_US | Analytics page exists in Stream; target is a tabbed page in Live | partial | S-IA-STREAM |
| Multi-platform chat with one tab per account | Streamer.bot, Lumia Stream | https://github.com/Streamerbot/docs/blob/main/streamerbot/2.guide/04.extra-features/1.chat.md | Chat and Multi-Chat are 2 pages; target is 1 page with All my channels | partial | S-IA-NAV |

---

<!-- file: benchmarks/drop-game.md -->
<!-- merged-from: design/benchmarks/drop-game.md | last change 2026-11-13 -->

# Benchmark: drop game (chat-driven overlay drop game)

Method: source files read 2026-10-08. The two CodingGarden repos and Instafluff/PenguinDrop were read file by file through `gh api` raw contents (client/app.js, client/config.js, server/src/highScores.js, index.js, config.js, README.md). The PixelPlush settings form is script-rendered, so it was opened in a real browser (Chrome DevTools MCP, take_snapshot of the Parachute Drop setup form). Ours = server/src/NomNomzBot.Infrastructure/Games/Catalog/DropGame.cs, Games/LiveGameEngine.cs, Economy/GameService.cs and Content/Widgets/Assets/drop_game.vue, read this run. Spec: `spec/drop-game.md`.

## Products

- SeedlingDrop (CodingGarden) https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js
- ChristmasDrop (CodingGarden) https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js
- PixelPlush Parachute Drop (setup page) https://www.pixelplush.dev/twitch.html?type=parachute
- PenguinDrop (Instafluff, the original both CodingGarden games adapt) https://github.com/Instafluff/PenguinDrop/blob/HEAD/README.md

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| Chat command `!drop` starts a drop | SeedlingDrop, ChristmasDrop, PixelPlush, PenguinDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (startsWith '!drop') | DropGame.cs:32 (InputKeywords) | have | |
| One active drop per user | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (currentUsers) | DropGame.cs:66-68 | have | |
| Custom command name per channel | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (field "Command (e.g. !drop)") | DropGame.cs:32 (keyword fixed in code) | partial | S-DROP-SETTINGS |
| Drop with an emoji argument | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js (twemoji.parse of arg) | none | missing | S-DROP-CUSTOM-IMAGE |
| Drop with `me` (viewer avatar) | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (arg === 'me') | none | missing | S-DROP-CUSTOM-IMAGE |
| Drop with a channel emote | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (emote markdown match) | none | missing | S-DROP-CUSTOM-IMAGE |
| Foreign image URL loaded through a third-party proxy | SeedlingDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (duckduckgo proxy URL) | none | not-doing | Reason: a third-party proxy leaks the viewer IP and can vanish; our own server image fetch is in S-DROP-CUSTOM-IMAGE |
| Score by distance from target center (graded 0-100) | SeedlingDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (finalScore) | DropGame.cs:152-157 (Score: 100 on the center, 0 at the radius edge, linear) | have | |
| Leaderboard of best unique players on screen | SeedlingDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (renderLeaderBoard) | drop_game.vue:125-130 (round results only) | partial | S-DROP-SCORES |
| Persisted high scores per event and platform | SeedlingDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/server/src/highScores.js | none (GamePlay rows hold payout, no landing score) | missing | S-DROP-SCORES |
| Score chat commands (top, recent, high, low) | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (instructions text) | none | missing | S-DROP-SCORES |
| Mod reset command | PixelPlush, PenguinDrop | https://github.com/Instafluff/PenguinDrop/blob/HEAD/README.md (resetdrop) | LiveGameEngine.cs (cancel by REST only, no chat command) | partial | S-DROP-MODES |
| Queue drops, then start all at once (group drop) | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (!queuedrop, !startdrop) | DropGame.cs:36 (60 s lobby window, one mode) | partial | S-DROP-MODES |
| Group drop only switch | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (GROUP DROP ONLY) | none | missing | S-DROP-MODES |
| Raid drop timer (a raid triggers a drop) | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (RAID DROP TIMER) | none | missing | S-DROP-MODES |
| Owner clears all landed items by chat | ChristmasDrop | https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js (!clear) | none | missing | S-DROP-MODES |
| Channel point redemption starts a drop | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (CHANNEL POINT COST) | none | missing | S-DROP-REDEEM |
| Channel point and bit cheer variants | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (CHANNEL POINT CHEERS, BIT CHEERS) | none | missing | S-DROP-REDEEM |
| Ready cooldown between drops | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (TIME TIL READY) | none (one drop per round only) | missing | S-DROP-REDEEM |
| Overlay hides until a drop happens | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (HIDE UNTIL DROP) | drop_game.vue:105 (v-if visible, set by round_open) | have | |
| Auto-hide / refresh timer in seconds | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (REFRESH TIMER 90) | drop_game.vue:16,78-81 (hideAfterMs) | have | |
| Target position setting, or a random target | PixelPlush, PenguinDrop | https://github.com/Instafluff/PenguinDrop/blob/HEAD/README.md (randomTarget) | DropGame.cs:43 (random only, no fixed option) | partial | S-DROP-SETTINGS |
| Theme choice (several visual sets) | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (CHOOSE THEME, 13 options) | none (one fixed track look) | missing | S-DROP-THEMEPACK |
| Background and clouds toggles | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (BACKGROUND, CLOUDS) | none | missing | S-DROP-THEMEPACK |
| Landed item changes look by score (seedling grows) | SeedlingDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (addSeedling) | drop_game.vue:173-182 (dot, green when hit) | partial | S-DROP-THEMEPACK |
| Chute animation follows direction and speed | PenguinDrop | https://github.com/Instafluff/PenguinDrop/blob/HEAD/README.md (newChute) | none | missing | S-DROP-THEMEPACK |
| Eagle drops a viewer into a nest (owner theme idea) | owner request 2026-10-07 | plan OWNER REQUEST drop game | none | missing | S-DROP-PACK-EAGLE |
| Random horizontal and vertical velocity per drop | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (doDrop velocity) | none (landing is a number, no path) | missing | S-DROP-PHYSICS |
| Wind: speed changes back and forth in flight | PenguinDrop | https://github.com/Instafluff/PenguinDrop/blob/HEAD/README.md (windyFloat) | none | missing | S-DROP-PHYSICS |
| Drop-to-drop collisions in the air | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js (elasticCollisionWith) | none | missing | S-DROP-PHYSICS |
| Landed items fall off when a new drop hits them | ChristmasDrop | https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js (dropCollidedOrnaments) | none | missing | S-DROP-PERSIST |
| Landed items survive an overlay reload | ChristmasDrop | https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js (localStorage.ornaments) | LiveGameEngine.cs (session StateJson, not replayed to a new overlay) | partial | S-DROP-RELOAD |
| Sound effects volume and notification volume | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (SOUND VOLUME, NOTIFICATION VOLUME) | none | missing | S-DROP-AUDIO |
| Chat announcement with a format string | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (CHAT ANNOUNCEMENT MESSAGE FORMAT) | none | missing | S-DROP-ANNOUNCE |
| Result decided away from the browser (seeded, replayable) | none; every product rolls Math.random in the browser | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (Math.random in doDrop) | DropGame.cs:71 (server roll, no seed or path sent) | partial | S-DROP-SEED |
| Overlay scales with the browser source size | SeedlingDrop, ChristmasDrop | https://github.com/CodingGarden/ChristmasDrop/blob/HEAD/index.js (onWorldResize) | drop_game.vue:135-146 (min(720px, 90vw), fixed 46px track) | partial | S-DROP-RESPONSIVE |
| Luck boost for a held item | owner request 2026-10-07 | plan OWNER REQUEST drop game | none | missing | S-DROP-LUCK |
| Browser source URL with the channel in it | PenguinDrop | https://github.com/Instafluff/PenguinDrop/blob/HEAD/README.md (Instructions) | widget overlay URL (widgets-overlays.md row 12) | have | |
| Built-in debug spawner | SeedlingDrop | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (DEBUG testDrop) | none | not-doing | Reason: the widget editor test runner fires events on demand; no extra switch in the overlay |
| Paid premium themes and a goodies market | PixelPlush | https://www.pixelplush.dev/twitch.html?type=parachute (Premium Add-On) | none | not-doing | Reason: no paid theme market; packs come from the widget gallery, self-hosting stays free |
| Currency payout on landing | ours only; none of the four pay currency | https://github.com/CodingGarden/SeedlingDrop/blob/HEAD/client/app.js (no economy code) | DropGame.cs:92-143 (payout x stake inside the win radius) | have | |

---

<!-- file: benchmarks/moderation-tools.md -->
<!-- merged-from: design/benchmarks/moderation-tools.md | last change 2026-10-10 -->

# Benchmark: moderation tools and user management

Method: product docs fetched 2026-10-10 (one source URL per row). Ours = `ModerationController.cs`, `CommunityController.cs`, the mass-ban services, and `app/.../feature/{community,moderation}/ui`, read this run. Dashboard client gaps counted by script against `server/openapi/v1.json`. Twitch's Shared Ban Info help page returned 404 to a plain fetch; its rows wait for a Chrome DevTools MCP read and say "not checked".

## Products

- Moobot batch ban tool https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users
- Fossabot nukes https://fossabot.com/docs/nukes/usage.md
- TwitchMassBan userscript https://openuserjs.org/scripts/victornpb/TwitchMassBan_-_Easily_ban_hate_raid_accounts
- Twitch viewer card and mod comments https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| Ban one account in many channels at once | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | mass-ban API, no screen | partial | S-MASSBAN-SCREEN |
| Enter targets by username or user id | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | API takes ids; no screen input | partial | S-MASSBAN-SCREEN |
| Paste or import a list of accounts | TwitchMassBan | https://openuserjs.org/scripts/victornpb/TwitchMassBan_-_Easily_ban_hate_raid_accounts | API takes a list; no screen | partial | S-MASSBAN-SCREEN |
| Reason sent with every ban | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | mass-ban request reason | partial | S-MASSBAN-SCREEN |
| Preview before running | TwitchMassBan | https://openuserjs.org/scripts/victornpb/TwitchMassBan_-_Easily_ban_hate_raid_accounts | mass-ban preview API, no screen | partial | S-MASSBAN-SCREEN |
| Per-account result log (succeeded / failed) | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | batches API, no screen | partial | S-MASSBAN-HISTORY |
| Pause and resume a running batch | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | none | missing | S-MASSBAN-HISTORY |
| Offline-only run mode | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | live hold `MassBanChannelPlanner.cs:206` | partial | S-MASSBAN-HOLD-RELEASE |
| Editors may run it for the streamer | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | opt-in per channel, API only | partial | S-MASSBAN-OPTIN-TOGGLES |
| Export or share a ban list | Moobot | https://moo.bot/docs/banning-blocking-and-flagging-large-numbers-of-twitch-users | none | missing | S-MASSBAN-HISTORY |
| Ignore (skip) accounts in a list | TwitchMassBan | https://openuserjs.org/scripts/victornpb/TwitchMassBan_-_Easily_ban_hate_raid_accounts | none | missing | S-MASSBAN-SCREEN |
| Show account age next to each target | TwitchMassBan | https://openuserjs.org/scripts/victornpb/TwitchMassBan_-_Easily_ban_hate_raid_accounts | none on mass-ban | missing | S-MASSBAN-SCREEN |
| Skip a target already banned | TwitchMassBan | https://openuserjs.org/scripts/victornpb/TwitchMassBan_-_Easily_ban_hate_raid_accounts | counted as success, but hold still fires `MassBanExecutor.cs:153` | partial | S-MASSBAN-SKIP-BANNED |
| Nuke by phrase | Fossabot | https://fossabot.com/docs/nukes/usage.md | `ModerationController.cs:1180` | partial | S-MOD-NUKE-SCREEN |
| Nuke by regular expression | Fossabot | https://fossabot.com/docs/nukes/usage.md | nuke API, not checked for regex | partial | S-MOD-NUKE-SCREEN |
| Nuke action choice: delete, timeout, ban | Fossabot | https://fossabot.com/docs/nukes/usage.md | nuke API, not checked | partial | S-MOD-NUKE-SCREEN |
| Scrollback window | Fossabot | https://fossabot.com/docs/nukes/usage.md | not checked | partial | S-MOD-NUKE-SCREEN |
| Radiation: keep acting on new messages for a time | Fossabot | https://fossabot.com/docs/nukes/usage.md | none | missing | S-MOD-NUKE-SCREEN |
| Nuke report on the dashboard | Fossabot | https://fossabot.com/docs/nukes/usage.md | `GET nuke` `ModerationController.cs:1212`, no screen | partial | S-MOD-NUKE-SCREEN |
| Roll back a nuke | Fossabot | https://fossabot.com/docs/nukes/usage.md | `nuke/{batchId}/revert` `ModerationController.cs:1197`, no screen | partial | S-MOD-NUKE-SCREEN |
| Roll back a mass ban | Fossabot | https://fossabot.com/docs/nukes/usage.md | none | missing | S-MASSBAN-HISTORY |
| User card from a click on a name | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | `ViewerProfileScreen.kt` | have | |
| Account age on the user card | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | not checked on profile | partial | S-USER-HUB |
| Channel chat, timeout and ban history per user | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | `history/{userId}` `ModerationController.cs:788` | partial | S-USER-HUB |
| Mod comments on a user, shared by mods | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | notes API `ModerationController.cs:1407-1472` | partial | S-USER-HUB |
| Delete one message without a timeout | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | not checked | partial | S-USER-HUB |
| All mod settings on one page | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | split over Community and Moderation | partial | S-USER-HUB |
| Ban list with search and unban | Twitch | https://blog.twitch.com/en/2019/01/31/new-channel-moderation-tools-are-now-live-in-chat-4188af21dbf9/ | `bans` API, no client | partial | S-MOD-BANLIST |
| Share bans with up to 30 channels, request and accept | Twitch | not checked | opt-in model differs | partial | S-MOD-TOOLS-SPEC |

---

<!-- file: benchmarks/overlay-widgets.md -->
<!-- merged-from: design/benchmarks/overlay-widgets.md | last change 2026-11-17 -->

# Benchmark: default overlay widgets (what makes paid stream overlays sell)

Method: read 2026-11-10. Stoney asked for the top 10 packages of the 5 biggest overlay stores. Eight stores were
tried; five could be read. For each store 10 packages were read from the store's own product pages or its own
API, and the cover images of the top packages were looked at. Our side was measured from the 27 default widgets
in `server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/*.vue` and from a live run of 19 widgets on
dev.nomnomz.bot. The designer's brand was read from aaoa's Figma file `Y3uHgP9au3Gm9piJ68fR0s`.

Ranking limits, stated plainly: only OWN3D (install counter), Streamlabs (`recent_installs` sort) and Kudos
(best-selling sort) expose a popularity order. StreamElements and Elgato show only a featured or default order,
so their "top 10" is the store's own front row, not sales.

## Products

- OWN3D (10 of 10 read, ranked by the install counter on each page) https://www.own3d.pro/store/product/pure
- Streamlabs Library (10 of 10 read, ranked by the store API sort `recent_installs`) https://streamlabs.com/library/search?sort=recent_installs
- StreamElements Elements Gallery (10 of 10 read, Featured and Themes row order) https://widgets.streamelements.com/theme/astrology-package
- Elgato Marketplace scene collections (10 of 10 read, default listing order) https://marketplace.elgato.com/obs/scene-collections
- Kudos (10 of 10 covers and store data read, best-selling order; product pages answered 429) https://kudos.tv/collections/full-packs?sort_by=best-selling

## Coverage ledger

| Store | Packages read | Why not 10 |
| --- | --- | --- |
| OWN3D | 10 of 10 | |
| Streamlabs | 10 of 10 | 1 image seen only as a thumbnail |
| StreamElements | 10 of 10 | 4 of 10 seen by eye, the rest text only |
| Elgato | 10 of 10 | galleries of 3 packages did not render |
| Kudos | 10 of 10 | covers and Shopify data only; product pages 429 |
| Nerd or Die | 0 of 10 | Cloudflare human check; not bypassed |
| Etsy | 0 of 10 | DataDome block; not bypassed |
| Visuals by Impulse | 0 of 10 | store is gone; the domain redirects to Elgato |

## What the best sellers share

- One strong mood per pack. Every piece of a pack is clearly from the same family.
- A complete kit: scenes, camera frame, alerts, chat, labels, transition and sound.
- Two or three colors on a dark base. One accent, used little.
- Recolor without a new pack: hue filters, "+100 colors", dark and light.
- Several alert shapes, including one with no container, so the game stays visible.
- The screen edges are used. The center stays clear.
- Motion and sound are sold together with the look.
- A free pack is the front door of every store.

What looks dated: angular esports chevrons, RGB rainbow, italic gloss caps, and packs that are one template in
fifty colors.

Closest to the NomNomzBot brand: OWN3D Neon Glow and Woodlume, Streamlabs Black on Black and Pride Neon,
StreamElements Astrology and Anime, Elgato Prismatic and Planetar, Kudos Kawaii OS, Data and Cute Cats.

## The brand, as aaoa's Figma shows it

A chunky bubble "NOMZ" wordmark with a smug, smirking mouth. Print texture: halftone dots and an RGB split.
Crimson-pink and an acid yellow-lime on white and near-black `#121212`. Hand-drawn white doodle marks. White pill
buttons. It is loud and cheeky. It is not the Twitch purple `#9146ff` that 25 of 27 default widgets hard-code.

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| One visual identity across every piece | OWN3D, Streamlabs, StreamElements, Elgato, Kudos | https://www.own3d.pro/store/product/pure | Widgets/Theme/overlay-theme.css: 25 of 25 drawing widgets use only its tokens and parts | have | |
| A written brand the pieces follow | Elgato, Kudos | https://marketplace.elgato.com/product/prismatic-4e855675-527c-4142-81f3-c762874d0738 | none; PRODUCT-ALIGNMENT.md has no brand section | missing | S-OVL-BRAND-PAGE |
| A brand typeface on every piece | OWN3D, StreamElements, Kudos | https://kudos.tv/products/cute-cats | Widgets/Theme/font-latin.woff2 (Plus Jakarta Sans), served by OverlayThemeController.cs | have | |
| Tight palette: dark base plus one accent | OWN3D, Streamlabs, Kudos | https://marketplace-api.streamlabs.com/api/v2/themes/1614 | overlay-theme.css: three themes (Sticker, Ink, Print), each one surface plus one accent | have | |
| Mascot or character in the pieces | Kudos, StreamElements | https://kudos.tv/products/kawaii-os | overlay-theme.css: the `.nnz-face` part; alerts.vue, redemption_alert.vue, lucky_feather.vue show it | have | |
| Recolor the whole set with one setting | OWN3D, Elgato | https://www.own3d.pro/store/product/chroma | FirstPartyWidgetCatalogue.cs: `overlayTheme` and `accentColor` are per widget; no channel-wide switch | partial | S-OVL-RECOLOR |
| Dark and light version | Elgato | https://marketplace.elgato.com/product/planetar-69ed8d56-0593-405b-9a10-bb2edc2fb02b | overlay-theme.css: Sticker and Print are light, Ink is dark | have | |
| Alert in several shapes | StreamElements | https://widgets.streamelements.com/theme/anime-supertheme | alerts.vue: one shape | missing | S-OVL-ALERT-SHAPES |
| Alert with no container | StreamElements | https://widgets.streamelements.com/theme/astrology-package | alerts.vue: always a card | missing | S-OVL-ALERT-SHAPES |
| Alert sound shipped with the look | OWN3D, Elgato | https://marketplace.elgato.com/product/planetar-69ed8d56-0593-405b-9a10-bb2edc2fb02b | alerts.vue: plays no sound | missing | S-OVL-SOUND |
| Enter and exit motion on every piece | OWN3D, Streamlabs, Elgato, Kudos | https://www.own3d.pro/store/product/neon-glow-animated-stream-overlay | Assets/*.vue: 5 of 27 define a keyframe animation | partial | S-OVL-MOTION |
| Respects reduced motion | none of the five stores | https://www.own3d.pro/store/product/pure | Assets/*.vue: 1 of 27 | partial | S-OVL-MOTION |
| Starting, Be Right Back and Ending screens | OWN3D, Streamlabs, StreamElements, Elgato | https://widgets.streamelements.com/theme/anime-supertheme | countdown_timer.vue and stage.vue only; no screen set | missing | S-OVL-SCENES |
| Camera frame | OWN3D, Streamlabs, StreamElements, Elgato, Kudos | https://marketplace.elgato.com/product/planetar-69ed8d56-0593-405b-9a10-bb2edc2fb02b | none | missing | S-OVL-CAM-FRAME |
| Themed chat box | Streamlabs, StreamElements, Kudos | https://widgets.streamelements.com/theme/anime-supertheme | chat_box.vue | have | |
| Labels: latest follower, top cheerer | OWN3D, Streamlabs, StreamElements, Elgato | https://www.own3d.pro/store/product/pure | labels.vue, recent_followers.vue, top_cheerers.vue | have | |
| Goal bar and event list | OWN3D, Streamlabs | https://marketplace-api.streamlabs.com/api/v2/themes/1614 | goal_bar.vue, event_ticker.vue | have | |
| Readable over a bright and a dark game | StreamElements, Elgato | https://widgets.streamelements.com/theme/astrology-package | not tested; Raid Recap shows a white scrollbar, Stage text is clipped | missing | S-OVL-BACKDROP-TEST |
| Edges used, center clear | OWN3D, Streamlabs, Elgato | https://www.own3d.pro/store/product/avoid | Assets/*.vue: 2 of 27 have a position setting | partial | S-OVL-MIGRATE |
| Works on Twitch, YouTube and Kick | OWN3D, Streamlabs, StreamElements | https://www.own3d.pro/store/product/pure | chat_box.vue shows platform; alerts are Twitch-shaped | partial | S-OVL-MIGRATE |
| Text in the viewer's language | OWN3D | https://www.own3d.pro/store/product/pure | Assets/*.vue: 0 of 27 use translations | missing | S-OVL-I18N |
| A voice: the pack talks in character | Kudos | https://kudos.tv/products/kawaii-os | none; default texts are plain system lines | missing | S-OVL-VOICE |
| One-click install of the whole set | OWN3D, Streamlabs | https://streamlabs.com/library/search?sort=recent_installs | FirstPartyWidgetBundles.cs, FirstPartyWidgetCatalogueSeeder.cs | have | |
| Preview of the whole set before use | Streamlabs, Elgato | https://marketplace.elgato.com/obs/scene-collections | dashboard widget page: test event per widget only | partial | S-OVL-GALLERY |
| Free to use | OWN3D, StreamElements | https://widgets.streamelements.com/theme/astrology-package | every default widget is free | have | |
| Edit the piece yourself | StreamElements, Streamlabs | https://widgets.streamelements.com/theme/anime-supertheme | dashboard widget code editor (dashboard/src/api/widgetCode.ts) | have | |
| An update never overwrites a customized piece | Elgato | https://marketplace.elgato.com/product/planetar-69ed8d56-0593-405b-9a10-bb2edc2fb02b | InstalledWidgetSourceUpgradeWorker.cs | have | |
| A check that keeps new pieces on the brand | none of the five stores | https://www.own3d.pro/store/product/pure | scripts/check-overlay-theme.py, run by .githooks/pre-commit | have | |
| Stinger transition between scenes | Elgato, Kudos | https://kudos.tv/products/cute-cats | none | not-doing | Reason: a stinger is a video file that OBS plays; it is not a browser widget and we ship no video assets |
| Twitch profile panels | OWN3D, Streamlabs, Kudos | https://kudos.tv/collections/full-packs?sort_by=best-selling | none | not-doing | Reason: panels are static images for the Twitch profile page, outside the bot |
| Many themed packs to pick from | OWN3D, Streamlabs, StreamElements, Elgato, Kudos | https://streamlabs.com/library/search?sort=recent_installs | none | not-doing | Reason: one NomNomzBot look done well comes first; more looks follow the recolor slice |

---

<!-- file: benchmarks/page-layouts.md -->
<!-- merged-from: design/benchmarks/page-layouts.md | last change 2026-10-12 -->

# Benchmark: page layouts (frame, scrolling, tabs, panes)

Method: every row comes from page text read on 2026-10-12 in a real browser (Chrome DevTools MCP, page text of the rendered page), and every row keeps the URL that was opened. Plain WebFetch returned an error page for Twitch help and 404 for two guessed URLs, so those sources were read in the browser. Where a page states no scroll behaviour, the row says what the page states and nothing more. Vercel and Discord pages are help articles; their rows state only the navigation facts the article text gives. Ours says what the 2026-10-12 layout mockups (.scratch/layout-mockups) do with each row; Status "missing" means the app does not have it and no mockup shows it. Goal behind the research: 4 or 5 page layouts for the 57 dashboard pages, a full-height frame where panels scroll and the page never scrolls, and at most one tab row per page.

## Products

- Material Design 3 canonical layouts (list-detail, supporting pane, feed) https://m3.material.io/foundations/layout/canonical-examples/list-detail
- Twitch Stream Manager https://help.twitch.tv/s/article/stream-manager?language=en_US
- Twitch Mod View https://help.twitch.tv/s/article/mod-view?language=en_US
- Linear https://linear.app/docs/display-options
- Vercel dashboard https://vercel.com/docs/projects/managing-projects
- GitHub (repository settings and list pages) https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/enabling-features-for-your-repository/managing-github-actions-settings-for-a-repository
- shadcn/ui blocks and sidebar https://ui.shadcn.com/docs/components/base/sidebar
- Apple Human Interface Guidelines (split views, tab views) https://developer.apple.com/design/human-interface-guidelines/split-views
- Discord settings https://support.discord.com/hc/en-us/articles/214836687-Discord-Roles-and-Permissions
- StreamElements dashboard https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
|---|---|---|---|---|---|
| Two-pane list-detail: a list area and a detail area, for parent-child data such as settings + category detail, inbox + selected email | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/list-detail | Mockup B (Commands) | missing | S-LAYOUT-MOCKUPS |
| Pane count follows width: compact 0-599 dp is 1 pane, medium 600-839 is 1 (recommended) or 2, expanded 840+ is 2 | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/list-detail | Not in the mockups: phone layout follows the pick | missing | S-LAYOUT-MOCKUPS |
| In one-pane list-detail the back button shows in the detail view only; in two-pane the selected state shows in the list only | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/list-detail | Not in the mockups: phone layout follows the pick | missing | S-LAYOUT-MOCKUPS |
| Empty detail pane: with no item selected, the two-pane layout shows placeholder content in the detail pane; the one-pane layout shows the list | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/list-detail | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Detail views keep their scroll position when the user moves to another item | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/list-detail | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Supporting pane: primary area takes most of the space, secondary area holds content that matters only in relation to the primary one; parent-child data uses list-detail instead | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/supporting-pane | Mockup C (Chat): the chatter rail | missing | S-LAYOUT-MOCKUPS |
| Supporting pane is fixed 360 dp, leading or trailing, at expanded width; below the focus pane (flexible width) at compact and medium, or as a bottom sheet at compact | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/supporting-pane | Mockup C: rail is 360 px; narrow screens not designed | missing | S-LAYOUT-MOCKUPS |
| Feed layout: a grid of cards that goes from one column (compact, full-width stacked cards) to more columns as width grows; items reflow when space changes | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/feed | Mockup A (Home): fixed 12-column board | missing | S-LAYOUT-MOCKUPS |
| Feed cards may have different sizes (small and large) to group content; order follows position | Material Design 3 | https://m3.material.io/foundations/layout/canonical-examples/feed | Mockup A: tiles of different sizes | missing | S-LAYOUT-MOCKUPS |
| Customizable control panel: add, remove, resize and reposition panels and stats; up to 5 saved layouts per streamer | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | Not in the mockups: tiles are fixed | missing | S-LAYOUT-MOCKUPS |
| Layout edit mode: a + handle on the right edge opens an "Edit layout" menu; drag panels in, X or a trash target removes them, Reset to Default restores the preset, Save in the top left | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Panel header with a three-dot menu in the top right of each panel (filter, pop-out mode); drag the top of a panel to move it | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| One panel type can repeat with its own filter: up to 4 Activity Feed panels, each filtered (for example only subs, only follows) | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Quick Actions panel: icons resize with the panel; has a search bar, category browse and a "new" section | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Queue panels (AutoMod queue, Rewards request queue, Unban requests) as separate panels with a sort drop-down or three-dot menu | Twitch Stream Manager | https://help.twitch.tv/s/article/stream-manager?language=en_US | index.html: queues map to layout B or C | missing | S-LAYOUT-MOCKUPS |
| Mod View has 4 regions: a central grid for high-priority tasks, a left side dock for stats and less-used tasks, a right panel for viewer details and quick actions, and a top bar for insights, stats and layout state | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Mockup C: feed plus a right rail; no left dock | missing | S-LAYOUT-MOCKUPS |
| Drag a widget by its top; a purple outline previews the drop slot; drag the gap between widgets to resize them | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Add/Remove Widgets mode: unused widgets wait in a right-hand panel and are dragged back into the grid or the dock; Save ends the mode | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Layout state switch in the top bar: the Shield Mode layout swaps the grid to a preset; widgets not in it stay reachable in the left dock | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Mockup C: Shield mode switch in the header; the layout stays the same | missing | S-LAYOUT-MOCKUPS |
| Detail pane on the far right: clicking a username in chat opens that user's summary (sub tier, account age, messages, mod actions, mod comments); a Close icon returns to the user list | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Mockup C: the rail shows the picked chatter; other channels are S-MOD-CROSS-CHANNEL-HISTORY | missing | S-LAYOUT-MOCKUPS |
| Narrow screens: the mobile Mod View is a separate widget list; the user can reorder widgets or hide them from the dock | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Not in the mockups: phone layout follows the pick | missing | S-LAYOUT-MOCKUPS |
| Personal layout is stored in the browser, not the account; it follows the browser across all channels the user moderates | Twitch Mod View | https://help.twitch.tv/s/article/mod-view?language=en_US | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| One "Display options" button in the top right of a view (shortcut Shift+V) holds layout, grouping, ordering and visible properties; saved personally or as the workspace default | Linear | https://linear.app/docs/display-options | Mockups B and C: view tools sit on the right of the bar row | missing | S-LAYOUT-MOCKUPS |
| Same data, two layouts: list or board toggle (Cmd/Ctrl+B); project views also offer timeline | Linear | https://linear.app/docs/display-options | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Group header stays sticky while the list scrolls; sub-groups appear as swim-lane rows in board view | Linear | https://linear.app/docs/display-options | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Peek preview: Space opens a quick detail preview of the focused list row (hold Space to show it only while held); Up/Down move through rows; Esc closes | Linear | https://linear.app/docs/peek | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Team switcher plus a left sidebar; Settings is an entry in that sidebar and holds sections such as Spend Management | Vercel | https://vercel.com/docs/projects/managing-projects | All mockups: one fixed sidebar; Settings is a sidebar entry | missing | S-LAYOUT-MOCKUPS |
| Page-level create action as one "Add New..." drop-down button (project, and other kinds) instead of many buttons | Vercel | https://vercel.com/docs/projects/managing-projects | Mockup B: one New command button | missing | S-LAYOUT-MOCKUPS |
| Repository page has one tab row (Issues, Pull requests, ..., Settings); if the Settings tab does not fit, it moves into an overflow drop-down | GitHub | https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/enabling-features-for-your-repository/managing-github-actions-settings-for-a-repository | All mockups: one tab row at most; no overflow menu | missing | S-LAYOUT-MOCKUPS |
| Repository settings use a left sidebar section nav ("Actions" then "General"); the page body holds titled groups such as "Actions permissions" | GitHub | https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/enabling-features-for-your-repository/managing-github-actions-settings-for-a-repository | Mockup D: section list on the left | missing | S-LAYOUT-MOCKUPS |
| List page: filter drop-downs (Filters, Assignee, labels) sit above the list; a search box with qualifiers, AND/OR and up to 5 nested parentheses; a "clear current search query" control | GitHub | https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/filtering-and-searching-issues-and-pull-requests | index.html: a second tab row becomes a select in the bar row | missing | S-LAYOUT-MOCKUPS |
| Inline edit of a small side block: a pencil to the right of "About" opens an edit form for topics, saved with "Save changes" | GitHub | https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/classifying-your-repository-with-topics | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Sidebar parts: header sticky at top, footer sticky at bottom, content region scrolls between them | shadcn/ui sidebar | https://ui.shadcn.com/docs/components/base/sidebar | All mockups: sidebar header and footer fixed, the nav scrolls | missing | S-LAYOUT-MOCKUPS |
| Sidebar variants "sidebar", "floating", "inset"; collapse modes "offcanvas", "icon", "none"; inset variant wraps main content in SidebarInset | shadcn/ui sidebar | https://ui.shadcn.com/docs/components/base/sidebar | All mockups: one plain sidebar, no collapse | missing | S-LAYOUT-MOCKUPS |
| Default widths 16rem (18rem on mobile); Cmd/Ctrl+B toggles; on mobile the sidebar has its own open state (openMobile, isMobile) | shadcn/ui sidebar | https://ui.shadcn.com/docs/components/base/sidebar | All mockups: 248 px sidebar | missing | S-LAYOUT-MOCKUPS |
| Sidebar block catalogue includes: a sidebar with a sticky site header (sidebar-16), left and right sidebars (sidebar-15), a sidebar on the right (sidebar-14), an inset sidebar with secondary navigation (sidebar-08), a sidebar in a dialog (sidebar-13) | shadcn/ui blocks | https://ui.shadcn.com/blocks/sidebar | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Dashboard block: inset sidebar, section cards, an interactive area chart and a data table in the main area | shadcn/ui blocks | https://ui.shadcn.com/blocks | Mockup A (Home) | missing | S-LAYOUT-MOCKUPS |
| Split view: several adjacent panes, selecting an item in the primary pane shows its content in the secondary pane, optional tertiary pane; the sidebar-as-leading-pane is the common case | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/split-views | Mockups B and E | missing | S-LAYOUT-MOCKUPS |
| Highlight the current selection in every pane that leads to the detail view so the user stays oriented | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/split-views | Mockups B, C and E: the picked row or step is highlighted | missing | S-LAYOUT-MOCKUPS |
| Panes get sane minimum and maximum sizes so the divider stays visible; thin one-point divider preferred; panes can be hidden, with more than one way to bring them back (toolbar button, menu command, shortcut) | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/split-views | Not in the mockups: pane widths are fixed | missing | S-LAYOUT-MOCKUPS |
| Editor-style canvas with side panes: the HIG example is Keynote, with a slide navigator, presenter notes and an inspector pane around the main slide canvas | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/split-views | Mockup E (Roast pipeline) | missing | S-LAYOUT-MOCKUPS |
| Narrow screens: prefer split views in a regular width, not compact (iPhone portrait); resizable iPad windows need a logical way to move between panes at narrow and intermediate widths | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/split-views | Not in the mockups: phone layout follows the pick | missing | S-LAYOUT-MOCKUPS |
| Tab view: mutually exclusive panes in the same area, tab control on the top edge; controls in one pane affect only that pane | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/tab-views | All mockups: the one tab row switches the whole body | missing | S-LAYOUT-MOCKUPS |
| Tab limit: avoid more than six tabs; with more, use a pop-up button menu; avoid a pop-up for six or fewer because it costs two clicks; labels are nouns | Apple HIG | https://developer.apple.com/design/human-interface-guidelines/tab-views | index.html: the 23 Admin tabs become one section list | missing | S-LAYOUT-MOCKUPS |
| Settings reached from the server name at the top left, then a Server Settings view with a Roles tab; selecting a role opens "Edit Role" with its own Permissions tab (a tab row inside a detail) | Discord | https://support.discord.com/hc/en-us/articles/214836687-Discord-Roles-and-Permissions | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Settings list with drag order: roles are ordered by dragging up or down in the roles list; position sets precedence | Discord | https://support.discord.com/hc/en-us/articles/214836687-Discord-Roles-and-Permissions | Not in the mockups | missing | S-LAYOUT-MOCKUPS |
| Server Settings holds a long section list, including Roles and Boost Perks; the Custom Invite Link block sits inside Boost Perks and the user scrolls down to it | Discord | https://support.discord.com/hc/en-us/articles/115001542132-Custom-Invite-Link | Mockup D | missing | S-LAYOUT-MOCKUPS |
| Dashboard home: a top bar picks the time period, event boxes and a graph sit below, then the Activity Feed (filter events, replay alerts, mark as read) | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview | Mockup A | missing | S-LAYOUT-MOCKUPS |
| Right-side status block on the home page: bot present or not, Part and Mute/Unmute buttons, quick settings for stream title and game category | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview | Not checked | missing | S-LAYOUT-MOCKUPS |
| Global top bar on every page: profile picture with an online ring, account switcher arrow, profile menu with language, dark/light mode and links to other tools | StreamElements | https://support.streamelements.com/hc/en-us/articles/10474723554962-StreamElements-Dashboard-Overview | Not in the mockups: the profile sits in the sidebar | missing | S-LAYOUT-MOCKUPS |

## Notes for the layout design (facts only)

- Not checked in any source: which element scrolls (page or panel) on Linear, Vercel, GitHub, Discord and StreamElements. The pages read describe regions, not scroll containers. Only the shadcn sidebar page states a scroll region (SidebarContent scrolls between a sticky header and footer). Check live apps before the layout mockups claim a pattern for scroll behaviour.
- Not checked: Streamlabs. StreamElements was used for the bot-dashboard row set.
- Vercel and Discord rows are thin on layout: their help articles describe navigation, not page frames.

---

<!-- file: benchmarks/pipeline-editor.md -->
<!-- merged-from: design/benchmarks/pipeline-editor.md | last change 2026-10-07 -->

# Benchmark: pipeline editor

Date 2026-10-07. Sources were fetched or searched this run; Firebot, Mix It Up and Node-RED rows were re-checked in a real browser (Chrome DevTools MCP) the same day, and the old Mix It Up wiki URL now resolves to mixitup.bot/docs. "Ours" paths are under app/composeApp/src/commonMain/kotlin/bot/nomnomz/dashboard/feature/pipelines/ (short names: Screen = ui/PipelinesScreen.kt, Controller = state/PipelinesController.kt). A "missing" row means a grep of the pipelines folder found nothing (grep for duplicate, undo, import/export, search, pin, copy/paste). Streamer.bot, Firebot, Zapier, n8n, Make and Mix It Up facts come from the pages linked below; no source means the feature is left out.

## Products

- Streamer.bot https://docs.streamer.bot/guide/core/actions
- Firebot https://docs.firebot.app/v5/core/effects
- Mix It Up https://mixitup.bot/docs/reference/special-identifiers
- Zapier https://help.zapier.com/hc/en-us/articles/18811411817741-Test-Zap-steps
- Make.com https://help.make.com/
- n8n https://docs.n8n.io/data/data-pinning/
- Node-RED https://nodered.org/docs/user-guide/editor/
- Apple Shortcuts https://support.apple.com/guide/shortcuts/welcome/ios
- IFTTT https://help.ifttt.com/hc/en-us/articles/37696590075547-How-do-I-check-my-Applet-activity-and-troubleshoot-issues

## Features

| Feature | Seen in | Source | Ours | Status | Slice |
|---|---|---|---|---|---|
| Building: add a step from a categorized list of actions | Streamer.bot, Firebot | https://docs.streamer.bot/guide/core/actions | Screen:2466 (backend palette grouped by category) | have | - |
| Building: reorder steps with up/down | Streamer.bot | https://docs.streamer.bot/guide/core/actions | Screen:1266, Controller:384 | have | - |
| Building: drag and drop to reorder or move a step into a group | Streamer.bot | https://docs.streamer.bot/guide/core/actions | Screen:1266 (buttons only, no drag) | partial | S-PIPE-UNDO-DUPLICATE |
| Building: if / else conditional blocks | Firebot | https://docs.firebot.app/v5/guides/conditional-effects | Screen:1331 (IfBlockCard) | have | - |
| Building: random branch with weights | Streamer.bot | https://docs.streamer.bot/guide/core/actions | Screen:1861 (RandomBranchBlockCard) | have | - |
| Building: try / error-catch block | Make.com | https://help.make.com/error-handling | Screen:1418 (TryBlockCard) | have | - |
| Building: run another pipeline as a reusable step | Zapier, Node-RED, Firebot | https://help.zapier.com/hc/en-us/articles/8496308527629-Create-reusable-Zap-steps-with-the-Sub-Zap-app | Screen:3026 (RunPipelineArgumentsField); run_pipeline in .claude/docs/reference/pipeline-engine.md | have | - |
| Building: script step for custom logic | IFTTT, Mix It Up | https://help.ifttt.com/hc/en-us/articles/4406412223771-How-to-add-filter-code | Screen:2929 (CodeScriptStepField) | have | - |
| Building: several triggers on one action, shown in the editor | Streamer.bot | https://docs.streamer.bot/guide/core/triggers | PipelineTestRunDialog.kt:74 (pipelines bind from commands, events, timers; no trigger panel in the editor) | partial | S-PIPE-TRIGGER-PANEL |
| Building: switch a single step off to find a fault | Streamer.bot | https://docs.streamer.bot/guide/core/actions | not found | missing | S-PIPE-STEP-TOGGLE |
| Building: copy and paste steps | Streamer.bot | https://docs.streamer.bot/guide/core/actions | not found | missing | S-PIPE-UNDO-DUPLICATE |
| Building: action queues, pause and resume | Streamer.bot, Firebot | https://docs.streamer.bot/guide/core/actions | not found | missing | S-PIPE-QUEUES |
| Building: search for a step or pipeline | Node-RED | https://nodered.org/docs/user-guide/editor/ | not found (only the history filter) | missing | S-PIPE-FOLDERS |
| Explaining: help panel for each block (what it does) | Node-RED | https://nodered.org/docs/user-guide/editor/ | Screen:3431 (help text per field only) | partial | S-PIPE-BLOCK-HELP |
| Explaining: plain one-line description of a condition | Firebot | not checked (the Firebot conditional-effects page shows TYPE, COMPARATOR and EXPECTED VALUE pickers; no sentence summary read) | ui/ConditionExplainers.kt:38 | partial | S-PIPE-SENTENCE-SUMMARY |
| Explaining: whole pipeline read as one sentence (If this, then that) | IFTTT | https://help.ifttt.com/hc/en-us/articles/4411016949403-Glossary | not found (only per-step ParamSummary, Screen:2379) | missing | S-PIPE-SENTENCE-SUMMARY |
| Explaining: show the order things run in | IFTTT | https://ifttt.com/docs/applets | not found | missing | S-PIPE-SENTENCE-SUMMARY |
| Explaining: ready-made starting examples (gallery or presets) | Apple Shortcuts | https://support.apple.com/guide/shortcuts/welcome/ios | ui/PipelineRecipePicker.kt:47 (4 recipes in state/PipelineRecipes.kt) | partial | S-PIPE-RECIPES-MORE |
| Explaining: sample value beside each variable | Zapier | https://help.zapier.com/hc/en-us/articles/8496343026701-Send-data-between-steps-by-mapping-fields | state/PipelineVariableCatalogue.kt:29 (VariableOption.sample) | have | - |
| Explaining: reference list of all variables | Mix It Up | https://mixitup.bot/docs/reference/special-identifiers | Screen:55 (TemplateHelpersLink) | partial | S-PIPE-BLOCK-HELP |
| Data: pick a variable from earlier steps into a field | Zapier | https://help.zapier.com/hc/en-us/articles/8496343026701-Send-data-between-steps-by-mapping-fields | Screen:2808 (TemplateVariableField), state/PipelineVariableCatalogue.kt:35 | have | - |
| Data: argument stack of all values at a step | Streamer.bot | https://docs.streamer.bot/guide/variables | state/PipelineVariableCatalogue.kt:35 (declaredVariablesBefore) | partial | S-PIPE-STEP-IO |
| Data: built-in variables for the event (user, args) | Mix It Up | https://mixitup.bot/docs/reference/special-identifiers | Screen:2795 (template helpers) | have | - |
| Data: text functions on a variable (lower, upper, length) | Mix It Up | https://mixitup.bot/docs/actions/special-identifier-action | Screen:2795 (helpers list; which functions: not checked) | partial | S-PIPE-BLOCK-HELP |
| Data: user-made variables and counters | Streamer.bot, Firebot | https://docs.streamer.bot/guide/variables | .claude/docs/reference/pipeline-engine.md (set_variable, counters) | have | - |
| Data: map fields from the real output of a tested step | Zapier, Make.com | https://help.zapier.com/hc/en-us/articles/8496343026701-Send-data-between-steps-by-mapping-fields | not found (sample is the declared default only) | missing | S-PIPE-STEP-IO |
| Testing: run the whole pipeline with sample values | Streamer.bot | https://docs.streamer.bot/guide/core/triggers | ui/PipelineTestRunDialog.kt:92 | have | - |
| Testing: test one step alone | n8n, Make.com, Zapier | https://docs.n8n.io/workflows/executions/manual-partial-and-production-executions/ | not found | missing | S-PIPE-TEST-STEP |
| Testing: pin sample data so later runs reuse it | n8n | https://docs.n8n.io/data/data-pinning/ | not found | missing | S-PIPE-TEST-CASES |
| Testing: edit the sample data and save named test cases | n8n | https://community.n8n.io/t/pin-to-the-node-input-data-with-the-ability-to-manually-edit-the-input-data/128226 | PipelineTestRunDialog.kt:66 (key=value lines, nothing saved) | partial | S-PIPE-TEST-CASES |
| Testing: send a simulated real event | Streamer.bot | https://docs.streamer.bot/guide/core/triggers | not found | missing | S-PIPE-SIMULATE-EVENT |
| Testing: per-step data in and data out | Zapier | https://help.zapier.com/hc/en-us/articles/18811411817741-Test-Zap-steps | ui/PipelineTraceList.kt:44 (trace; values in and out: not checked) | partial | S-PIPE-STEP-IO |
| Testing: run history with a failures filter | IFTTT, Streamer.bot, Make.com | https://help.ifttt.com/hc/en-us/articles/37696590075547-How-do-I-check-my-Applet-activity-and-troubleshoot-issues | ui/PipelineHistoryScreen.kt:154 | have | - |
| Testing: inspect variables of a past run | Streamer.bot | https://docs.streamer.bot/faq/view-variables | ui/PipelineHistoryScreen.kt:77 (step logs; variable values: not checked) | partial | S-PIPE-STEP-IO |
| Testing: re-run a past execution with its data | n8n | https://docs.n8n.io/workflows/executions/debug/ | not found | missing | S-PIPE-RERUN |
| Errors: failing step and its error called out in the log | IFTTT | https://help.ifttt.com/hc/en-us/articles/37696590075547-How-do-I-check-my-Applet-activity-and-troubleshoot-issues | ui/PipelineHistoryScreen.kt:77 | have | - |
| Errors: per-step error route (retry, ignore, fallback) | Make.com | https://help.make.com/error-handling | Screen:1418 (try block only, no per-step route) | partial | S-PIPE-ERROR-ROUTE |
| Errors: clear message while editing that says how to fix it | IFTTT | https://help.ifttt.com/hc/en-us/articles/43254066003099-How-to-troubleshoot-errors-when-editing-an-Applet | Screen:3600 (blockComplete gate; message text: not checked) | partial | S-PIPE-EDIT-ERRORS |
| Organising: turn a whole pipeline on or off | Streamer.bot | https://docs.streamer.bot/guide/core/actions | Controller:211 (togglePipeline), Screen:653 | have | - |
| Organising: duplicate a pipeline | Streamer.bot, Apple Shortcuts | https://support.apple.com/guide/shortcuts/welcome/ios | not found | missing | S-PIPE-UNDO-DUPLICATE |
| Organising: undo and redo | n8n | https://docs.n8n.io/build/keyboard-shortcuts | not found | missing | S-PIPE-UNDO-DUPLICATE |
| Organising: folders or groups | Apple Shortcuts, Streamer.bot, Node-RED | https://support.apple.com/guide/shortcuts/welcome/ios | not found | missing | S-PIPE-FOLDERS |
| Organising: start a new pipeline from a template | Apple Shortcuts | https://support.apple.com/guide/shortcuts/welcome/ios | ui/PipelineRecipePicker.kt:47, Controller:186 | have | - |
| Sharing: export and import a pipeline | Streamer.bot, Node-RED | https://docs.streamer.bot/guide/core/actions | not found | missing | S-PIPE-EXPORT |
| Sharing: community gallery of shared pipelines | Streamer.bot, Apple Shortcuts | https://docs.streamer.bot/guide/core/actions | not found | missing | S-PIPE-EXPORT |
| Testing: simulate any event type with placeholder data you fill in, then run the effects | Firebot | https://docs.firebot.app/v5/core/events (Simulate Event button in the toolbar) | not found | missing | S-PIPE-SIMULATE-EVENT |
| Testing: Play button on every command in the list | Mix It Up | https://mixitup.bot/docs/commands (all commands can be tested with the Play button next to them) | PipelinesScreen.kt:831 (test button inside the open editor only, not on list rows) | partial | S-PIPE-PLAY-BUTTON |
| Testing: button on the trigger runs the flow by hand | Node-RED | https://nodered.org/docs/user-guide/nodes (Inject node, click the node button) | PipelinesScreen.kt:831 (dry-run only, not a real run) | partial | S-PIPE-PLAY-BUTTON |
| Testing: debug panel with filter by step, pause, clear | Node-RED | https://nodered.org/docs/user-guide/editor/sidebar/debug (select particular Debug nodes from a list) | PipelineTraceList.kt:44 (trace list, no filter, pause or clear) | partial | S-PIPE-DEBUG-PANEL |
| Building: reusable variable expressions with arguments (macros) | Firebot | https://docs.firebot.app/v5/core/variables (Macros are reusable variable expressions) | not found | missing | S-PIPE-MACROS |
| Building: queue modes (sequential, custom) with priority items that jump the queue | Firebot | https://docs.firebot.app/v5/core/effect-queues (priority lists are inserted ahead of non-priority items) | not found | missing | S-PIPE-QUEUES |
| Building: runs of one type go one at a time, with per-group cooldown scopes | Mix It Up | https://mixitup.bot/docs/commands (by default, commands of the same type are locked together) | not found | missing | S-PIPE-RUN-LOCKS |
| Sharing: export chosen pipelines, events, queues and counters as one file with name, description and version | Firebot | https://docs.firebot.app/v5/core/setups (Setups are exportable setup files that can include selected components) | not found | missing | S-PIPE-SETUPS |
| Sharing: download and upload pipelines made by others | Mix It Up | https://mixitup.bot/docs/commands (Community Commands download and upload) | not found | missing | S-PIPE-EXPORT |
| Sharing: run from voice, widget or watch | Apple Shortcuts | https://support.apple.com/guide/shortcuts/welcome/ios | not applicable | not-doing | The bot runs on the server for chat events, so no device surface applies. |
| Sharing: cloud sync of personal shortcuts across devices | Apple Shortcuts | https://support.apple.com/guide/shortcuts/welcome/ios | not applicable | not-doing | Pipelines already live on the server per channel, so sync has no meaning. |

## Ranking

1. S-PIPE-TEST-STEP: a streamer who cannot code needs to try one step and see it work before trusting the whole chain (n8n, Make, Zapier, Firebot all have it).
2. S-PIPE-SENTENCE-SUMMARY: reading the pipeline as "When X happens, do Y" explains it without reading blocks (IFTTT model).
3. S-PIPE-BLOCK-HELP: a help panel with a plain example per block answers "what does this do" at the moment of doubt (Node-RED).
4. S-PIPE-RECIPES-MORE: starting from a working example beats a blank page; only 4 recipes exist now (Apple gallery, Firebot presets).
5. S-PIPE-TEST-CASES: saved named sample events (in the code editor, not a textarea) make testing repeatable without typing key=value lines (n8n pinned data).
6. S-PIPE-SIMULATE-EVENT: one click that fakes a real follow or raid shows the true result with real fields (Streamer.bot Test Trigger).
7. S-PIPE-STEP-IO: showing data in and data out per step tells the streamer which step went wrong and why (Zapier).
8. S-PIPE-UNDO-DUPLICATE: copying a working pipeline is how non-coders make variants safely (Streamer.bot, Shortcuts).
9. S-PIPE-UNDO-DUPLICATE: a mistake that can be undone removes the fear of trying things (n8n).
10. S-PIPE-STEP-TOGGLE: switching one step off finds a fault without deleting work (Streamer.bot).

---

<!-- file: benchmarks/song-request-playback.md -->
<!-- merged-from: design/benchmarks/song-request-playback.md | last change 2026-10-19 -->

# Benchmark: song-request playback (what keeps the music going when the request queue is empty)

Method: read 2026-10-19. The pages below were opened as raw HTML and stripped to text (curl, then a text stripper), then read line by line: StreamElements, Nightbot (song requests page, `!songs` page, FAQ) and Moobot. The Streamlabs help-center page refused a plain fetch (HTTP 403), so it was opened in a real browser (Chrome DevTools MCP: new_page, navigate_page, take_snapshot); it redirected to the Streamlabs content-hub copy of the same article, and the Media Share setup guide was opened the same way, in one reused page that was closed afterward. No row is taken from a search snippet or a page summary. Ours = `server/src/NomNomzBot.Infrastructure/Music/Playback/PlaybackDirector.*.cs`, `FairQueue.cs`, `MusicService.cs`, `MusicConfigDtos.cs`, `YouTubePlaybackEngine.cs`, `Content/Widgets/Assets/music_player.vue` and the specs `spec/music-sr.md` and `spec/music-playback-determinism.md`, read with Grep this run. A product page that does not mention a feature is written "not described on the page read"; that is not proof the product lacks it.

The owner question (Stoney, 2026-10-19, verbatim): "I don't know what stream elements does for youtube but I believe they do have something for keeping youtube playing".

Answer from the sources: StreamElements has a "Backup playlist: a YouTube playlist that plays whenever the request queue is empty". Nightbot and Moobot have the same idea with a saved personal list. 3 of 4 products document a fallback playlist (N of M = 3 of 4). Streamlabs Media Share describes none on the two pages read.

Added later the same day, two things:

1. bamo16, a streamer who runs his own bot, answered Stoney's chat question "what to do when youtube songs are empty in the queue? what do you normally play?". The answer is recorded verbatim in `.claude/docs/design/dashboard-owner-words.md` (the 2026-10-19 entry that starts "Stoney asked bamo16 in chat"), and the bamo16 rows below quote that file. It is one streamer's account in chat, not a product page. With it, 4 of 5 sources describe a fallback pool (N of M = 4 of 5); Streamlabs is the one that does not.
2. The question "can the YouTube IFrame Player API play a YouTube Mix and move on to the next video by itself" was run in a real browser (section "YouTube Mix embed proof"). Result: the embed refuses a Mix list with error 150 and never plays it. The Mix rows below point at that section.

## Products

- StreamElements Media Request (song request module) https://docs.streamelements.com/chatbot/modules/songrequest
- Nightbot Song Requests https://docs.nightbot.tv/control-panel/song-requests (also https://docs.nightbot.tv/commands/songs and https://docs.nightbot.tv/faq)
- Moobot song requests https://moo.bot/docs/song-requests-music-through-twitch-bot
- Streamlabs Media Share + Cloudbot song requests https://streamlabs.com/content-hub/post/how-to-use-song-requests-in-cloudbot and https://streamlabs.com/content-hub/post/how-to-set-up-media-sharing-in-streamlabs
- bamo16 (streamer, own bot; a first-person account, no product page) chat answer of 2026-10-19, recorded verbatim in `.claude/docs/design/dashboard-owner-words.md` (grep "bamo16") of the repo https://github.com/NoMercyLabs/nomnomzbot (the file is committed locally and not pushed, so that URL may not show it yet)

## Features

Short names in the Source column: SE = the StreamElements URL, NB = the Nightbot song requests URL, NBS = the Nightbot `!songs` URL, NBF = the Nightbot FAQ URL, MB = the Moobot URL, SL1 = the Streamlabs song request article, SL2 = the Streamlabs Media Share setup guide (full URLs in Products), BM = bamo16's chat answer in `.claude/docs/design/dashboard-owner-words.md`, PP = the YouTube player parameters doc https://developers.google.com/youtube/player_parameters, PI = the YouTube Data API doc https://developers.google.com/youtube/v3/docs/playlistItems/list, Mix run = a test run in the section "YouTube Mix embed proof" below.

| Feature | Seen in | Source | Ours | Status | Slice |
| --- | --- | --- | --- | --- | --- |
| Fallback playlist plays when the request queue is empty | StreamElements, Nightbot, Moobot | SE ("Backup playlist ... plays whenever the request queue is empty"); NB (Settings > General > Playlist); MB ("Secondary playlist ... will play when the Primary playlist is empty") | PlaybackDirector.Owner.cs:222 (empty queue goes to Idle, "queue_empty"); a YouTube-only channel is silent | missing | S-SR-FALLBACK-PLAYLIST |
| Fallback source is a YouTube playlist the streamer pastes | StreamElements | SE (Backup playlist: "A YouTube playlist") | none (MusicConfigDtos.cs:24-25 BangerPlaylistId is the `!banger` target, not a fallback; MusicService.cs:958 refuses playlist links as requests) | missing | S-SR-FALLBACK-YT-SOURCE |
| Fallback source is a saved list kept in the bot | Nightbot ("Channel" playlist), Moobot (Secondary playlist) | NB (Playlist: "Channel is your own personal playlist"); MB ("add your own songs to your Secondary playlist") | MusicConfigDtos.cs:24-26 (a provider playlist chosen for `!banger`; MusicService.cs:2334 lists playlists) | partial | S-SR-FALLBACK-SAVED-LIST |
| Save the song that is playing into the fallback list from the player | Nightbot | NB (player has a "Save to Channel Playlist Button") | MusicConfigDtos.cs:78-86 (`!banger` adds to a provider playlist; no player button read) | partial | S-SR-FALLBACK-SAVED-LIST |
| Fallback picks a random song | Moobot | MB ("Moobot will randomly choose from it when the Primary playlist has no requests") | none | missing | S-SR-FALLBACK-RANDOM |
| Fallback list split into collections (genres, moods) that switch on and off | Moobot | MB (Collections: "include or exclude entire groups of songs") | none | missing | S-SR-FALLBACK-COLLECTIONS |
| A new request waits for the current fallback song to finish, then plays next | Nightbot | NB ("The playlist will play if the queue is empty and will allow newly requested songs to be played next"); StreamElements and Moobot: not described on the page read | none (no fallback song exists to yield) | missing | S-SR-FALLBACK-YIELD |
| Fallback songs shown in the queue view in a different color | Nightbot | NB ("Gray colored songs in the queue are playlist entries") | none | missing | S-SR-FALLBACK-YIELD |
| Streamer can turn requests off and play only the own list | Moobot, Nightbot (Enable & Disable) | MB ("disable requests entirely, using the song player to play exclusively from your own playlist"); NB (Enable & Disable) | MusicConfigDtos.cs:28,40-41 (RequestsOpen: music keeps playing, queue stays; but no own list to play) | partial | S-SR-FALLBACK-PLAYLIST |
| Requests limited to songs already in the own list (pre-approved songs) | Nightbot, Moobot | NB (Limits > "Limit to Playlist"); MB ("Only accept songs from the secondary playlist") | none | missing | S-SR-PLAYLIST-ONLY |
| Dead-air warning in the docs: fill the fallback list | Moobot | MB ("add some songs to your Secondary playlist so you don't experience dead air") | none (no empty-fallback hint in the dashboard was read) | missing | S-SR-FALLBACK-PLAYLIST |
| Fallback pool built from the unique video IDs across many of the streamer's own playlists | bamo16 | BM ("I pulled from many of my playlists I track in a local database"; "I select from the set of unique video IDs across all the playlists I want to include") | MusicConfigDtos.cs:24-25 (one BangerPlaylistId and one provider, the `!banger` target); no pool over several playlists and no de-duplication by video ID | missing | S-SR-FALLBACK-POOL |
| Pool exclusion: no very long songs | bamo16 | BM ("no super long songs") | MusicService.cs:1077 and MusicConfigDtos.cs:29 (MaxSongSeconds cap on requests; operators exempt, MusicService.cs:1071); no fallback pick exists to apply it to | partial | S-SR-FALLBACK-FILTERS |
| Pool exclusion: no song that is already in the queue | bamo16 | BM ("no songs that are already in the queue") | FairQueue.cs:57 TryEnqueueUnique and MusicService.cs:1174-1189 refuse a duplicate request ("is already in the queue"); no fallback pick goes through that gate | partial | S-SR-FALLBACK-FILTERS |
| Check when each new song starts: if nothing is queued next, add one | bamo16 | BM ("I perform a check each time a new song starts playing to see if there is something queued up next and that is when I would add if it's empty") | PlaybackDirector.Playing.cs:285-295 lines up the next queued item 15 s before the end (PlaybackDirector.cs:33 QueueAheadMs), and only when a queue head exists; with an empty queue the director decides at the end of the song (PlaybackDirector.Owner.cs:202-223, then Idle) | missing | S-SR-FALLBACK-LOOKAHEAD |
| Random fallback pick that does not repeat a recent song | bamo16, Moobot | BM (his claim about StreamElements' backup playlist: "it does a really bad job of keeping it random"; the SE page read says only "A YouTube playlist that plays whenever the request queue is empty", so the claim is not verified here; he does not describe how his own pick stays random); MB ("Moobot will randomly choose from it when the Primary playlist has no requests") | PlayedHistory.cs:15-19 keeps the last played items for Previous only; no random pick and no no-repeat window | missing | S-SR-FALLBACK-RANDOM |
| A YouTube Mix (auto-generated radio list, `list=RD` + a video ID) plays in the IFrame embed | none of the five (tested here) | Mix run A, C and D: list RDM7lc1UVf-VE in three embed forms and RD96URE_-aj-8 in one: onError 150 every time, no video plays; the same page plays a plain video and a `PL` playlist (state 1); PP says the playlist ID value starts with `PL` | music_player.vue:176,206 plays one video at a time with loadVideoById; no playlist mode | not-doing | Reason: YouTube refuses the Mix with error 150 in every form tried, so there is nothing to build on. Named S-SR-FALLBACK-YT-MIX so a later re-test has a home |
| A Mix loaded with `player.loadPlaylist()` starts and moves on to the next video by itself | none of the five (tested here) | Mix run B: no error and no state change for 18 s; state 5 (cued), getPlaylist() = [] (empty), no video ID; then playVideo() and nextVideo(): onError 2, state -1 | none | not-doing | Reason: the Mix never starts, so it cannot move on. S-SR-FALLBACK-YT-MIX |
| Mix items can be listed through the YouTube Data API (playlistItems.list), so the bot could play a Mix one video at a time | none of the five | PI (page read: playlistId is "the unique ID of the playlist"; the page never names a Mix or an RD list; its error table has playlistOperationUnsupported, watchHistoryNotAccessible and watchLaterNotAccessible); no API call was made (not checked); oEmbed for the Mix returned HTTP 404 | none | not-doing | Reason: the doc does not say a Mix can be listed, nothing was called, and the pool in S-SR-FALLBACK-POOL needs no Mix. Re-check by a real call only if S-SR-FALLBACK-YT-MIX is reopened |
| Spotify as a request source | none of the four | SE ("YouTube is the only media source - there is no Spotify or SoundCloud integration"); NB providers are YouTube and SoundCloud; MB and SL1/SL2 describe YouTube links only | MusicConfigDtos.cs:21-22 (AllowYouTube, AllowSpotify); SpotifyPlaybackEngine.cs | have | |
| Mixing Spotify and YouTube without both playing | none of the four | not described on any page read | music-sr.md:489-493 (four rules); PlaybackDirector.Owner.cs:232 SilenceForeignAsync | have | |
| Owner's own Spotify resumes when a YouTube request ends and the queue is empty | none of the four | not described on any page read | PlaybackDirector.Owner.cs:205-220 (resume when the owner music was playing before); music-sr.md:493 | have | |
| Where YouTube plays: dashboard player, stream overlay widget and a public request page | StreamElements | SE ("on your dashboard, on the stream via the overlay widget, and on your public request page") | music_player.vue:27-30 (OBS browser-source widget); a dashboard player and a public page were not read | partial | S-SR-PLAYER-SURFACES |
| Where YouTube plays: a player window the streamer must start with a play button | Moobot | MB ("Find the song player widget on your dashboard and click the play button") | music_player.vue:27-30; the bot starts the next request itself (spec/music-playback-determinism.md:150) | have | |
| Where YouTube plays: control-panel player with controls (play, pause, next, slider, volume) | Nightbot | NB (Player Controls & Song Information) | YouTubePlaybackEngine.cs:68-97 (pause, resume, stop, seek, volume commands to the page) | have | |
| Where YouTube plays: browser-source widget on the stream | Streamlabs | SL1/SL2 ("add it to your scene as a browser source"; Hide Video for audio only) | music_player.vue:27-30 (stays mounted while hidden so audio plays) | have | |
| What happens when the player page is closed | Moobot ("it will wait for a song to come in"; songs play "as long as the song player widget is playing") | MB | YouTubePlaybackEngine.cs:77-83 (CanStartAsync = a Music Player page is open); music_player.vue:97-100 (5 s heartbeat; bot counts 15 s silence as a closed page) | have | |
| Tell the streamer a request is waiting because no player page is open | none of the four | not described on any page read | PlaybackDirector.StartFailure.cs:111,132,181 (Blocked state); dashboard alert not read | partial | S-SR-PLAYER-PRESENCE-ALERT |
| Autoplay of the next queued song | StreamElements, Nightbot, Moobot, Streamlabs | MB ("songs will play one after the other"); NB (Next Song starts the next queued song); SE; SL2 | PlaybackDirector.Playing.cs:297-305 (TrackEnded starts the next item) | have | |
| Gap between songs, crossfade or buffer setting | Streamlabs (Buffer Time, for media requests) | SL2 ("Buffer Time"; its meaning is not stated on the text read); no product describes a crossfade | none (no crossfade in music_player.vue or Music/Playback by grep) | not-doing | Reason: no product page read describes a crossfade, and the one buffer setting is unexplained. Revisit when a source states what it does |
| Queue order: first come first served with a position reply | StreamElements | SE (reply "added ... to the queue at #2 (playing ~in 3 mins 5 secs)") | FairQueue.cs:80-96 (fair order, a different rule); no position or wait-time reply found by grep (ETA, EstimatedWait, PositionInQueue in Music/) | partial | S-SR-ETA-REPLY |
| Queue order: fair, one song per viewer before anyone's second | none of the four | not described on any page read (they cap per user instead) | FairQueue.cs:18-24,80-96 | have | |
| Priority lane for tippers or subscribers | StreamElements, Streamlabs | SE (Tipped requests: "Prioritize requests attached to tips"); SL2 (separate subscriber price per second) | none (FairQueue.cs:191 MoveToFront is an operator move only) | missing | S-SR-PRIORITY-LANE |
| Operator promotes a song to the front | Nightbot | NB (gray up arrow; `!songs`) | FairQueue.cs:191; MusicService.cs:2067 | have | |
| Skip by a moderator | StreamElements, Nightbot, Moobot | SE (`!skip`); NB (Next Song); MB (`!SkipSong`) | MusicService.cs:398-432 (OwnerSkip to the director) | have | |
| Vote skip with a vote threshold | StreamElements, Streamlabs | SE (`!voteskip`, "set how many votes a skip requires"); SL2 ("Votes Required to Skip") | none (grep voteskip in server/src: no match) | missing | S-SR-VOTESKIP |
| Viewer removes their own last request | StreamElements | SE (`!wrongsong`) | MusicService.cs:424 names a `!songwrong` pipeline action; the handler was not read | partial | S-SR-WRONGSONG-CHECK |
| Maximum song length | StreamElements (separate free and paid limits), Moobot, Streamlabs | SE (Maximum request duration); MB ("Maximum length of song"); SL2 ("Max Duration") | MusicService.cs:1077; MusicConfigDtos.cs:52-54 (30 to 3600 s, operators exempt, MusicService.cs:1071) | have | |
| Block embed-disabled and unplayable videos before they queue | none of the four | not described on any page read | MusicService.cs:1019 (!IsEmbeddable); YouTubeMusicProvider.cs:377-381; music_player.vue:155-160 (player error codes skip at once) | have | |
| Per-viewer cap on queued songs, with a higher cap for some roles | StreamElements, Nightbot (User Limit + Exempt Userlevel), Moobot, Streamlabs | SE; NB (Limits); MB ("Max requests in the queue per user"); SL2 | MusicConfigDtos.cs:20,88-94; MusicService.cs:1695-1710 (per-role caps) | have | |
| Per-viewer cap per stream, optionally only when the queue fills | Moobot | MB ("limit Song Requests to a certain number per user per session ... only when your queue is filling up") | MusicConfigDtos.cs:59-64 (PerStreamLimit; always on, no "only when filling" option) | partial | S-SR-SESSION-CAP-WHEN-FILLING |
| Maximum queue size | StreamElements, Nightbot (1 to 100), Moobot, Streamlabs | SE; NB (Queue Length); MB; SL2 ("Queue Limit") | MusicConfigDtos.cs:19,46-47; MusicService.cs:1116-1120 | have | |
| Cost in loyalty points per request, with a subscriber discount | StreamElements | SE (Loyalty cost: "optional subscriber discount"; exempt user level bypasses) | MusicService.cs:1159-1160 (every live request is free, Cost: 0); refund hook MusicService.cs:109-145; Media Share has an entry cost MediaShareService.cs:142-148 | partial | S-SR-POINTS-COST |
| Price per second of media, tip minimum | StreamElements (tipped requests), Streamlabs (Price per second, minimum tip) | SE; SL2 | none (Media Share EntryCost is a flat cost, MediaShareService.cs:142-148) | not-doing | Reason: needs a tip provider; the flat points cost in S-SR-POINTS-COST covers the channel-currency case |
| Approval queue: every request waits for a moderator before it enters | StreamElements, Moobot, Streamlabs | SE (Queue moderation, Pending Approval); MB (moderators remove requests from the Primary playlist); SL2 (auto-show vs auto-hide) | MusicService.cs:770-780 (a moderator `!permit` admits a request held by a limit); MinTrustLevel MusicConfigDtos.cs:23; no approve-all mode | partial | S-SR-APPROVAL-QUEUE |
| Minimum user level to request | StreamElements, Nightbot (Userlevel) | SE (Minimum user level); NB (General > Userlevel) | MusicConfigDtos.cs:23; MusicService.cs:1659-1672 | have | |
| Song blocklist | StreamElements, Moobot | SE (blacklist videos); MB (blacklist songs from the widget) | MusicService.cs:1054; BlockedTrackService.cs:44 | have | |
| Blocklist by title word or tag | StreamElements (tags), Moobot (title words) | SE ("blacklist specific videos or tags"); MB ("Song title filtering") | none | missing | S-SR-TITLE-FILTER |
| Viewer blocklist from the player | Moobot | MB ("blacklist viewers through the song player widget") | MusicService.cs:2149 (ban reason "Banned from dashboard queue"); no per-viewer ban read | partial | S-SR-VIEWER-BLOCK |
| Music category only | StreamElements, Nightbot, Streamlabs | SE (YouTube filters); NB (Limit to Music); SL2 ("Limit Requests to Music Only") | MusicConfigDtos.cs:66-70 (YouTubeMusicCategoryOnly) | have | |
| Filter by video rating or view count | StreamElements, Nightbot (Limit to Liked Videos), Streamlabs | SE; NB; SL2 (rating and view count cross-reference) | none | missing | S-SR-RATING-FILTER |
| Request a start and end time inside the video | Moobot | MB (`#start=00m00s&end=00m00s` after the link) | none | missing | S-SR-REQUEST-RANGE |
| Request by link, video ID or search words | StreamElements, Nightbot, Moobot, Streamlabs (link only) | SE; NBS (`!songs request`); MB; SL1 ("You can only request with a link") | MusicService.cs:889 (SongSearchRanker on search text); MusicService.cs:958 (links) | have | |
| Music audio captured apart from the voice so VODs can leave it out | Moobot | MB (OBS Application Audio Capture of the player window) | spec/music-playback-determinism.md:201-237 (two system widgets, two audio levels) | have | |

## YouTube Mix embed proof (2026-10-19)

Question: can the YouTube IFrame Player API play a YouTube Mix (the auto-generated radio list, `list=RD` + a video ID, here `RDM7lc1UVf-VE`) in an embed, and does it move on to a next video by itself?

Method: a one-file test page served from `http://127.0.0.1:8741` (Python `http.server`), opened in a real browser (Chrome DevTools MCP, one reused page). The page loads `https://www.youtube.com/iframe_api`, sends the Referer policy `strict-origin-when-cross-origin` and the `origin` player parameter (the project's own fix, commit 3c2b55a74, records that YouTube answers error 153 without a Referer), starts muted with `autoplay: 1`, and logs every `onReady`, `onStateChange` and `onError` with `getVideoData().video_id`, `getPlaylist()` and `getPlaylistIndex()`. The two controls prove the page and the browser can play an embed at all. The test page and the server were deleted after the runs.

| Run | Embed form | List or video | What happened |
| --- | --- | --- | --- |
| Control 1 | `new YT.Player(el, { videoId })` | `M7lc1UVf-VE` | onReady, then onStateChange 1 (playing); video_id `M7lc1UVf-VE`; duration 1343.661 s |
| Control 2 | `playerVars: { listType: 'playlist', list }` | `PLC77007E23FF423C6` (the sample list in PP) | onReady, then onStateChange 1; video_id `96URE_-aj-8`; getPlaylist() = `["96URE_-aj-8"]`; index 0. A one-video list, so it has no next video to test |
| A | `playerVars: { listType: 'playlist', list: 'RDM7lc1UVf-VE', autoplay: 1, mute: 1 }` | `RDM7lc1UVf-VE` | onReady, then onError 150 in the same millisecond; state -1; getPlaylist() null; no video_id. Run twice, same result. The iframe src was `embed/?autoplay=1&mute=1&origin=...&list=RDM7lc1UVf-VE&listType=playlist&enablejsapi=1` |
| A2 | same as A | `RD96URE_-aj-8` (that video plays inside Control 2) | onReady, then onError 150 |
| C | `videoId` plus `playerVars: { list, listType }` | `M7lc1UVf-VE` + `RDM7lc1UVf-VE` | onReady, then onError 150, although the same video alone plays (Control 1) |
| D | a raw `<iframe src="https://www.youtube.com/embed/M7lc1UVf-VE?list=RDM7lc1UVf-VE&enablejsapi=1">` wrapped by `YT.Player` | same | onReady, then onError 150 |
| B | `new YT.Player` without a list, then in onReady `loadPlaylist({ list: 'RDM7lc1UVf-VE', listType: 'playlist' })` | `RDM7lc1UVf-VE` | no onError and no state change for 18 s; getPlayerState() = 5 (cued); getPlaylist() = `[]`; getVideoData().list = `RDM7lc1UVf-VE`; no video_id. After playVideo() and nextVideo() (called 4 s apart): one onError 2, state -1 |

Result: a Mix is refused with error 150 when it is the player's list (A, A2, C, D) and never starts when it is loaded with `loadPlaylist` (B). No first video ever played, so `nextVideo()`, `seekTo(duration - 2)` and a natural end could not be tried: there was no Mix video to advance from.

Limits of the proof, stated so the rows are not read as stronger than they are:

- Two seeds were tried: `M7lc1UVf-VE` (A, C, D, B) and `96URE_-aj-8` (A2). `M7lc1UVf-VE` plays as a plain video (Control 1) and `96URE_-aj-8` plays inside a normal list (Control 2).
- A seed that failed as a plain video does not count: `dQw4w9WgXcQ` gave error 150 by itself, so `RDdQw4w9WgXcQ` says nothing.
- A guessed list ID, `PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI`, gave onError 150 in form A (it may not exist, so it proves nothing). A public list found by search, `PL6fhs6TSspZv0F0YgsG-p7Mn189CU2XKS`, also gave onError 150 in form A and the same stuck cue (state 5, empty list) in form B. So the stuck cue after `loadPlaylist` is not proof about Mixes by itself. The Mix claim rests on the error 150 runs, and run B shows it does not start.
- The Mix exists on YouTube: the watch page `https://www.youtube.com/watch?v=M7lc1UVf-VE&list=RDM7lc1UVf-VE` (fetched as raw HTML) carries `"playlistId":"RDM7lc1UVf-VE"` 55 times, and its first video IDs are `M7lc1UVf-VE`, `D5WkP8JZgdw`, `XBu54nfzxAQ`, `s7KhLuc3Mck`, `KelVjoBilYg`. That is a lead from page HTML, not a documented interface.
- oEmbed (`https://www.youtube.com/oembed?url=https://www.youtube.com/playlist?list=<id>&format=json`, status code only) returned 404 for `RDM7lc1UVf-VE` and 200 for `PLC77007E23FF423C6`. It also returned 200 for `PL6fhs6TSspZv0F0YgsG-p7Mn189CU2XKS`, which the embed refuses, so it is a side signal, not a test.

What the docs say: PP, "Loading a playlist": "the `list` parameter value specifies a YouTube playlist ID. In the parameter value, you need to prepend the playlist ID with the letters `PL`". A text search of PP for "mix", "RD", "radio" and "auto-generated" found no match. PI (read in a real browser) names no Mix or RD list and has no API call made for this proof (not checked by a call).

What it means for the work: a Mix cannot be the fallback source in our player. The fallback has to be a list of video IDs the bot holds and starts one at a time, which is what `music_player.vue:176,206` already does with `loadVideoById`. That matches bamo16's approach (a pool of unique video IDs, one pick at a time). Stoney's follow-up in the same record ("we probably need something that can provide us tracks to the taste of the streamer but not sure how we can do this with a similar quality as youtube") is an open question about taste-based suggestions; it is not a feature row here.

## Slices this benchmark adds (each partial or missing row maps to one)

S-SR-FALLBACK-PLAYLIST (core: EndOfQueueAsync at PlaybackDirector.Owner.cs:222 starts a fallback item instead of Idle when the owner has no Spotify music to resume), S-SR-FALLBACK-YT-SOURCE, S-SR-FALLBACK-SAVED-LIST, S-SR-FALLBACK-RANDOM (also covers bamo16's "random without repeats": a no-repeat window over the pool), S-SR-FALLBACK-COLLECTIONS, S-SR-FALLBACK-YIELD, S-SR-PLAYLIST-ONLY, S-SR-PLAYER-SURFACES, S-SR-PLAYER-PRESENCE-ALERT, S-SR-ETA-REPLY, S-SR-PRIORITY-LANE, S-SR-VOTESKIP, S-SR-WRONGSONG-CHECK, S-SR-SESSION-CAP-WHEN-FILLING, S-SR-POINTS-COST, S-SR-APPROVAL-QUEUE, S-SR-TITLE-FILTER, S-SR-VIEWER-BLOCK, S-SR-RATING-FILTER, S-SR-REQUEST-RANGE.

Added from bamo16's account: S-SR-FALLBACK-POOL (a pool over several of the streamer's playlists, de-duplicated by video ID), S-SR-FALLBACK-FILTERS (the length cap and the not-already-queued gate applied to fallback picks; bamo16 adds "maybe some other rules" without naming them, so ask him or Stoney which before building more), S-SR-FALLBACK-LOOKAHEAD (decide at the start of each song, not at its end, whether the next one needs a fallback pick).

Parked with a reason (a not-doing row, no build): S-SR-FALLBACK-YT-MIX (the YouTube embed refuses a Mix, see the proof above).

## Coverage ledger

Sources opened: 14 of 14 checked (N of M = 14 of 14). The first 8 are the product pages; the last 6 were added with the bamo16 rows and the Mix proof.

| Source | How opened | Status |
| --- | --- | --- |
| https://docs.streamelements.com/chatbot/modules/songrequest | raw fetch, read in full | checked |
| https://docs.nightbot.tv/control-panel/song-requests | raw fetch, read in full | checked |
| https://docs.nightbot.tv/commands/songs | raw fetch, searched by term (playlist, skip, promote, delete, request) | checked |
| https://docs.nightbot.tv/faq | raw fetch, searched by term (playlist, song, queue) | checked |
| https://moo.bot/docs/song-requests-music-through-twitch-bot | raw fetch, searched by term and the matching lines read | checked |
| https://support.streamlabs.com/hc/en-us/articles/360051406434-How-to-Use-Song-Requests-in-Cloudbot | plain fetch refused (HTTP 403); opened in a real browser, redirected to the content-hub copy below | checked |
| https://streamlabs.com/content-hub/post/how-to-use-song-requests-in-cloudbot | real browser, snapshot read | checked |
| https://streamlabs.com/content-hub/post/how-to-set-up-media-sharing-in-streamlabs | real browser, snapshot searched by term (playlist, skip, vote, limit, duration, price, approve) | checked |
| `.claude/docs/design/dashboard-owner-words.md` (bamo16's chat answer, line 114 of the file; Stoney's follow-up, line 115) | file read in full from line 105 to the end | checked |
| https://developers.google.com/youtube/v3/docs/playlistItems/list | real browser (it redirected to https://developers.google.com/youtube/data/reference/rest/v3/playlistItems/list); page text read for playlistId, mix, RD, quota and the error table | checked |
| https://developers.google.com/youtube/player_parameters | raw fetch, text stripped; the "Loading a playlist" text and the `list` and `listType` parameter text read; searched for mix, RD, radio, auto-generated (no match) | checked |
| `http://127.0.0.1:8741` test page loading https://www.youtube.com/iframe_api | run in a real browser, 13 page loads (the runs in the section "YouTube Mix embed proof" plus the excluded ones listed under its limits); the page and the server were deleted after | checked |
| https://www.youtube.com/oembed?url=https://www.youtube.com/playlist?list=<id>&format=json | curl, HTTP status code only, for 7 list IDs | checked (status only) |
| https://www.youtube.com/watch?v=M7lc1UVf-VE&list=RDM7lc1UVf-VE | curl of the raw HTML, searched for the list ID and the first video IDs | checked (a lead, not documentation) |

Not opened: other bots (Fossabot, WizeBot, PhantomBot, Mix It Up). This run's time and context budget ended after the four named products. They are leads for a second pass, not part of this table.

---

<!-- file: benchmarks/spotify-youtube-crossfade.md -->
<!-- merged-from: design/benchmarks/spotify-youtube-crossfade.md | last change 2026-11-24 -->

# Benchmark: crossfade between Spotify and YouTube requests

Owner request: `.claude/docs/design/requests/2026-11-17-music-favorites-sponsorblock-crossfade.md`, part 2.
Stoney, 2026-11-10: "i have a crossfade on spotify of 3 seconds"; 2026-11-17: a custom crossfade between Spotify and YouTube Music requests, both directions.

Scope: crossfade, fade curves, volume control and rate limits. Read 2026-11-17.

## Products

- Apple Music (iPhone): https://support.apple.com/guide/iphone/transition-songs-iphadf2fe1f4/ios (opened in a real browser; a plain fetch returned only the navigation)
- Mixxx 2.4 (Auto DJ and mixer): https://manual.mixxx.org/2.4/en/chapters/djing_with_mixxx.html and https://manual.mixxx.org/2.4/en/chapters/user_interface.html
- Spotify (Web API as the control surface): https://developer.spotify.com/documentation/web-api/reference/set-volume-for-users-playback , https://developer.spotify.com/documentation/web-api/concepts/rate-limits , https://developer.spotify.com/documentation/web-api/reference/get-information-about-the-users-current-playback
- YouTube IFrame Player API: https://developers.google.com/youtube/iframe_api_reference
- Web Audio API (MDN): https://developer.mozilla.org/en-US/docs/Web/API/AudioParam/linearRampToValueAtTime
- Howler.js (fade API): https://github.com/goldfire/howler.js

Not sourced: the Spotify support article on its own crossfade setting. Every URL tried (`/article/crossfade/`, `/article/playback-settings/`, `/article/crossfade-and-gapless-playback/`) returned "page not found", also in a real browser. No Spotify app crossfade row is written from memory.
Not sourced: Plexamp. Its support pages returned 403 to a fetch and 0 search results in a browser.

## Feature table

Slices: XF-1 director owns the fade (state, tick, fallback), XF-2 overlay page fade ramp, XF-3 Spotify stepped volume ramp, XF-4 restore and fallback. All four shipped in 0fffa404e (`PlaybackDirector.Crossfade.cs`, `music_player.vue`); the rows below were re-checked against that code on 2026-11-24.

| Feature | Seen in | Source | Ours | Status | Slice |
|---|---|---|---|---|---|
| Crossfade: next song fades in while the previous fades out | Apple Music | Apple "Turn on Crossfade" | `PlaybackDirector.Crossfade.cs` fades Spotify to YouTube and back | have | - |
| User picks the crossfade length with a slider | Apple Music | Apple "drag the slider to choose the length" | One channel value, 3 s (`HandOverLeadMs`) | have | - |
| Crossfade length in seconds set per mode | Mixxx | Mixxx Auto DJ "Full Track" | Same 3 s value used for both directions | have | - |
| Transition time of 0 s acts like a plain player | Mixxx | Mixxx Auto DJ "transition time of 0 seconds" | `CrossfadeMs` returns 0 below `MinCrossfadeMs`, so the plain hand-over runs | have | - |
| Crossfade between catalog and other sources | Apple Music | Apple AutoMix applies to Apple Music catalog only | Spotify to YouTube fade in `PlaybackDirector.Crossfade.cs` | have | - |
| Fade out of the old song and fade in of the new one run at the same time | Mixxx | Mixxx crossfader "Sets each deck's volume as it moves" | Spotify steps down while the page ramps the video up (`DriveCrossfadeAsync`) | have | - |
| Two decks, each with its own volume | Mixxx | Mixxx "Line faders" control each deck's volume | Two engines, each with its own `SetVolumeAsync` | have | - |
| Next song never audible before its turn | Owner goal | `music-gapless-handover-goal-2026-11-10` | The head starts at 0 (`StartHeadSilentAsync`) and the plan runs ahead of the end (cd37b73cc) | have | - |
| Albums play without transitions | Apple Music | Apple AutoMix note "Albums and some genres play without transitions" | Not applicable: the fade applies only at a Spotify and YouTube switch | not-doing | Not applicable: the fade runs only at a Spotify and YouTube switch |
| Automatic choice of transition type (trim silence, simple fade) | Apple Music | Apple "About AutoMix" | Fixed crossfade only | not-doing | AutoMix needs beat analysis the platform does not have for YouTube audio |
| Skip silence at track edges | Mixxx | Mixxx Auto DJ "Skip Silence" (-60 dBFS) | SponsorBlock music section already trims the video (a68a6b0ae); Spotify songs are not trimmed | not-doing | Spotify gives no audio to analyze; SponsorBlock covers the video side |
| Fade starts at the outro | Mixxx | Mixxx "Fade At Outro Start" | Fade starts a fixed 3 s before the end | not-doing | No outro marker exists for Spotify or YouTube audio; a fixed lead is used |
| Crossfade unavailable in some audio settings | Apple Music | Apple note: not available with Hi-Res Lossless | Browser audio has no such mode | not-doing | Not applicable: browser audio has no lossless mode that blocks a fade |
| Volume range 0 to 100 integer | YouTube IFrame | `setVolume(volume)` 0 to 100 | Page applies integer percent | have | - |
| Read the current volume | YouTube IFrame | `getVolume()` | Page keeps its own `ytVolume`; the director holds the owner level | have | - |
| Volume readable while muted | YouTube IFrame | `getVolume()` "even if the player is muted" | Mute is a separate flag in the page level | have | - |
| Playback blocked until a user gesture | YouTube IFrame | `onAutoplayBlocked` | OBS browser source has no gesture block; start failure falls back | have | - |
| Per-frame volume ramp in the browser | Web Audio | `linearRampToValueAtTime` | `fadeYouTube` in `music_player.vue` ramps `setVolume` on a short interval (the IFrame has no audio graph) | have | - |
| Linear fade curve | Web Audio | `linearRampToValueAtTime` | `fadeYouTube` steps linearly from the start level to the target | have | - |
| Equal-power or exponential curve | Web Audio | MDN "exponentialRampToValueAtTime ... more natural" | Linear only | not-doing | Two players mixed by volume sum; a curve is a later polish, not a gap |
| Fade with from, to and duration in one call | Howler.js | `fade(from, to, duration)` | `youtube.volume` carries `percent` and `fadeMs`; the page starts from its current level | have | - |
| Completion event when the fade ends | Howler.js | Howler `fade` event | Page sets the final level at the end | not-doing | The director owns the deadline tick, so the page needs to send nothing back |
| Cancel a running fade when the level changes | Howler.js | `fade` on a playing sound replaces the prior fade | A new `youtube.volume` calls `stopYouTubeFade` first | have | - |
| Set playback volume over the API | Spotify | `PUT /v1/me/player/volume`, `volume_percent` 0 to 100 | `SpotifyPlaybackEngine.SetVolumeAsync` | have | - |
| Volume call needs Premium and `user-modify-playback-state` | Spotify | Set Playback Volume page | Existing token scope; failure falls back | have | - |
| Order of calls is not guaranteed across Player endpoints | Spotify | Set Playback Volume "order of execution isn't guaranteed" | Steps are `CrossfadeStepMs` (1 s) apart and each is awaited | have | - |
| Device may not support volume | Spotify | playback state `device.supports_volume` | A refused call makes `TrySetVolumeAsync` false; the fade ends and the plain hand-over runs | have | - |
| Read device volume to restore it later | Spotify | playback state `device.volume_percent` | Director level (`EffectiveVolume`) is the restore value; no extra read | have | - |
| Crossfade length not reported by the API | Spotify | Playback state has no `crossfade` field | Channel setting stays the source (3 s) | have | - |
| Rate limit is a rolling 30 s window with 429 and `Retry-After` | Spotify | Rate limits page | At most one volume call per second: a 3 s fade is 3 calls plus 1 restore | have | - |
| Lower limit for development mode apps | Spotify | Rate limits page | Same small step count for every channel | have | - |
| Restore the original volume after the fade | Mixxx | Mixxx "crossfader will stay on its last position" (state stays after Auto DJ) | `SettleCrossfadeAsync` and `EndCrossfadeAsync` set the owner level | have | - |
| Fall back to a plain switch when the fade fails | Owner rule | `youtube-must-never-break-spotify` | A refused volume call or failed page fade runs the plain hand-over and restores every volume | have | - |

Rows: 33. Status counts: have 26, not-doing 7 (every not-doing row has its reason in the slice column). No partial or missing rows remain.

---
