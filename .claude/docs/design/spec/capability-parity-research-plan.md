# Research plan: one capability, the same on every surface

Status (2026-11-28): R0, R1 done. R2 pilot drafts for 5 domains. R3 first pass and vendor checks for Twitch, OBS, Spotify, Kick, YouTube, Discord, X, VTS (partly). R4 first pass counts. R5 traces for 2 capabilities. R6 settlement and no-key routes read. R7 to R9 proposal written. Waiting for Stoney's gates. Work files: `capability-ledger/`. Saved 2026-11-28 against `master` 4106500a5.

## 1. The request (Stoney, verbatim)

2026-11-28:

> please give me a full research plan for aligning the api, socket, eventsub, webhooks, overlay, code
> scripts and pipeline actions and SDK to expose ALL features available to a user for any method and
> origin so one action for a getter or setter is the same across all options and correctly organized
> and inventorized.

2026-11-28, follow-up:

> i want to be able to reach the full api from code files and overlays, just like the full event system.
> the same goes for the pipeline editor, everyuser surface should expose every feature we have, does
> that make sense

How this plan applies it:

- **User surfaces** (code files, overlays, pipeline editor, dashboard, external API, Stream Deck,
  chat) expose every feature. This includes reads, not only actions.
- **The event system is the model.** A new feature appears on these surfaces from its one definition,
  with no per-surface work. This is a requirement for the R8 design.
- A feature is limited only by the caller's permission, never by the surface. On a user surface,
  "withheld" is not an allowed state. "Not possible" needs one of the fixed reasons in section 6.
- Surfaces that only bring data in or send it out (EventSub, platform ingest, webhooks) are checked
  for completeness in their own direction.

2026-11-28, follow-up 2:

> also expose every feature that is missing its arguments, autocompletes and dropdowns

How this plan applies it: a feature counts as exposed only when **every argument** is there, and each
argument that has a known set of choices offers them: a **dropdown** in forms and **autocomplete**
where text is typed. This holds on every user surface. A bare text box or a bare `string` for such an
argument is a gap, even if the feature "works". Section 6a defines the check.

2026-11-28: "yes, save it and run the whole job" (approval to save this plan and run R0 to R9).

Earlier decisions that still bind:

- 2026-10-13: "every action must be reachable form any place if the user desires this, that is why we
  have an SDK, it must all be exposed everywhere a user can create actions and reactions"
  (`spec/action-reach.md`).
- 2026-10-13: "why are we asking? this is just a normal IAM permission or user role"
  (about critical actions, same file).
- 2026-10-28 (summary, memory `sdk-one-catalogue-all-surfaces`): one domain-grouped catalogue feeds
  the script SDK, pipeline actions and the external API. Strict Discord.js-style typing. Drop the
  `nnz` root. Migrate saved scripts, no legacy aliases. Docs are generated from source. Everything
  about a user is under `user`, time under `time`, widget under `widget`, reward under `reward`.

## 2. Goal and end result

The research ends with these. It changes no product behavior.

1. **Inventory:** every capability, in one machine-readable ledger, with zero unmapped surface entries.
2. **Matrix:** for each capability, what each surface does today.
3. **Difference list:** where the same capability behaves differently.
4. **Names:** one domain tree and one naming rule.
5. **Design:** how one definition feeds every surface, proven on one domain.
6. **Slices:** the build order, a parity test and a migration plan.

## 3. Words used

- **Capability:** one thing, defined once. Three kinds:
  - **get:** read state. No side effect.
  - **do:** change state or cause an effect (a setter or an action).
  - **event:** the bot tells you something happened.
- **Surface:** a way in or out (section 5).
- **Origin:** three separate things. Each gets its own column.
  - Where the call starts (dashboard, chat, script, widget, timer, webhook, Stream Deck).
  - Which platform it is about (Twitch, Kick, YouTube, X, none).
  - Who calls (viewer, VIP, moderator, broadcaster, platform admin, API token, widget).
- **Plumbing:** a route or message that is not a user feature (health, OAuth callback, ack).
- **Same:** equal on all ten points in phase R5.

