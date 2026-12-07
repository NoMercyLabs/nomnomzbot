# Code editor as a WebStorm-grade IDE — audit and plan (2026-12-04)

Owner, verbatim (2026-12-04): "I want you to dedicate yourself to meet the quality bar for the script editor
and it's "IDE" features and turn it into a fully qualified code editor that meets my expectation for helping
with autocomplete and all other luxuries that come with using webstorm for the bot, nothing goes untyped or
guessed. Make sure the look and feel matches the bots design intended by aaoa and that the thing feels part
of the bot and contains all the tools and whistles including but not limited to previews and tests. Ensure
full Vue and Typescript support and get a library for importing scripts from other scripts, ensure that the
sdk is finished and can correctly setup our form fields for configuration without handwriting them."

Earlier asks this builds on: 2026-08-24 "VS Code-for-web grade" (memory code-editor-vscode-web-real-sdk),
2026-10-06 "like codepen goes vscode" (the Editor lane in `SHORTCOMINGS-EXECUTION-PLAN.md`, 28 slices),
2026-10-17 "i like my code editor now ... integrate the full editor into the new ui".

## Part A — the six asks, current state (grounded) → what must change

| # | Ask | Current state | Must change |
|---|---|---|---|
| A1 | Typed autocomplete, nothing guessed | TS/JS files: Monaco TS worker with the generated SDK `.d.ts` (`editor.js:877-912`). `.vue` files are `html` (`editor.js:70`); no completion/hover/definition provider is registered (grep `register.*Provider`: 0), so `nnz.` inside `<script setup>` gets HTML completion. SDK writer falls back to `unknown`/`Record<string, unknown>` (`TypeScriptDefinitionWriter.cs:157,212,238`); `NnzSettingField.default: unknown`, `picker?: string` (`SdkRuntimeSurface.cs:531,541`); `nnz.api.widget.emit(string, string, unknown)` (`SdkRuntimeSurface.cs:1036`). | Volar language service for `.vue`; settings field as a discriminated union per type, picker as the `PICKER_KINDS` union; widget emit typed from the channel's widgets and their events; the writer fails (or lists) every type it cannot name; a test fails on a public SDK member without JSDoc. |
| A2 | Full Vue + TS | Hand-written `vue` module with 14 exports (`editor-libs-vue.js:19-52`; no `provide/inject/toRefs/h/defineModel/defineSlots/useTemplateRef/PropType`); macros loose (`:55-58`); every `.vue` import is a bare `Component` (`vue-script-model.js:34-41`); unused-variable errors dropped in `.vue` (`:30-35`); React types hand-written (`editor-libs-react.js:20-203`). | Real `vue` and `@types/react` declarations from the pinned packages; Volar gives template completion, prop/emit checks and cross-file component types; the unused-code filter goes. |
| A3 | Library for importing scripts from other scripts | Relative imports inside ONE project bundle (`EsbuildScriptBundler.cs:79`, `EsbuildWidgetBuildService.cs:30`). Nothing is shared across projects (grep `shared library|@lib/|ScriptModule`: 0). | A per-channel module library: a module is a project of `.ts` files with an export surface; scripts and widgets import it as `@lib/<name>`; the editor gets its types; both bundlers resolve the same path; a library change rebuilds its importers. |
| A4 | Previews and tests | Widget preview and fire bar, script test run and timeline exist (`preview.js`, `ScriptTestCard.vue`). Open slices: S-EDITOR-TEST-CASES, -EVENT-TAB, -JSON-SCHEMA, -REAL-ACTIONS, -PREVIEW-SIZES, -REAL-SAMPLES, -CONSOLE-REPL, -RUN-TIMELINE, -SCRIPT-TEST-PANEL, -RUN-CODELENS, -LAST-REAL-EVENT. | Carried over unchanged; built on the new editor (Part C order). |
| A5 | SDK finished; config forms generated from code | Widgets: `nnz.defineSettings({ fields })` read from code (`SdkSettingsDeclaration.cs:22-28`), form renders all 9 field types (`OverlaySettingField.vue:142`). Code scripts: no declaration at all (`ScriptDetail.vue:16-17`). | `defineSettings` for code scripts, read by the same reader, stored with the compiled version, rendered by the same form on the script page, values injected typed (`nnz.settings`). |
| A6 | aaoa's look, feels part of the bot | The editor is a separate server page in a frame with its own token copy: `--bg: #0a0a0a`, 43 hex colours, no light theme (`editor.css:13-20`); dashboard tokens are `oklch`, radius 20px, light + dark (`styles/tokens.css:78-116,202`). | The editor moves into the dashboard as Vue components on the shadcn tokens (decision below). |