## 4. Where it stands

### 4.1 Rough counts, taken 2026-11-28

These come from text search and the OpenAPI file. They size the work. They are not the inventory.
Phase R1 replaces them.

| Item | Count | How counted | Weakness |
|---|---|---|---|
| Controller files | 138 | files `*Controller.cs` | includes plumbing |
| REST operations | 982 on 794 paths | `server/openapi/v1.json` | at least `/api/v1/overlay/images` is missing |
| By verb | GET 459, POST 321, PUT 94, DELETE 88, PATCH 20 | same | a verb does not prove get or do |
| SignalR hubs | 4 (dashboard, overlay, obs, admin) | `MapHub` | methods and pushed messages not counted |
| Pipeline actions | 103 declaring lines; 110 measured 2026-10-13 | text search; spec | the two disagree. Not resolved |
| Pipeline conditions | not known | text search found 3; not trusted | |
| Script grant keys | 27 text literals | `ScriptCapabilityBroker.cs` | `actions.invoke:<type>` adds more at run time |
| Automation API routes | 20, includes pairing | `AutomationDataController.cs` | other automation controllers not counted |
| Domain events | about 257 | regex on `: DomainEventBase` | indirect inheritance missed |
| EventSub files | 61 | file names | topics not counted |
| Application service interfaces | 227 | `public interface I*Service` | not all are user features |
| Overlay SDK calls, template helpers, triggers, chat built-ins, webhooks, Stream Deck keys | not counted | | |

### 4.2 Earlier work (reuse it, do not redo it)

| Source | What it gives | State |
|---|---|---|
| `spec/dev-platform.md` | event catalog reflected from C# events; SDK types generated | the spec says phases 1-4 built, 5-6 open. Not re-checked |
| `spec/action-reach.md` | reach of actions per surface, defects D1-D4, parity test, slices S-REACH-* | measured 2026-10-13 |
| `spec/automation-api.md` | external REST and WebSocket design | its banner says the expose-all event stream is not built |
| `spec/webhooks.md`, `spec/widget-sdk.md`, `spec/custom-code.md` | per-surface contracts | not re-read |
| `spec/twitch-helix.md`, `spec/twitch-eventsub.md` | vendor coverage | not re-read |
| `spec/template-helpers-catalog.md`, `spec/custom-events.md`, `spec/stream-deck.md` | more surfaces | not re-read |
| `Infrastructure/DevPlatform/` | working reflection and type writers (`EventCatalog`, `SdkReflection`, `ActionParamsTypeWriter`) | in code |

### 4.3 Problems already visible

Checked 2026-11-28. R0 confirms each one in full.

- **Confirmed:** `ActionSurfaceParityTests` does not exist in `*.cs` or `*.md` outside `.claude/`.
- **Confirmed:** `OwnerActionService.cs:37` still uses one constant permission, `pipelines:write`
  (defect D3).
- **Corrected:** no `S-REACH-*` slice is in the execution plan. `S-AUTOMATION-EXPOSE-ALL` is
  (line 2791). R9 reconciles that slice and creates the reach slices.
- **Confirmed:** `SdkRuntimeSurface.cs` still declares `Nnz*` types (from line 45), although the
  10-28 decision drops `nnz`.
- **Two rules conflict.** `dev-platform.md` §3.2 says a `critical` capability is never exposed to
  scripts. The 10-13 rule says critical actions are normal IAM permissions on every surface.
  Recommendation: the newer owner rule wins. R6 corrects the spec.

## 5. The surfaces (the columns)

The list is itself checked in R0. A surface found later is added, and earlier domains are re-run.

| # | Surface | Direction |
|---|---|---|
| 1 | Dashboard REST API | in |
| 2 | Automation REST | in |
| 3 | Automation WebSocket | in and out |
| 4 | SignalR dashboard hub | in and out |
| 5 | SignalR overlay hub | in and out |
| 6 | SignalR OBS relay and admin hubs | in and out |
| 7 | Twitch EventSub | in |
| 8 | Other platform ingest (Kick webhooks and chat, YouTube, X) | in |
| 9 | Inbound webhooks and supporter providers | in |
| 10 | Outbound webhooks | out |
| 11 | Pipeline actions | in |
| 12 | Pipeline conditions | read |
| 13 | Pipeline triggers (commands, event responses, rewards, timers, schedules, webhooks, voice) | out |
| 14 | Template variables and helpers | read |
| 15 | Script SDK (Jint and Wasmtime) | in and out |
| 16 | Widget and overlay SDK | in and out |
| 17 | Chat built-in commands | in |
| 18 | Stream Deck | in and out |
| 19 | Discord interactions and notices | in and out |
| 20 | Dashboard screens (UI) | in and out |
| 21 | Public pages and public API (song requests, scoreboards, viewer pages) | in and out |

OBS and VTube Studio are targets of capabilities. R2 lists them as domains.

R0 found surfaces outside the 21 (`capability-ledger/R9-slice-list.md`, "Surfaces beyond the 21"). They join the list:

| # | Surface | Direction |
|---|---|---|
| 22 | Custom data sources (poll, socket, push ingest) | in |
| 23 | Direct OBS connection and bridge host (extends 6) | in and out |
| 24 | Voice trigger report and listener page (input for 13) | in |
| 25 | Overlay delivery and identity endpoints (`overlay/ticket`, host, theme, runtime) | in and out |
| 26 | Federation and marketplace management routes (belong to 1) | in |

Plumbing, not columns: Stripe billing webhook, OAuth relay, host entries (mDNS, tray, IPC dev mode), minimal APIs in `Program.cs` (health, OpenAPI, landing). Each carries a reason in R2.

## 6. The ledger

One row per capability. Data lives in files, and a script builds the readable pages.

Location: `.claude/docs/design/capability-ledger/`, one file per domain.

| Field | Content |
|---|---|
| id | `domain.noun.verb`, for example `reward.price.set` |
| kind | get, do, event |
| owner service | the one application method that does the work |
| input / output | field names, types, optional or required, defaults |
| permission | IAM action key, lowest role, danger tier |
| needs | viewer, chat message, redemption, pipeline run, live stream, connected OBS |
| platforms | per platform: works, vendor cannot, not built |
| side effects | events sent, writes, chat output, vendor calls |
| limits | rate limit, cooldown, plan limit, vendor quota |
| data class | normal, personal data, secret |
| surfaces | per column: state, entry name, file and line |

Allowed surface states:

| State | Meaning |
|---|---|
| same | present and equal to the owner behavior |
| differs | present, with a difference. Link to the difference row |
| missing | should be there and is not |
| not possible | the surface cannot do it. A reason from the fixed list is required |
| withheld | possible, and left out on purpose. Needs an owner decision. Not allowed on a user surface (section 1) |

Fixed reasons for "not possible": wrong direction; needed context cannot exist there; would send a
secret to untrusted code; vendor does not offer it.

The default is **expose**. "Hard", "rare" and "risky" are not reasons. Risk is handled by permission.

## 6a. Arguments, dropdowns and autocomplete

### What exists (seen 2026-11-28)

- `PipelineActionFieldKind` (`Application/Abstractions/Pipeline/PipelineActionFieldDescriptor.cs`)
  has 53 field kinds, such as reward, OBS scene, voice and Twitch user.
- `IPipelineOptionProvider` returns a channel's choices with search, or the one saved value. A text
  search found 40 implementing lines. Which kinds have no provider is not checked.
- `ActionParamsTypeWriter.cs` types fixed enums as their values and key-value maps as records. **Every
  other kind becomes plain `string` or `string[]`** in the generated action types. Whether the code
  editor adds choices some other way is not checked.
- Conditions, triggers, template variables, widget settings and API inputs are not checked.

### Extra ledger rows: one per argument

| Field | Content |
|---|---|
| argument | name, type, required or optional, default, limits, repeatable, label and help text |
| value kind | free text, number, yes/no, fixed list, channel resource, vendor resource, template text |
| option source | the one provider for that kind |
| depends on | another argument that filters the choices (scene before scene item) |
| per surface | present?, control or completion shown, choices source, saved-value label |