## Part B — editor intelligence lane (28 findings, `editor.js` and friends)

WebStorm features present 8 of 19: diagnostics (TS/JS, `.vue` script), completion, hover, signature help,
definition, references, rename (TS/JS only), format document. Missing 11: Vue template intelligence; `.vue`
script completion/hover; cross-file `.vue` props/emits; shared library; import path completion
(`quickSuggestions.strings: false`, `editor.js:930-940`); organize imports and add-import quick fix (grep
`registerCodeActionProvider|organizeImports`: 0); file move updates importers (`editor.js:549-557`); search
across files; outline; snippets; split view. Also: no format for `.vue`, no format on save; the SDK
reference panel parses the `.d.ts` with regexes (`sdk-reference.js:1-60`); the SDK `.d.ts` load has no
retry (`editor.js:225`); no ETag on the SDK types; Monaco's TS version is not pinned to the bundler's; the
E2E suite proves diagnostics only — nothing guards completion, hover, rename or definition.

## Part D — expectations ledger (owner, 2026-12-04: "not miss stupid things like types for settimeout or any other expectations for a proper editor")

Every row is checked two ways by script: typed in the editor for that context, and present and working at
run time. A row that only type-checks is a fail. A gap the owner names becomes a row first.

Script context (server, Jint, `lib: esnext` plus the SDK `.d.ts`):

| Global | Expected | State |
|---|---|---|
| `setTimeout` `setInterval` `clearTimeout` `clearInterval` `queueMicrotask` | work inside the run's time budget | done 2026-12-04, `1625d49`: 8 `JintScriptTimerTests`; live test run on nomnomz.bot logged microtask, timeout and a cleared interval; live `types.d.ts?context=script` declares all five |
| `Promise`, `async`/`await` | settle before the run ends | done 2026-12-04 (drained after the main code and between timers) |
| `console.log/info/warn/error` | lines in the test panel | present |
| `URL`, `URLSearchParams` | parse and build URLs | done 2026-12-04 (`ScriptWebGlobals`): 4 `ScriptStandardGlobalsTests` rows (parts, relative, params, linked searchParams) |
| `TextEncoder`, `TextDecoder` | UTF-8 bytes | done 2026-12-04: 2 rows |
| `atob`, `btoa` | base64 | done 2026-12-04: 1 row |
| `structuredClone` | deep copy | done 2026-12-04: 1 row (Date, Map, Set, nested arrays stay separate) |
| `crypto.randomUUID`, `crypto.getRandomValues` | ids and random bytes | done 2026-12-04: 2 rows (host secure random) |
| `performance.now` | elapsed time | done 2026-12-04: 1 row (host run clock) |
| `AbortController`, `AbortSignal` | cancel a timer or request | done 2026-12-04: 1 row |
| `fetch`, `Headers`, `Response` | an HTTP call through the script's granted http power | done 2026-12-04, `d77f002` + `d794787`: same `http.fetch` grant (the save-time scan now declares it for `fetch(`); any method, headers, body; any status resolves. 10 `ScriptFetchTests` + 3 host tests. Live test run on nomnomz.bot: 200 with JSON, 404 as `ok: false`, aborted signal as `AbortError` |
| `Intl.NumberFormat`, `Intl.DateTimeFormat`, `toLocaleString` | formatting | present: 2 rows already passed before any change |

Typings for the rows above live in `SdkWebGlobalsTypings` and are held to the sandbox by
`SdkScriptSurfaceDriftTests` (it now reads `declare class` statics). Checked with tsc 5.9 strict,
`lib: esnext`, no DOM: correct use compiles, 6 of 6 planted mistakes are caught.

Widget context (browser, `lib: esnext + dom`): all DOM and browser globals are typed by the TS `dom` lib and
present in the overlay page; probe one per family (timers, fetch, DOM, audio, canvas) in the preview.

Editor features: the 19 rows of Part B (8 present, 11 missing), each with an E2E check (S-IDE-E2E).