### Rules to check

1. Every input the owner service or the vendor accepts is an argument, or has a written reason.
   Look for options that are hardcoded, silently defaulted or only reachable in raw data.
2. A fixed list or resource is never free text where a user can pick.
3. All surfaces use the same option source for a kind.
4. Dropdowns and autocomplete show names people know, and save a stable id.
5. Dependent choices filter correctly and reset when the parent changes.
6. Large lists search and page.
7. Defined states: loading, empty, not connected, no permission, vendor down, saved item deleted.
   A saved value is never silently lost.
8. A dynamic value (a variable or template) can still be entered where the argument allows it.
9. Choices respect the caller's permission and channel.
10. A new item appears without a manual reload.

### Per surface

| Surface | What "exposed" means |
|---|---|
| Pipeline editor (actions, conditions, triggers) | the right control for every argument |
| Dashboard forms and widget settings | same controls and same option source |
| Code editor, script and widget code | argument names and types complete as you type, with docs; the channel's own choices complete inside the quotes |
| Template text | variables, helpers and their arguments complete |
| Running scripts and widgets | a call that returns the choices for any argument |
| External API and automation | a schema per capability, and an endpoint that returns the choices |
| Stream Deck | the key's settings use the same choices |
| Chat commands | where choices cannot be shown: usage help, name matching, and a clear error that names valid values |

### Where each phase covers it

- **R1** extracts every argument and every option provider.
- **R2** gives every argument a value kind and option source.
- **R3** compares arguments with the vendor docs, so optional vendor settings are not lost.
- **R4** marks each argument per surface. A feature with a missing argument or missing choices is
  `differs`, never `same`.
- **R8** must generate controls and completion from the one definition, and show how the code editor
  gets a channel's live choices.
- **R9** parity test fails on an argument with no kind, a pickable kind with no option source, or a
  surface that drops either.

**Check:** zero arguments without a value kind. Zero pickable kinds without an option source or a
listed gap.

## 7. Phases

Each phase has a check that a script can run. A phase is done when its check passes.

### R0. Baseline

1. Record the commit. Later phases re-run extractors when `master` moves.
2. Read every source in 4.2 in full. Mark each claim built, not built or changed, with file and line.
3. Confirm the problems in 4.3.
4. Confirm the surface list. Search for entry points not in section 5.
5. Collect the owner's words on this topic from specs, memory and Grimoira.

**Output:** prior-art ledger. **Check:** N of N sources have a verdict.

### R1. Extract every surface by script

Text search is not enough. Each extractor reads the built application.

| Surface | Source of truth |
|---|---|
| REST, automation, public | ASP.NET endpoint data source, compared with OpenAPI. Report differences |
| Hubs | reflection over hub methods and client interfaces |
| Actions, conditions, triggers, template helpers, chat built-ins | the real DI container and its registries |
| Script SDK | capability broker, host bridge, runtime surface, generated types. Report any that disagree |
| Widget SDK | the served overlay SDK script run in a browser engine, compared with generated types |
| Events | reflection over all domain event types |
| EventSub, inbound, outbound webhooks | subscription registry, adapter registry, event catalogue |
| Stream Deck | the plugin manifest and the pairing action list |
| Dashboard | the typed API client calls and hub subscriptions in `dashboard/src` |

Extractors live in a test project, so they run in CI later. They use no Roslyn.

**Output:** one raw list per surface. **Check:** each count is reconciled with a second method, and
every difference has an explanation.

### R2. Build the capability model

1. **Pilot first:** do R2, R4 and R5 on `reward`. It touches REST, EventSub, pipelines, scripts and
   chat. Fix the row format. Show Stoney the result before the other domains.
2. Seed domains from the code folders and the 10-28 examples (`user`, `time`, `widget`, `reward`).
3. Map every raw entry to exactly one of: a capability, a part of a capability, or plumbing with a
   reason.