## Decision — the editor moves into the dashboard

Recorded 2026-12-04 by Arc (Stoney's rule: a decision with a clear recommendation is acted on and reported).
Volar needs bundled npm packages in a web worker; the editor page has no build step and loads Monaco 0.52.2
from jsDelivr. The dashboard already builds with Vite and owns the tokens, the theme and the shadcn
components. So: `monaco-editor` (0.58) + `@volar/monaco` (2.4) + `@vue/language-service` (3.3) from npm, set
up the way `@vue/repl` (the official Vue playground) does it, inside a dashboard editor module whose chrome
is shadcn-vue. The server `/editor` page and its E2E suite stay until the dashboard editor reaches parity
(every E2E test ported and green), then the page is removed. The layout Stoney approved on 2026-10-17 is
kept; only the look and the language services change.

## Part C — remediation order

Generic infrastructure first, then what unblocks the most. "The SDK is finished" is the capability
catalogue work: its decisions were taken on defaults on 2026-11-28 (`capability-ledger/R9-slice-list.md`,
D1–D8, option C) and its slices run in a second lane beside the editor lane. R9's two security slices are
dropped: S-CAP-SEC-1 (owner derives `user.*`) and S-CAP-SEC-2 (invoke path checks the action's IAM key)
both add a per-action check to scripts, which Stoney ruled out on 2026-11-29 ("I permit someone to do it,
they get to do it. It's that simple."; memory scripts-act-as-streamer-no-extra-checks). A script runs as
the streamer, so a supplied `user.role` grants nothing the script does not already have.

SDK lane (server): S-CAP-1 catalogue model, S-CAP-2 parity test, S-CAP-3 generator, S-CAP-4 typed option unions, then
S-CAP-5..n per domain, S-CAP-MIG, S-CAP-EV, S-CAP-VENDOR — in `R9-slice-list.md` order. S-SDK-STRICT and
S-SCRIPT-SETTINGS below land on top of S-CAP-3/4.

Editor lane (dashboard):

1. **S-IDE-HOST** — the window (`dashboard/src/components/code-editor/CodeEditorWindow.vue`) is THE editor:
   all six pages open it in place since 2026-12-04 (Stoney: "it should be wired in from the start"; the old
   iframe wrapper and its message bridge are deleted). It has the history, the test run panel (scripts run their
   unsaved files through `runScriptTest`), the preview, the fire bar, the console, new/rename/delete files and
   the unsaved-changes guard. The preview frame is the bot's `/editor/preview-frame.html` (editor policy), which
   shows the document in its own srcdoc (so stack positions stay `about:srcdoc:line:column`); never a srcdoc
   made by the dashboard (dashboard policy, which blocks the document's inline scripts); `e2e/preview-frame.ts` serves both
   policies in the browser tests. What is left: the splitter, the view options, and a test run the API refuses
   with a compile error (an HTTP error, so `runScriptTest` throws) still reaches the window as a bare message,
   so its line is never underlined; pass the error's file, line and column through (`useCompileMarkers` owner
   `nnz-test-run` already handles them). `composables/useEditorBridge.ts` now holds only the shared editor types:
   move them beside the editor (44 importers) with S-IDE-RETIRE-PAGE. After the iframe page retires, drop
   `https://esm.sh` and `https://cdn.jsdelivr.net` from both policies (the dashboard editor loads nothing from a
   CDN). The SDK reference panel lists every
   global the d.ts declares, classes and functions too (today it lists only `declare const` roots, so `URL`,
   `fetch` and `setTimeout` are missing from it; `EditorSdkReferenceTests` pins the current list).
2. **S-IDE-VOLAR** — Volar worker: `.vue` completion, hover, definition, template type errors, real `vue`
   types; the unused-code filter removed. Done-when: E2E `nnz.` completion inside `<script setup>`, a
   template prop typo marker, go to definition into a sibling `.vue` file.
3. **S-IDE-REAL-LIBS** — real `vue`/`@types/react` declarations, TS version pinned against esbuild.
4. **S-SDK-STRICT** — discriminated settings field, picker union, typed widget emit, writer refuses
   `unknown`, JSDoc coverage test, SDK reference read from the TS worker.
5. **S-SCRIPT-SETTINGS** — `defineSettings` for code scripts → generated form on the script page →
   typed `nnz.settings` at run time. Design (2026-12-04):
   - Same call as widgets, `nnz.defineSettings({ fields })`, values at `nnz.settings`; S-CAP-MIG renames
     both surfaces together (a third root now would split the SDK).
   - Reader: `SdkSettingsDeclaration.ReadAsync` needs only `StripTypesAsync`; narrow its parameter to a
     new `ITypeScriptStripper` (implemented by `EsbuildWidgetBuildService`) so scripts reuse it unchanged.
     Field parsing stays `CustomWidgetSettingsDeclaration.Parse` (one parser for both).
   - Storage: `CodeScriptVersion.SettingsSchemaJson` (the declared fields of that compiled version, set in
     `ValidateAndBuildAsync`; a bad declaration fails the save with file and line like widgets) and
     `CodeScript.SettingsJson` (the chosen values). Both migration sets.
   - API: schema on the script detail DTO (`WidgetSettingsField[]`, the widget contract), a values PUT that
     validates against the published version's schema; OpenAPI snapshot refreshed, `schema.d.ts`
     regenerated.
   - Run time: the Jint bootstrap (`JintScriptExecutor.cs:109`) gets `nnz.settings` = defaults merged with
     saved values, frozen.
   - Types: the script context's SDK `.d.ts` declares `nnz.settings` from the published schema with
     `WidgetSettingsTypeWriter` (no `Record<string, unknown>` once a schema exists).
   - Dashboard: extract the field list + save from `OverlaySettings.vue` into one generic settings form
     (fields, values, save callback) used by the overlay page and the script page; `ScriptDetail.vue:16-17`
     comment goes.
   - Done-when: a test saves a script whose code declares 3 fields, the detail returns those 3 fields, a
     values PUT with a wrong type is refused, a run reads the saved value through `nnz.settings`, and an E2E
     edits a value on the script page and the next test run logs it.
6. **S-SCRIPT-LIBRARY** — `@lib/<name>` modules: store, API, editor types, both bundlers, rebuild of
   importers.
7. **S-IDE-NAV** — import path completion, organize imports, add-import fix, file move updates importers,
   search/replace across files, outline, breadcrumbs, snippets, Prettier format (with `.vue`) and format on
   save, split view (absorbs S-EDITOR-CODE-NAV, -SNIPPETS, -SEARCH-REPLACE, -SPLIT-VIEW).
8. **S-IDE-E2E** — E2E guards for completion, hover, signature help, definition, rename (absorbs part of
   S-EDITOR-UX-GATES).
9. The rest of the Editor lane in `SHORTCOMINGS-EXECUTION-PLAN.md`, in its own order, on the new host.
10. **S-IDE-RETIRE-PAGE** — no page opens the server `/editor` page any more: remove it and `Assets/editor/*`
    except `preview-frame.html`, `preview-frame.js` and `preview-sdk.js`, which the dashboard editor uses.

Coverage: 6 of 6 asks have a slice. Outstanding before any is built: none blocked on Stoney.

## Part E — one test-event library for every test surface (2026-12-06)

Owner, verbatim (2026-12-06): "I don't like the test and run pannel, its too laborous and prone to user
error. This also is the case for all other places with tests. We need to standardize all test events with
realistic fake data using the official shapes, all properly browsable and filterable and orderable uniformly
across all places they are used. And I want you to explain how configuration exposure works and results into
options on the list screens"

### Current state (grounded): 7 test surfaces, 5 different inputs

| Surface | File | What the user does today |
|---|---|---|
| Editor Run & test panel | `components/code-editor/EditorTestRunForm.vue` | Picks a trigger, then types variables as `key=value` per line and arguments as free text. |
| Script page test card | `views/dashboard/scripts/components/ScriptTestCard.vue` | Picks one event from a dropdown, filtered by a guess at what the code reads. |
| Widget fire bar / event tabs | `components/code-editor/fire/useEventTabs.ts`, `EventTabBar.vue` | Edits the raw JSON of one sample per event type, then fires it. |
| Event response Test button | `views/dashboard/event-responses/components/EventResponseTestButton.vue` | One press; always the same single sample. |
| Pipeline Workbench test run | `views/dashboard/pipelines/components/TestRunInput.vue` | Types names with values the steps read as `{name}`. |
| Custom event feed test | `views/dashboard/settings/custom-event-feeds/components/TestFeedDialog.vue` | Sends the feed's own sample payload. |
| Widget test event (API) | `Api/Controllers/V1/WidgetTestEventController.cs` (`GET test-event/samples`) | One sample per event type. |

The shapes are already official: `EventSamplePayloads.cs` holds real EventSub wire payloads (77 keys), run
through the real translators into the domain event a script receives (`TranslatedEventSamples.cs`); events
with no wire format are reflection-built from the Domain type (`ReflectionSampleGenerator.cs`). What is
missing is variety (one sample per type), a shared browser, and a form instead of typed text.

### Design

- **One library, server-owned.** Per event type, a set of named samples ("Tier 3 gift of 50", "Prime sub,
  month 1", "Raid of 1 viewer", "Cheer with emotes"), each built by changing fields of the official sample
  (never a hand-written shape), so every sample passes the same schema the SDK `.d.ts` declares. A test pins
  that every sample of a type deserializes into that type's domain event.
- **Viewer fields read realistic.** Names, colors, badges and avatars come from a fixed fake-viewer set; the
  "no fake community data" rule covers what the dashboard shows as the channel's community, not test input,
  and a sample is always marked as a test.
- **One browser component.** `TestEventPicker`: search box, filter by platform and category (chat,
  community, money, moderation, stream, custom), order by name / category / last used, a preview of the
  sample's fields as a readable card (not JSON), and an Edit fields form generated from the event's schema
  (typed controls, the same field renderer the settings form uses). Raw JSON stays one click away for the
  fire bar only.
- **Runs as one shape.** Every surface sends `{ eventType, sampleId, overrides }`; the server builds the
  event. The `key=value` and free-text inputs go; a command's arguments become a typed field of the chat
  command sample, and "run as" becomes the sample's viewer role.
- **Last real event.** Where the bot has seen a real event of the type, it is offered first (S-EDITOR-LAST-REAL-EVENT).

### Three sample systems today (grounded, 2026-12-06)

- **A. Trigger samples** — `Platform/Eventing/TriggerSampleCatalog.cs` collects every `ITriggerSampleSource`
  (chat command, reward redeemed, timer, custom data, inbound webhook, …); each gives flat `Variables`. Served
  by `GET code-scripts/test-triggers` (`CodeScriptsController.cs:203`) to the editor Run & test panel and the
  Workbench.
- **B. Domain-event samples** — `DevPlatform/TranslatedEventSamples.cs` runs the real EventSub fixtures
  (`EventSamplePayloads.ByWireName`) through the real translators; `ReflectionSampleGenerator.cs` fills the
  events with no wire format. This is what a script receives and what the SDK `.d.ts` declares.
- **C. Widget samples** — `Api/Hubs/Broadcasters/WidgetTestSamples.cs` (640 lines): one instance per widget
  event of the type the live handler sends, hand-valued. Served by `GET test-event/samples` to the fire bar.

### Slices (order)

1. **S-TEST-LIB** (server) — one `TestEventLibrary` keyed by event type: each entry has its category,
   platform, label and N named variants. A variant is the B sample with named field changes (amount, tier,
   count, message, viewer), so the shape is always the official one. A, B and C become projections of a
   variant: the domain event (B) as is, the trigger variables (A) by the handler's own variable mapping, the
   widget payload (C) by the live broadcaster's own mapping, so a test fire and a live event go through the
   same code. One endpoint `GET test-events` returns the entries; the run endpoints accept
   `{ eventType, variantId, overrides }`. Tests: every catalog event has ≥ 1 variant; every variant
   deserializes into its domain type; A and C of a variant equal what the live path makes from that event.
2. **S-TEST-PICKER** (dashboard) — `TestEventPicker` with search, filter, order, preview card, generated
   field form; list sorting through the shared list sort (S-LIST-SORT).
3. **S-TEST-EDITOR** — the editor Run & test panel uses the picker; the variables and arguments boxes go.
4. **S-TEST-SURFACES** — script test card, event response Test (picks a sample, not one fixed), Workbench
   test run, widget fire bar, custom feed test: all on the picker. N of 7 surfaces is the done count.

### Settings on the list screens (the explanation, grounded)

A script or widget declares its settings in code (`nnz.defineSettings({ fields })`). On save the server reads
the call without running the code (`SdkSettingsDeclaration.cs`, esbuild strip + Acornima parse) and parses
the fields (`CustomWidgetSettingsDeclaration.Parse`); a script stores them with its compiled version
(`CodeScriptVersion.SettingsSchemaJson`) and the chosen values on the script (`CodeScript.SettingsJson`).
The detail page renders the form from the fields (`SettingsForm.vue`, on `ScriptDetail.vue` and the overlay
page). A run gets defaults with saved values on top as `nnz.settings` (`CodeScriptSettings.cs:104`).

Gap: no list screen shows them. When a command, reward, timer or event response picks a script as its
reaction, the picker shows only the script's name; every use shares the one set of values. Decision
(Arc, 2026-12-06, on the owner's "results into options on the list screens"): **S-SETTINGS-PER-USE** — the
reaction picker shows the chosen script's declared fields under it, prefilled with the script's values; a
change is stored on that binding as an override, and a run merges declared default → script value → binding
override. Both migration sets; the binding DTO carries `settingsOverrides`.

## Part F — run panel on the left, SDK reference overhaul, command palette (2026-12-06)

Owner, verbatim (2026-12-06):
- "lets put the run and test to the left side. and i want this to be easier and less prone to error"
- "the sdk reference bar needs an overhaul its is not matching the quality bar on many fronts"
- "i also want a command palette that is aware of the page its opened on and filled with relative actions and
  search items for the normal view. it should both act like a normal quick go anywhere and a proper
  vscode/webstorm command palette"

Slices (order):
1. **S-TEST-EDITOR-LEFT** — the Run & test tool window moves to the left tool stripe, and its form is the
   S-TEST-PICKER choice (one event, one variant, generated fields) instead of the key=value and arguments
   boxes. Done when a test run needs no typed key or JSON. Depends on S-TEST-PICKER.
2. **S-SDK-REF** — the SDK reference tool window gets an audit against the quality bar first (Sleak, the
   shadcn catalogue, WebStorm's documentation popup and structure view as benchmarks), each finding a row,
   then the overhaul. The audit file is the record.
3. **S-PALETTE** — one command palette (Ctrl+K in the dashboard, Ctrl+Shift+P / Ctrl+K in the editor) on the
   shadcn `Command` parts in `components/ui/command/`. Two sources: go-anywhere (pages, commands, scripts,
   viewers, as spec N2 in `user-flow-behavioral-spec-2026-10-03.md`) and the actions the open page registers
   (a page registers its actions the way a part registers a shortcut in `useShortcut.ts`), so the list is
   aware of the page. In the editor, the editor's own commands (Monaco actions, tool windows, files) lead.
   Each row shows its shortcut; a role-locked action shows greyed with its reason.

## Part I — the widget preview helps you design (2026-12-07)

Owner, verbatim (2026-12-07):
- "Widget preview and it's event triggers based on what they actually subscribe to?"
- "The widget preview should be helpful in designing it too"

Today (grounded): the widget draws in a frame as wide as the panel, not at its OBS size, so `vw`/`vh` and every
position differ from stream; the background is the dashboard's own; a setting can only be changed on the overlay page.

Slices (order):
1. **S-PREVIEW-STAGE** — the widget draws at its real OBS size and is scaled to fit, with a size choice (its own,
   1080p, 720p, vertical, custom), fit or 100%, and a background choice that shows contrast on light, dark and busy
   pictures. Absorbs S-EDITOR-PREVIEW-SIZES.
   **S-PREVIEW-LOOK** (directly after it) — the preview looks like the live overlay page. Today it does not: the
   live page (OverlayHostController `RenderBundlePage` style line, `/overlay/theme.css`) and the live SDK
   (OverlaySdkController `applyTheme`, `applyLayout`, `applyFit`) set the theme, the colors, the margins, the scale
   and the page fit; `preview-sdk.js` and `frame-document.ts` have none of it, and give text the dashboard's color.
   One shared look script serves both SDKs, so they cannot drift.
2. **S-PREVIEW-SETTINGS** — the widget's settings form beside the preview; a change shows at once (`__nnzSettings`)
   and is stored only on Save. Fields follow `defineSettings` as it is typed.
3. **S-PREVIEW-REPLAY** — play the last event again with one key, and again by itself after each rebuild, so a style
   change to an alert is seen without firing it by hand.
4. **S-EDITOR-ELEMENT-INSPECTOR** (existing slice) — click an element to open its code, with its box and spacing.
5. **S-PREVIEW-BACKDROP** — your own screenshot, or the current OBS scene, behind the widget.

## Part H — the SDK typings are real TypeScript files, not C# strings (2026-12-06)

Stoney, 2026-12-06, verbatim, on `SdkRuntimeSurface.cs`: "wtf is this madness? ... can you not make a proper
asset file that just has an injection where it needs custom data? what is this nonsense?! how is this typesafe
or testable", then, on a search showing 810 `.AppendLine` results: "dear god...".

Count 2026-12-06: 799 `Append` calls write TypeScript in 6 files of `Infrastructure/DevPlatform`:
SdkRuntimeSurface.cs (about 717), TypeScriptDefinitionWriter.cs 32, StreamMetricTypeScript.cs 24,
ActionParamsTypeWriter.cs 11, TemplateHelperTypeScript.cs 9, WidgetSettingsTypeWriter.cs 5.

5. **S-SDK-ASSETS** — the fixed SDK surface (script runtime, widget runtime, web globals) moves into `.d.ts`
   files shipped as embedded resources. What comes from data (events, settings, action params, template
   helpers, stream metrics) stays generated, as named types the fixed files refer to, so a fixed file is
   never spliced. A test runs the TypeScript compiler over every emitted context, so a broken type fails CI.
   Done when the 6 files hold no hand-written TypeScript and the emitted text of every context is unchanged
   or only reformatted, proven by the fixture tests.

## Part G — settings move to defineSettings, links become asset pickers (2026-12-06)

Stoney, 2026-12-06, verbatim, with a screenshot of the BSOD widget's "Sounds and images" group (15 link
boxes holding `/api/v1/assets/file/...`): "these settings are still defined by the old system, can you
convert all my scripts to use the new config system, and also make the urls not a url but a proper asset
picker?"

Found 2026-12-06: the `asset` picker kind exists (`AssetOptionProvider.cs`), but its value is the asset id,
not a file link, it cannot limit the list to sounds or images, and a widget reads plain link strings.

Stoney, 2026-12-07, verbatim: "And did you convert all the widgets including my custom ones to the new
system like I asked for?"

Counted on the live channel 2026-12-07: the 6 custom widgets that had a `settings.json` now use
`defineSettings` (saved values, ids and links unchanged); Timer and the 22 scripts declare no settings. The
settings form shows a file picker for a link to an image or a sound, recognized by its key or file ending.

Stoney, 2026-12-07, verbatim, on the file picker in the settings form: "I think assets for an overlay should
just be part of the code editor. Like, it's okay-ish what you've done. Like, it's much better than what it
was, but it's super chaotic and it's now in 2 places. So I think we should just have a drag and drop system,
just like VS Code, where files just become part of the code. I think that would be much better, and you just
import an image."

4. **S-PROJECT-ASSETS** — an image or a sound is a file of the widget's project. It is dropped into the editor's
   file tree (from the computer, onto a folder), shown there with a preview, and imported in code:
   `import qr from './assets/qr.png'` gives a working link, typed, in the build and in the preview. BSOD and
   Feather Alert then import their files, and their file settings leave the settings form, so a file lives in
   one place. Replaces the earlier plan for a file field in `defineSettings`.
   Plain HTML widgets get the same (Stoney, 2026-12-07: "plain HTML does not mean we cannot build it behind the
   scenes. Plain HTML is for the user. [...] The only thing that matters is how the user writes the code."). Normal
   web code works with project files: `<img src>`, `srcset`, `<link>`, `<script src>`, `import`, CSS `url()` and
   `@import` (one page builder, `Content/Widgets/Html/html-page.js`, run by the bot's build and the preview), and a
   path set from a script (`img.src = 'assets/qr.png'`, `new Audio('assets/ding.mp3')`, `fetch`), which the
   overlay SDK resolves while the page runs. `NomNomz.asset(path)` gives the link itself.
   Code from an outside address (`import 'https://...'`, `<script src="https://...">`) is refused in the preview and
   on save (Stoney, 2026-12-07: "I think it's better to only allow our own assets for the time being.").
   **Later, not now: S-CURATED-IMPORTS** — a curated set of libraries under a prefix, as `node:` does in Bun, in
   place of any random URL.
5. **S-SETTINGS-VALUES** — one definition that is also the values. Stoney, verbatim: 2026-12-06 "Can we use that
   define settings methods or function also as a return type for the actual values? So it becomes both a
   declaration for the form and the actual value object that is fully typed. Basically how vue prop definitions
   work"; 2026-12-07 "i think the config input is too complicated and should be made easier, any ideas?" and, on
   Feather Alert, "here i have the old as any and also 2 definitions, so please clean it all up".
   `const settings = NomNomz.defineSettings({ rainbow: true, speed: field.number(5, { min: 1, max: 10 }) })`.
   - The property name is the key. A plain value gives the control, the type and the default: true/false, number,
     text, list of texts. A plain nested object is a group, typed to its last value.
   - A `field.<kind>(default, options)` call gives what a plain value cannot: a label, help, a section, limits,
     choices, a color, a picker. The server reads these calls from the code and never runs them.
   - The returned object is Vue reactive in an overlay, so no widget keeps its own `cfg` or calls `onSettings` to
     fill one. Saved values and keys stay.
   - The preview answers `data.storage(key)` with the channel's real value (Stoney, 2026-12-07: "my feather widget
     also does not display anything": live it works, the preview had no holder to show).
   - An event the streamer's own script sends (`feather.show`) has no example, so Fire sent `{}` and Feather Alert
     drew nothing (Stoney, 2026-12-07, a screenshot of three fired events and an empty preview). The bot keeps the
     last real data of each own event a widget received, and Fire sends that. Until one was sent, Fire says the
     event has no example data and opens its data tab. Feather Alert gets its three examples as `events/*.json`.
   - The SDK panel shows a setting with its real type, not "unknown".
   - His 6 custom widgets move over: no `as any`, no second definition, no AGPL line.
6. **S-SETTINGS-BUILTIN** — Stoney, 2026-12-07, verbatim: "please also convert the system widgets to the new code
   syntax". All 26 (25 in `Assets/`, plus `Bundles/chat_overlay`) declare their settings with `defineSettings` in
   their own code, in place of `WidgetSettingsSchemaProvider.FieldsFor`, and read the returned values in place of
   their own `cfg`. The declaration first needs translated words (en and nl keys), `showWhen`, and the shared theme
   and layout fields. Every form keeps the same fields, defaults and words, proven by comparing the old and new
   schema of each widget.
   Stoney, 2026-12-07, verbatim: "system widgets need to account for the budget constraints for the subscription.
   so its best to keep them in one file". So a system widget is one `.vue` file that holds its form, code, drawing
   and styles. It adds no image or sound to the channel (`channel_asset_storage_bytes`, 25 MB on hosted_free) and
   no bot script (`sandbox_exec_ms`, 0 on hosted_free).
   Stoney, 2026-12-07, verbatim: "please structure them in a way that is clean and organized". Every file has the
   same order: imports, settings, types, state, computed values, functions (one job each), event handlers, start
   and stop; then the template; then the styles. One short comment at the top says what the widget shows. A test guards this for every catalogue entry. The 25 in
   `Assets/` are one file each today; `Bundles/chat_overlay` is seven files, is in no gallery row, and folds into
   one file in the same slice.
7. **S-EDITOR-LINT** — Stoney, 2026-12-07, verbatim: "can we also add semicolon linter?" and "can we just apply all
   the strict rules, to make it easier than me nitpicking manually hahah". The editor runs his published
   `@nomercy-entertainment/strict-typescript` rules on every `.vue`, `.ts` and `.js` file, so no rule is copied here.
   - ESLint's browser build (`eslint/universal`) runs in its own worker, loaded after the editor opens. The build
     reads the rule list from `strict({ vue: true, typeChecked: false })`, which itself only runs in Node.
   - A broken rule is a warning: it never stops a save. One quick fix per warning, and one that fixes the whole file.
   - A "Strict rules" switch in the editor settings, on by default.
   - Off for widget files: `vue/multi-word-component-names` (the entry is always `index.vue`).
   - Measured on Feather Alert, 2026-12-07: 284 warnings, 159 of them semicolons; the automatic fix leaves 27 (names
     of one letter, `any`, long lines).
   - The system widgets (item 6) pass the same rules, held by a test.