4. Also walk the other way: list what a user can do in each dashboard screen, chat command and
   service interface. This finds features that no API exposes.
5. Record duplicates: two entries doing one job, and one entry doing two jobs.

**Output:** ledger, domain by domain. **Check:** unmapped raw entries = 0. No two ids share one owner
method without a written reason.

### R3. Compare with the outside APIs

The project rule is full external API coverage.

1. For Twitch Helix, Twitch EventSub, Kick, YouTube, X, Spotify, Discord, OBS WebSocket and VTube
   Studio: read the **live** vendor docs. Record URL and date.
2. List every method and event.
3. Link each one to a capability, or mark it a gap to build.
4. Mark beta and restricted ones. They stay in the list.
5. List each integration found in code that this list misses, and add it.

**Output:** vendor coverage ledger. **Check:** every vendor row is linked or marked a gap.

### R4. Fill the matrix

For every capability and every surface, set one state from section 6, with file and line.

Also check the three origin columns: where, platform, who.

**Output:** matrix, gap list, and a summary per domain and per surface.
**Check:** no empty cell. Every "not possible" has a fixed reason.

### R5. Prove "same"

Compare each present entry with the owner behavior on ten points:

1. Which service method runs. A second implementation is a defect.
2. Input names, types, defaults.
3. Validation.
4. Template and variable handling.
5. Permission check.
6. Caller context (who gets the credit, which message gets the reply).
7. Output shape.
8. Errors: code, message, translation.
9. Side effects: events, writes, chat output.
10. Limits, cooldowns, repeat-safety.

Method:

- Trace each entry to its service method.
- Where traces differ or are unclear, run the capability through each surface in tests and compare
  results and side effects.
- Events: compare name, fields, privacy filtering and delivery rules (order, retry, replay, missed
  events).

**Output:** difference list, each with severity and a failing scenario.
**Check:** every "same" cell names its proof: a shared trace or a test.

### R6. Permission, safety and privacy

Exposing everything makes this phase required, and it blocks the design.

1. Give every capability an IAM action key, role floor and danger tier. List missing keys.
2. Define the identity for each caller: user session, script, widget, overlay link, automation token,
   Stream Deck, webhook, chat user, timer.
3. Overlay links carry a token in a URL. List what that identity may do, and the grant a widget needs.
4. Mark personal data and secrets, and say which surfaces may receive them.
5. Set rate limits and loop protection (event causes action causes same event).
6. Check tenant separation for every new path.
7. Check vendor terms and quotas for newly exposed vendor calls.
8. Resolve the conflict in 4.3 and update the specs.
9. Separate platform-admin capabilities from channel capabilities.

**Output:** permission map and threat list per surface.
**Check:** zero capabilities without a key. Every high-risk path has a planned refusal test.

### R7. Names and organization

1. Domain tree, grouped by subject.
2. Verb list, small and fixed (`get`, `list`, `set`, `create`, `update`, `delete`, plus real verbs
   such as `ban` and `skip`).
3. One rule that turns an id into each surface name: REST route, socket message, script call, widget
   call, action type, event name, template variable, webhook event, Stream Deck key.
4. One set of shared types (`User`, `Reward`, `Track`) and one error list.
5. Plain labels for the pipeline editor. Users who do not program see words, not ids (Stoney raised
   this on 2026-10-28).
6. Old name to new name table for everything that users have saved.

**Output:** naming spec and name map. **Check:** the rule makes every name with no collision, or the
exception is listed. **Gate: Stoney approves the tree and names.**

### R8. Design and prove one source

Compare these options on the pilot domain:

| Option | Idea |
|---|---|
| A. Descriptor in code | each capability is declared once next to its service; surfaces are built from it by reflection |
| B. Hand-written adapters with a parity test | surfaces stay separate; tests force them to match |
| C. Mix | generic surfaces (script, widget, automation, pipeline, Stream Deck) come from the catalogue; typed REST routes stay and are checked by the parity test |

Starting recommendation: **C**. It extends the reflection code and the `action-reach` design that
exist, and it does not require replacing about 980 REST operations. The spike must confirm it.

The design must answer:

- How `ICommandAction` and the owner-action service fit.
- How get capabilities appear in pipelines (variables or a get step).
- How events reach every outward surface from one catalogue.
- How types and docs are generated.
- How versions and breaking changes work for third-party callers.
- How widgets declare the capabilities they use.
- Cost: startup time, script type size, editor speed.

The spike is throwaway code in a separate worktree. It does not merge.

**Output:** design spec and spike result. **Gate: Stoney approves the design.**

### R9. Turn results into work

1. **Parity test design:** CI fails when a capability lacks a surface state, a surface has an unmapped
   entry, or generated types and docs are stale. This keeps the inventory true.
2. **Migration plan** for saved pipelines, scripts, widgets, outbound webhook subscriptions,
   automation tokens and Stream Deck keys. Saved scripts are rewritten with no legacy aliases
   (10-28). Callers outside the bot cannot be rewritten, so list them and get Stoney's decision.
   Include backup, dry run and rollback. Widget ids never change.
3. **Slices:** vertical, one domain at a time, each with a done-when. Order: foundation and
   permissions, then pilot domain, then domains by user value and risk.
4. Add them to `SHORTCOMINGS-EXECUTION-PLAN.md`. Reconcile with S-AUTOMATION-EXPOSE-ALL, the reach
   slices from `action-reach.md` and the open SDK slices, so each job has one entry.
5. Plan user docs generated from source, one topic per page.

**Output:** slices in the queue. **Check:** every gap and difference maps to a slice or an owner
decision.

## 8. Order

```
R0 -> R1 -> R2 pilot (+ R4, R5 on reward) -> Stoney sees the pilot
                    |
                    +-> R2 other domains -> R4 -> R5
                    +-> R3 vendor coverage (can run beside R2)
R6 and R7 start after the pilot, finish after R5
R8 after R7 -> R9
```

## 9. How to run it

- Concurrency 2: the main session and one other worker.
- Scripts count and compare. Agents read and judge.
- One brief per domain. Check each brief with `brief-check.mjs`. Sonnet for readers. Stronger models
  only for R6 and R8.
- A script validates every ledger file: required fields, allowed states, file and line exist.
- The main session re-checks a sample of rows per domain against the code. One wrong row means the
  domain is checked again.
- Each domain is saved when it passes, so a stopped session can resume.
- A progress file shows N of M per phase and per domain.
- Research is read-only on the live box. Behavior tests run locally or in CI.
- `.gitignore` ignores `.claude/`. Commit ledger files with `git add -f`.
- Cost and time are not estimated here. Measure them on the pilot, then project from the R1 counts.

## 10. Decisions Stoney will be asked

| When | Question | Starting recommendation |
|---|---|---|
| after pilot | Is this row detail right? | decide from the real result |
| R4 | Any "withheld" rows outside the user surfaces | expose, protected by permission |
| R6 | How does an overlay get permission? | the widget lists what it uses; the streamer allows it once |
| R7 | Domain tree and names | approve from the pilot and tree |
| R8 | Option A, B or C | C |
| R9 | Outside callers of old names | decide from the list of real callers |

## 11. Risks

| Risk | Guard |
|---|---|
| The inventory goes stale while it is made | extractors re-run; parity test comes first in the build |
| "Exists" is mistaken for "same" | R5 needs proof per cell |
| Features with no API are missed | R2 step 4 walks from the user side |
| Widgets get too much power | R6 blocks R8 |
| The size stalls the work | pilot first; each domain is useful alone |
| Old specs are trusted | R0 checks each claim against code |

## 12. Done means

- Every extractor count equals mapped plus plumbing.
- Every capability has a state on all 21 surfaces and all three origin columns.
- Every vendor method and event is linked or listed as a gap.
- Every "same" has proof.
- Every capability has a permission key.
- Every argument is listed, with dropdown and autocomplete state per user surface (section 6a).
- Stoney approved the names and the design.
- Every gap and difference has a slice or a decision.
