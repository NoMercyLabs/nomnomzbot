# Capability ledger (R0 to R9, domains)

> Merged on 2026-12-13 from 72 files. Finished capability research, merged in file order. Each section below is the old file, unchanged, under a marker line with its old path and last change date. The last copy of each old file is in git at commit `bfb5d30f2`.

Sources:

- `design/spec/capability-parity-research-plan.md` (2026-11-28)
- `design/capability-ledger/R0-prior-art.md` (2026-11-28)
- `design/capability-ledger/R1-csharp-extract.md` (2026-11-28)
- `design/capability-ledger/R1-other-surfaces.md` (2026-11-28)
- `design/capability-ledger/R1-sdk-surfaces.md` (2026-11-28)
- `design/capability-ledger/R1b-code-editor.md` (2026-11-28)
- `design/capability-ledger/R1b-pickers-reach.md` (2026-11-28)
- `design/capability-ledger/R1b-pipeline-field-kinds.md` (2026-11-28)
- `design/capability-ledger/R1b-stream-deck.md` (2026-11-28)
- `design/capability-ledger/R2-domain-inventory.md` (2026-11-28)
- `design/capability-ledger/R2-rest-ledger.md` (2026-11-28)
- `design/capability-ledger/R2-reverse-map.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-discord-endpoints.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-discord-gateway.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-discord-permissions.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-discord-table.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-kick-endpoints.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-kick.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-obs-probe.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-obs-spotify.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-spotify-confirm.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-spotify-table.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-twitch.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-vts-confirm.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-vts-events.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-vts-x.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-x-confirm.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-x-discord-index.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-x-live-index.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-youtube-data-api.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-youtube-discord-confirm.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-youtube-discord.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-youtube-methods.md` (2026-11-28)
- `design/capability-ledger/R3-vendor-youtube-quota.md` (2026-11-28)
- `design/capability-ledger/R4-action-table.md` (2026-11-28)
- `design/capability-ledger/R4-action-to-route-first-pass.md` (2026-11-28)
- `design/capability-ledger/R4-matrix-by-domain.md` (2026-11-28)
- `design/capability-ledger/R5-trace-chat-send.md` (2026-11-28)
- `design/capability-ledger/R5-trace-currency-adjust.md` (2026-11-28)
- `design/capability-ledger/R5-trace-music-skip.md` (2026-11-28)
- `design/capability-ledger/R5-trace-obs-switch-scene.md` (2026-11-28)
- `design/capability-ledger/R5-trace-tts-speak.md` (2026-11-28)
- `design/capability-ledger/R6-join-action-checks.md` (2026-11-28)
- `design/capability-ledger/R6-join-actions.md` (2026-11-28)
- `design/capability-ledger/R6-join-fixed-script-grants.md` (2026-11-28)
- `design/capability-ledger/R6-join-obs-floors.md` (2026-11-28)
- `design/capability-ledger/R6-no-key-routes.md` (2026-11-28)
- `design/capability-ledger/R6-permission-first-cut.md` (2026-11-28)
- `design/capability-ledger/R6-permission-settlement.md` (2026-11-28)
- `design/capability-ledger/R6-script-reach-correction.md` (2026-11-29)
- `design/capability-ledger/R7-R9-proposal.md` (2026-11-28)
- `design/capability-ledger/R9-slice-list.md` (2026-11-28)
- `design/capability-ledger/domains/automation-content.md` (2026-11-28)
- `design/capability-ledger/domains/automation-webhooks-integrations.md` (2026-11-28)
- `design/capability-ledger/domains/billing.md` (2026-11-28)
- `design/capability-ledger/domains/chat.md` (2026-11-28)
- `design/capability-ledger/domains/community-stream-viewers.md` (2026-11-28)
- `design/capability-ledger/domains/discord.md` (2026-11-28)
- `design/capability-ledger/domains/economy.md` (2026-11-28)
- `design/capability-ledger/domains/giveaway.md` (2026-11-28)
- `design/capability-ledger/domains/identity-access.md` (2026-11-28)
- `design/capability-ledger/domains/moderation.md` (2026-11-28)
- `design/capability-ledger/domains/music.md` (2026-11-28)
- `design/capability-ledger/domains/obs.md` (2026-11-28)
- `design/capability-ledger/domains/picklist.md` (2026-11-28)
- `design/capability-ledger/domains/platform-admin-compliance.md` (2026-11-28)
- `design/capability-ledger/domains/quote.md` (2026-11-28)
- `design/capability-ledger/domains/remaining-small-domains.md` (2026-11-28)
- `design/capability-ledger/domains/reward.md` (2026-11-28)
- `design/capability-ledger/domains/timer.md` (2026-11-28)
- `design/capability-ledger/domains/tts.md` (2026-11-28)
- `design/capability-ledger/domains/widgets-overlay-sound.md` (2026-11-28)

<!-- merged-from: design/spec/capability-parity-research-plan.md | last change 2026-11-28 -->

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

R0 found surfaces outside the 21 (`capability-ledger/R0-prior-art.md`, "New surfaces"). They join the list:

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

---

<!-- merged-from: design/capability-ledger/R0-prior-art.md | last change 2026-11-28 -->

# R0 prior-art ledger

Phase R0 of `spec/capability-parity-research-plan.md`. Run 2026-11-28 on `master` 4106500a5 (working tree dirty; none of the cited code was touched). Scout: Explore (Sonnet). Arc re-checked 4 of its claims against the code: `declare const nnz` (`SdkRuntimeSurface.cs:245`), the flow-action refusal (`OwnerActionService.cs:174-178`), the 4 `MapHub` lines (`ApiSignalRExtensions.cs:90-93`) and the stale memory path. All 4 hold.

Paths: specs under `.claude/docs/design/spec/`, code under `server/src/`.

## Verdicts: 12 of 12 sources have a verdict

| # | Source | Claim | Verdict | Proof |
|---|---|---|---|---|
| 1 | dev-platform.md | Phases 1-4 built (event catalog, codegen) | built | `Infrastructure/DevPlatform/EventCatalog.cs:15-25` |
| | | `GET /sdk/types.d.ts`, `/sdk/event-catalog`, gated `sdk:read` | built | `Api/Controllers/V1/SdkController.cs:69,175` |
| | | Multi-file project routes | built | `CodeScriptsController.cs:104,118`; `WidgetsController.cs:254,401,426,447` |
| | | Only `vars.read`, `vars.write`, `args.get` unwired in host bridge | built (as stated) | `ScriptCapabilityBroker.cs:40-42`; no case in `ScriptHostBridge.cs` |
| | | `critical` capability never exposed to scripts | built, conflicts with the 10-13 rule | `ScriptCapabilityBroker.cs:37,113` |
| | | Phases 5-6 open | not built | no `games`/`fork`/`build` routes (control: `/clone` at `WidgetsController.cs:254`) |
| | | Zero hand-written types, root `nnz` | changed | `SdkRuntimeSurface.cs:245` `declare const nnz`; `NnzApi*` from line 45 |
| | | Automation stream on descriptors | built (as stated) | 4 files in `Infrastructure/AutomationApi/Events/` |
| 2 | action-reach.md | 110 actions | changed (about 109) | `ICommandAction` files; `DependencyInjection.cs:269`. R1 measures exactly |
| | | Engine reaches actions at `PipelineEngine.cs:847-868` | changed | now `Platform/Pipeline/PipelineEngine.cs:1008-1030` |
| | | Scripts: `actions.invoke` | built | `JintScriptExecutor.cs:193,214`; per-type grants `ScriptCapabilityBroker.cs:83-93` |
| | | Widgets: `OverlayHub.InvokeAction` | built | `Api/Hubs/OverlayHub.cs:472` |
| | | Automation API has 0 direct action calls | built (as stated) | `AutomationCommandService.cs:97` |
| | | Stream Deck 41 keys | changed | each manifest has 23 actions; 41 from `AutomationPairingService`/`StreamDeckActions`, not recounted |
| | | D1 trigger context lost | built (defect) | `OwnerActionService.cs:146-155` |
| | | D2 no template pass | built (defect) | no `ResolveTemplatedFieldsAsync` in `OwnerActionService.cs`; used at `PipelineEngine.cs:1023` |
| | | D3 one permission | built (defect) | `OwnerActionService.cs:37` |
| | | D4 flow actions outside a pipeline | changed (partly handled) | `OwnerActionService.cs:174-182` handles `Suspended` only; `break`, `continue`, `stop`, `return_value` unchecked |
| | | Design (`RequiredActionKey` on `ICommandAction`, `IActionLeafExecutor`) | not built | search: both names |
| | | Slices S-REACH-* | not built | 0 hits in the execution plan (control: `S-CUSTOMDATA-PUSH`) |
| 3 | automation-api.md | Expose-all stream not built | built (as stated) | S-AUTOMATION-EXPOSE-ALL at plan line 2791 |
| | | Data-plane REST | built, plus additions | `AutomationDataController.cs`: 19 HTTP routes (48-318) plus WebSocket `AutomationStreamEndpoint.cs:36`; `events/history` (`:138`) missing from the spec table |
| | | Token management plane | built | `AutomationTokensController.cs`, `AutomationPairingController.cs` |
| | | `IAutomationEventRegistry` reflects every event | not built | 4 descriptor files |
| 4 | webhooks.md | Shipped | built | `Infrastructure/Webhooks/`, `WebhookDeliveryWorker.cs` |
| | | 7 adapter kinds | built | `Domain/Webhooks/Enums/WebhookEnums.cs:22-31` |
| | | No `http_request` action | built | control: `send_webhook` at `SendWebhookAction.cs:35` |
| | | Kick and Stripe controllers separate | built | `KickWebhookController.cs`, `BillingWebhookController.cs` |
| 5 | widget-sdk.md | Package `@nomnomzbot/widget` | not built | 0 hits (control: `window.NomNomz`) |
| | | Author runtime | changed | global `window.NomNomz` at `/overlay/sdk.js`; `OverlaySdkController.cs:19,787-819` |
| 6 | custom-code.md | Jint only; Wasmtime exists, not registered | built | `DependencyInjection.cs:885`; `Wasmtime/WasmtimeScriptExecutor.cs` |
| | | Code-script routes | built | `CodeScriptsController.cs:49-258` |
| | | Capability catalogue | changed | about 27 keys plus `actions.invoke:<type>` (`ScriptCapabilityBroker.cs:40-80`) |
| 7 | twitch-helix.md | 26 sub-clients, conduits client registered | built | `ITwitchHelixClient.cs` (26 `I*Api`); `DependencyInjection.cs:1866` |
| | | `TwitchSubscribers` mirror table | not built (as stated) | spec line 21 |
| | | Per-process rate limiter | built (as stated) | spec line 28 |
| 8 | twitch-eventsub.md | One transport | built | `Platform/Eventing/WebSocketEventSubTransport.cs` |
| | | No conduit transport, webhook controller, signature verifier | built (as stated) | 0 hits (control: `WebSocketEventSubTransport`) |
| | | Kick webhook, YouTube polling, X Live not built | built | `KickWebhookController.cs`; `Chat/YouTube/*`; only a Twitter login provider |
| | | `EventSubSubscriptionRegistry` | not checked | name is not in the spec; R1 reads the real registry |
| 9 | template-helpers-catalog.md | 185 rows built, 1000+ is target | built (baseline) / not built (target) | `TemplateHelperRegistry.cs`: 175 rows plus 15 date forms (spec says 171 plus 14); 296 helper files, 30 providers |
| 10 | custom-events.md | Poll and socket ingress | built | `CustomDataPollHostedService.cs`, `CustomDataSocketHostedService.cs`, `CustomDataIngestService.cs:43` |
| | | Push ingress not built | changed (banner stale) | `EventHandlers/CustomDataPushBridge.cs:24,76`; plan line 2729 still lists S-CUSTOMDATA-PUSH |
| 11 | stream-deck.md | Client of the Automation API; 23 + 23 actions | built | `tools/streamdeck/{music,obs}/.../manifest.json` |
| | | Pair-code mint route | built | `AutomationPairingController.cs:43` |
| | | Generic "Run pipeline" key not built | not checked | plugin source not searched |
| 12 | DevPlatform/ (19 files) | Working reflection and type writers | built | `EventCatalog.cs`, `SdkReflection.cs`, `ActionParamsTypeWriter.cs`, `SdkRuntimeSurface.cs`, `TypeScriptDefinitionWriter.cs` |
| | | `ActionParamsTypeWriter` types all non-enum kinds as `string` | not checked | logic not read; R1/R2 read it |

Open sub-claims (for R1 to settle): `EventSubSubscriptionRegistry`, Stream Deck generic key, `ActionParamsTypeWriter` field kinds, code editor (Monaco or CodeMirror).

## Plan 4.3 confirmations

1. `ActionSurfaceParityTests` does not exist. Search over `*.cs`/`*.md` outside `.claude`, `node_modules`, `bin`, `obj`: 0 hits. Control: `TemplateHelperCoverageTests` found.
2. `OwnerActionService.cs:37` is `RequiredActionKey = "pipelines:write"`; IAM check at `:75`.
3. No `S-REACH-*` slice; `S-AUTOMATION-EXPOSE-ALL` exists.
4. `SdkRuntimeSurface.cs` still declares `Nnz*` and `nnz`.
5. Rule conflict is real: `ScriptCapabilityBroker.cs:37,113` and `dev-platform.md:190` versus the 10-13 owner rule. The newer owner rule wins; R6 corrects the spec and broker.

## New surfaces (not in the 21)

Control: `MapHub` found the 4 known hubs.

1. **Custom data sources** (poll, socket, push ingest): `CustomEvents/*`. Inbound; feeds `custom.<name>` events and variables. New row.
2. **Stripe billing webhook**: `BillingWebhookController.cs`. Probably plumbing; R2 decides.
3. **Direct OBS connection and bridge host**: `ObsBridgeHostController.cs` (`/obs-bridge`), `ObsDirectConnectionKeeper`. Extends row 6.
4. **Voice trigger report and listener page**: `VoiceTriggerReportController.cs`, `VoiceListenerPageController.cs`. Input for row 13.
5. **Public read-aloud API**: `ReadAloudController.cs`, anonymous. Row 21.
6. **Public stream playlist**: `StreamPlaylistController.cs`, anonymous. Row 21.
7. **Other anonymous controllers** (row 21): `PronounsController`, `WidgetGalleryController`, `SoundClipsController`, `AssetsController`, `InvitesController`, `LiveOpsController`, `OverlayImagesController`, `OverlayController`.
8. **Overlay delivery endpoints**: `OverlaySdkController`, `OverlayHostController`, `OverlayThemeController`, `OverlayVueRuntimeController`, `OverlayDropPackController`, `OverlayTicketController` (`POST overlay/ticket`, the overlay identity R6 must cover). Mostly plumbing.
9. **OAuth relay**: `OAuthRelayController.cs`. Plumbing.
10. **Federation and marketplace**: `FederationController`, `ChannelFederationController`, `MarketplaceController`. Management routes (row 1).
11. **Host entries**: `IpcDevModeController`, `IpcDevModeListenerService`, `MdnsAdvertiserHostedService`, `SystemTrayHostedService`. Plumbing.
12. **Minimal APIs in `Program.cs`**: health (`:661,694,699,715`), OpenAPI/Scalar (`:616-617`), favicon, landing, sitemap, robots. Plumbing.
13. **Background ingest** already in rows 8-9: Kick, YouTube, supporter poll and socket workers.
14. **Plugin entries**: none in the server (search `IPlugin`, `PluginLoader`, `AssemblyLoadContext`; control: `IHostedService`). Stream Deck plugins are row 18. `tools/player-lab` not examined.
15. **Discord**: `DiscordInteractionsController`, `DiscordOAuthController`, `DiscordNotificationDispatcher`. Row 19.

Hub methods and pushed messages are not counted yet. R1 does that.

## Owner words

- 2026-11-28 (plan section 1): "I want to be able to reach the full API from code files and overlays, just like the full event system. The same goes for the pipeline editor, every user surface should expose every feature we have, does that make sense?" / "Also expose every feature that is missing its arguments, autocompletes and dropdowns." / "Yes, save it and run the whole job."
- 2026-11-06 (`feedback-every-responder-offers-all-action-types`): "Why does this not have all the action types? I have asked you multiple times now to ensure that everything can respond with all action types. There are many things that do not have all action types, and playing an audio file is also an action, it should not need a special pipeline."
- 2026-10-28 (memory `sdk-one-catalogue-all-surfaces`, summary, not his exact words): one catalogue; `user`, `time`, `widget`, `reward` domains; migrate saved scripts; drop `nnz`; strict Discord.js-style typing; docs from source.
- 2026-10-26 (`template-helpers-catalog.md:3`): "Go for it, you may make it crazy to 1000+ but they have to be useful and nicely organized."
- 2026-10-17 (`feedback-field-parity-before-page-ships`): "Where is the custom prefix option? Are you sure you inventorized everything correctly? If you are missing something so trivial from the old UI, then the new UI is not going to be as useful even if it looks 100x better."
- 2026-10-13 (`feedback-every-action-reachable-everywhere`): "Every action must be reachable from any place if the user desires this. That is why we have an SDK. It must all be exposed everywhere a user can create actions and reactions." / "Everything should always be available across all features like code scripts, overlays, chat and everywhere a user may want to trigger this."
- 2026-10-13 (`action-reach.md:73`): "Why are we asking? This is just a normal IAM permission or user role."
- 2026-09-25 (Grimoira recall): a priority on admin and management, "editing code and getting visual code style help and guidance through using the SDK and everything".
- 2026-08-24 (`code-editor-vscode-web-real-sdk`, summary): a real, fully typed SDK for the code editor with real official example payloads, no fake stubs.
- 2026-07-04 (`external-api-full-management-coverage`): "Everything a user can do from a REST API endpoint on any external service we integrate, we let them manage with the bot." Hardened: a missing method or event is added, nothing is removed.
- 2026-06-22 (Grimoira recall): "Does the API expose every screen for the user, moderator and broadcaster? And for every type of view? With every type of action sanitized, gated and protected?"

## Findings for the plan

- Count drift for R1: actions about 109 (not 110); automation routes 19 HTTP plus 1 WebSocket; helper rows about 190.
- Spec and memory disagree on the code editor (CodeMirror 6 in `dev-platform.md` §9, Monaco in memory 2026-08-24). `dashboard/package.json` has neither by grep. Unsettled; R1 reads the dashboard source.
- Fixed in memory: the stale plan path in `sdk-one-catalogue-all-surfaces`.

---

<!-- merged-from: design/capability-ledger/R1-csharp-extract.md | last change 2026-11-28 -->

# R1 result (C# part): raw surface lists

Built 2026-11-28. Code: `server/tests/NomNomzBot.Api.Tests/Capability/` (commit 4678cec3b, merged in 966fc80cc).
Regenerate the full dump:
`NNZ_CAPABILITY_RAW_DIR=<folder outside the repo> dotnet test server/tests/NomNomzBot.Api.Tests --filter "FullyQualifiedName~CapabilityRawExtractTests"`
Without the variable the tests return early.
Checked by Arc: second run gave 12 of 12 passed and a byte-identical dump (`diff -rq` empty).
Only `counts.json` and `rest-vs-openapi.json` are kept here (`raw/`). The rest is 1.7 MB and regenerable.

| List | Count | Second method | Result |
|---|---|---|---|
| rest | 996 | controller reflection, 996 | agree |
| hubs | 75 | 4 hubs and 4 client interfaces, 75 | agree |
| events | 257 | IDomainEvent scan, 257 | agree |
| actions | 126 | 127 | differs: `CapturingCommandAction` is not registered on purpose |
| conditions and triggers | 93 | 93 | agree (3 conditions, 57 trigger-named types, 33 engine callers) |
| option providers | 53 kinds, 47 providers | enum size minus served kinds | agree |
| helpers | 912 | 912 | agree |
| builtin commands | 42 | 42 | agree |
| script grants | 153 | 153 | agree (27 fixed, 126 `actions.invoke:<type>`) |
| webhooks and EventSub | 175 | 174 | differs: `channel.raid.outgoing` has a startup entry but no translator |

## Findings for R4 and later
- REST has 996 routes. OpenAPI has 982 operations. 14 routes are in REST only, 0 in OpenAPI only.
  Missing from OpenAPI: `/api/v1/public/read-aloud` (GET, POST), the playlist m3u8 route, `/api/v{}/overlay/images`, and the `/overlay*`, `/obs-bridge`, `/voice-listener` routes.
- Option providers: 6 kinds have no provider (Text, Number, Boolean, Enum, ResourceId, KeyValueMap). The first three plus Enum need none by nature. ResourceId and KeyValueMap need a closer look in R6a.
- Script grants: 3 keys have no bridge handler: `vars.read`, `vars.write`, `args.get`. Positive control: `chat.send` maps to `SendChat`.
- R0 open claim settled: `EventSubSubscriptionRegistry` does not exist. Search: type names containing "SubscriptionRegistry" in the 4 product assemblies, 0 hits. Positive control: "TranslatorRegistry" finds `IEventSubTranslatorRegistry`.
  Real sources: `BotLifecycleService` startup arrays (75 types) and the translators (74).
- There is no trigger registry. `PipelineTrigger.Kind` is a free string. This is a gap for dropdowns.
- Not extractable from the model: built-in command aliases and arguments, template helper arguments (beyond `LazyArguments`), action field defaults.
- `ActionSurfaceParityTests` is still not built (R9).

## Not done in R1 yet
Dashboard typed-client calls and hub subscriptions, Stream Deck manifests, overlay SDK script, script SDK types, the code editor check (CodeMirror 6 or Monaco).

---

<!-- merged-from: design/capability-ledger/R1-other-surfaces.md | last change 2026-11-28 -->

# R1 result (non-C# part, first pass)

Checked 2026-11-28 against master f276d3a39.

| Surface | Fact | How counted |
|---|---|---|
| Dashboard typed client | 126 `.ts` files in `dashboard/src/api/` | `ls dashboard/src/api/*.ts \| wc -l` |
| Dashboard schema | 796 path keys in `schema.d.ts` (REST list has 996 routes, OpenAPI 982 operations) | `grep -cE '^    "/'` |
| Stream Deck | 2 plugins (music, obs), 23 actions each | `node` over both `manifest.json` `Actions` arrays |
| Code editor | `dashboard/package.json` has no Monaco, CodeMirror, Prism or highlight dependency. `CodeEditor.vue` talks through `useEditorBridge`. | grep of package.json (0 hits); import block of `CodeEditor.vue:20-33` |

## Settles the R0 open claim
The code editor is not Monaco and not a dashboard-owned CodeMirror. It is a bridge component (`useEditorBridge`).
Which engine sits behind the bridge is not yet traced. Trace it in R1b.

## R1b result (2026-11-28, script over `server/openapi/v1.json` and `dashboard/src/api`)
- OpenAPI: 796 paths, 984 verb entries (get, post, put, patch, delete). The C# dump counted 982 operations; the 2-entry gap is a counting difference to settle in R4.
- `schema.d.ts` holds the same 796 paths: 0 only in OpenAPI, 0 only in the schema. The generated client has no drift.
- The 126 client files carry 539 distinct literal `/api/...` paths. Template-built paths are not counted, so this is a lower bound.
  Up to 257 of 796 paths have no literal use in the client. R4 must classify each as used through a template, admin-only, or not exposed in the dashboard.

## Still open for R1b
- Per-file list of dashboard client calls and hub subscriptions (126 files, not yet parsed).
- 796 schema paths against 982 OpenAPI operations: the difference needs a script, since one path holds several verbs.
- Generic Stream Deck key, and how the 46 actions map to capabilities (`StreamDeckActions.cs`, `streamDeckActions.ts`).
- Overlay SDK served script compared with generated types (run in a browser engine).
- Script SDK compared with `SdkRuntimeSurface` types.

---

<!-- merged-from: design/capability-ledger/R1-sdk-surfaces.md | last change 2026-11-28 -->

# R1c result: script SDK and overlay SDK (read from source)

Checked 2026-11-28 against master b5d30449f. Source: `Infrastructure/DevPlatform/SdkRuntimeSurface.cs` (generated types) and the R1 dump `script-grants.json`.

## Script SDK (Jint and Wasmtime)
- Declared roots: `nnz` (`:245`, to be dropped by the 10-28 decision), `bot` (`:720`), `console` (`:758`).
- Fixed grant keys: 27. By area:
  `vars.read|write`, `args.get`, `user.get|lookup`, `chat.send|reply`, `music.queue|nowPlaying`, `economy.read`, `http.fetch`,
  `storage.get|set|delete|list`, `tts.speak|speakSequence`, `widget.emit`, `reward.get|update`, `stats.viewer|stream`,
  `template.render`, `tts.voice.get|set|list`, `schedule.pipeline`.
- Dynamic keys: 126 `actions.invoke:<type>`, one per registered pipeline action.
- Reach: 153 keys against 996 REST routes. Every pipeline action is reachable, so the script SDK is only as complete as the 126 actions.
  A read (getter) that has no pipeline action is not reachable from a script. The pilot shows this for reward lists and redemption lists.
- 3 keys have no bridge handler: `vars.read`, `vars.write`, `args.get` (R1 dump).

## Overlay SDK (`NomNomz`)
- Events: all domain events through `AppendEventMethods` (typed `NnzWidgetEventMap`).
- Actions: `actions.invoke(actionType, params, variables)` for any action type (the 126), run as the channel owner within the owner's permissions. Plus `actions.claim(key)`.
- Reads (`NnzOverlayData`, 6): `nowPlaying`, `queue`, `storage`, `streamStats`, `dropPack`, `dropArt`. Plus `spotify.playbackToken`, `template.render`, `widget.id|name`, `settings`, `onSettings`, `defineSettings`, `image`, `reportError`, `reportYouTubePlayerState`, `reportMediaSharePlayerState`.
- Reach: 6 data getters against the many REST getters. The overlay cannot read a reward list, a command list, a viewer, or a timer list unless a pipeline action returns it.

## Result for R4
- Script and overlay share one reach rule: pipeline actions. The way to "full API from code files and overlays" is to make every getter and setter a capability that both an action and an SDK member come from (the plan's option C).
- The overlay has a separate read set (6) that differs from the script grants (`user.get`, `stats.*`, `economy.read`, `music.nowPlaying`). R5 point 2 and 7 must compare their output shapes.

---

<!-- merged-from: design/capability-ledger/R1b-code-editor.md | last change 2026-11-28 -->

# R1b: what sits behind `useEditorBridge`

Checked 2026-11-28. Sources: `dashboard/src/composables/useEditorBridge.ts` (378 lines), `dashboard/src/api/codeScripts.ts`.

- `useEditorBridge` is the host side of a server-served editor page (`/editor/index.html`, owned by the server's `editor.js`, `useEditorBridge.ts:12-15`). It is a postMessage bridge (origin-checked, `:120-122`, `:339-340`): the page sends requests and the host answers each with one reply. It is a port of the Compose host protocol.
- Users of the bridge: `api/codeScripts.ts`, `api/widgetCode.ts`, `components/layout/CodeEditor.vue`, three admin payload editors (content, script, widget).
- The editor gets its script SDK typings from `GET /api/v{version}/sdk/types.d.ts` (`codeScripts.ts:381-382`). That is the generated surface (`SdkRuntimeSurface`, `ActionParamsTypeWriter`) from R1c.
- Consequence for R4: the editor autocomplete is exactly as complete as that generated file. The R0 claim stands: kinds without a provider (Text, Number, Boolean, Enum, ResourceId, KeyValueMap) and non-enum kinds typed as `string` give no choices. Fixing the generator fixes the editor, with no dashboard change.
- Checked: `Assets/editor/editor.js` (90841 bytes) has 2 `addExtraLib` calls, 1 `setCompilerOptions`, and no `registerCompletionItemProvider`. So all completion comes from TypeScript typings fed to Monaco. There is no custom provider for dropdown values (reward names, scene names, command names). A typed literal union in the generated types is the only way to offer choices.

---

<!-- merged-from: design/capability-ledger/R1b-pickers-reach.md | last change 2026-11-28 -->

# R1b: who can use the pickers (dropdown and autocomplete sources)

Checked 2026-11-28. Reads: `find server/src -name "*OptionProvider.cs"` (49 files), Grep of `pipeline-options|PipelineOptions|optionsFor` over `server/src` outside the providers' own folder (1 file), Grep of `pipelines/options` over `server/src` and `dashboard/src` (controller, generated OpenAPI file, `dashboard/src/api/pipelines.ts`, `schema.d.ts`, one preview file), `PipelineOptionsController.cs:31,57`.

## Finding
- 49 option providers exist. They give the channel-data lists behind about 40 field kinds (R1b-pipeline-field-kinds.md): scenes, voices, tracks, quotes, pipelines, commands, events, webhooks, VTS requests and so on.
- One door reaches them: REST `GET api/v{version}/pipelines/options/{kind}` (`PipelineOptionsController.cs:57`). The only caller is the dashboard (`dashboard/src/api/pipelines.ts`).
- No script SDK, overlay SDK, Stream Deck or token surface calls it. No chat or SDK member exposes `options` (Grep hit only the controller).

## Meaning for the plan
- "Every feature gets its arguments, dropdowns and autocomplete" is true only in the dashboard action editor. A code script or overlay that calls `actions.invoke('obs_switch_scene', { scene })` gets no scene list and no check that the scene exists.
- Same gap shape as the permission gap: one surface has the full data, the others have none. The fix belongs in the capability catalogue (option C): each field names its picker kind once, and every surface can ask the catalogue for the options (typed `ctx.options(kind)` in the SDK, plus generated TypeScript types with the literal unions where the set is fixed).
- Permission: the options route needs a key per kind (a scene list needs `obs:scene:read`; a voice list needs none). Whether `PipelineOptionsController` checks a key per kind: not read (`?`).

## Not done
Per-kind key check. The 58 `Text` fields that should be pickers (the list is in R1b-pipeline-field-kinds.md; each needs a source read). Whether the SDK type file is generated from field descriptors (no sign of it in Grep).

---

<!-- merged-from: design/capability-ledger/R1b-pipeline-field-kinds.md | last change 2026-11-28 -->

# R1b: pipeline action field kinds (arguments, dropdowns, autocomplete)

Built 2026-11-28. Source: `Application/Abstractions/Pipeline/PipelineActionFieldDescriptor.cs` (enum `PipelineActionFieldKind`, 53 members, counted by script) and a Grep of `PipelineActionFieldKind\.\w+` over `server/src` (counts below are textual uses, so they include any mapping or test code in `src`; they are an upper bound for fields declared).

## Result
The pipeline editor is not blind. It has 53 field kinds, and about 40 of them are pickers fed by the channel's own data. Examples: `ObsScene` (6 uses), `TwitchUser` (11), `Giveaway` (6), `Voice` (5), `ViewerDataKey` (5), `MusicPlaylist` (5), `WebhookEndpoint` (4), `Script` (4), `Pipeline` (4), `StreamCategory` (3), `CommandName` (3), `EventName` (3), `Reward`, `TwitchReward`, `PickList`, `Quote`, `Pronoun`, `VtsHotkey`, `ObsHotkey`.
Plain kinds: `Text` 60 uses, `Number` 48, `Enum` 26, `Boolean` 22, `KeyValueMap` 5, `ResourceId` 6.

This corrects my earlier R1b note that the editor had no dropdown values. That note was about the code-script editor and the overlay SDK, not about pipeline actions. I did not re-check the script editor in this pass (`?`).

## What this means for the plan's "arguments, dropdowns and autocomplete" goal
1. **Pipeline side: mostly built.** The gap to find is the 60 `Text` fields (and 6 `ResourceId`): each one is either free text on purpose (a message) or a missing picker (an id typed by hand). Next check: list the 60 by action and field name, and judge each. Not done.
2. **Missing kinds follow the missing actions.** Every REST domain with no action (polls, predictions, schedule, community, moderation lists, analytics, spam, media share) also has no kind. When the action is added, its picker kind is part of the same slice. Kinds that already exist and can be reused: `TwitchUser`, `StreamCategory`, `Reward`, `CommandName`, `EventName`, `Pipeline`, `PipelineName`.
3. **One declaration site for the catalogue.** An action already carries `Fields` with kind, required, templated and a help key. This is the shape option C wants in the one capability catalogue. It supports extending `PipelineActionFieldDescriptor` as the shared argument descriptor, which follows the reuse-first rule, instead of inventing a second one. Decision belongs to R8 (Stoney's gate).
4. **Other surfaces do not read this descriptor.** Whether the script SDK, the overlay SDK and the Stream Deck use `Fields` to build types or dropdowns: not checked (`?`). The `sdk.get_types` and `sdk.get_event_catalog` routes suggest script types are generated from another source.

## The `Text` and `ResourceId` fields, listed (Grep with one line of context, 2026-11-28)
The Grep returned 53 declared `Text` fields across 41 action files, plus 7 hits that are not fields (the descriptor's own mapping, a validator, and comments). So the "60 uses" above is 53 fields. I judged each by field name only. I did not open the action bodies, so every "candidate" below is a lead, not a finding.

| group | fields | judgment |
|---|---|---|
| free text on purpose (messages, reasons, URLs, JSON) | `message` (announce, send_message, send_reply, send_whisper, playlist_add x2), `reason` (ban, timeout, song_ban, grant, deduct), `denied_message`, `text` (tts x2, stage), `template` (shoutout), `title` (stream info), `url` (submit_media, obs), `query` (song_request), `payload_json`, `request_data`, `requests`, `args`, `data`, `segments` | correct as Text. Only message-like fields need the variable and template autocomplete the editor may already give (`Templated` flag exists; not checked which are templated). |
| names of variables or tokens, a reference to something earlier in the pipeline | `target_variable` x6 (permit, unpermit, whitelist x2, tts voice assign x2), `set_var`, `variable`, `name` (set_variable), `dedupe_key` x2, `handle` x2 (sound), `scene_token` x2, `message_id` | candidate for one new kind, `VariableName`, fed by the variables the pipeline defines so far. 15 fields. |
| closed or catalogued values typed by hand | OBS `request_type` x2 and `vendor` (raw requests; R3 counted 149 vendor requests, 86 with no wrapper), TTS `provider`, `share`, `rate`, stream `tags`, stage `color`, media `value`, `requester` (song_clear_requester) | candidates: `ObsRequestType` and `ObsVendor` (a `VtsRequestType` kind already exists, so the pattern is proven), `TtsProvider` or Enum, a colour picker, a tag picker. `requester` should be `TwitchUser`, which 11 other fields already use. `share`, `rate`, `value`: type unknown without reading the action. About 9 fields. |
| new object names | `scene_name`, `source_name` (OBS scene build) | free text is right: the user is creating the name. |

Count correction after an exact count by field name (a Grep with `-B1` and a name tally): there are 58 declared `Text` fields, not 53 (60 textual uses minus the descriptor's mapping line and its `is not (...)` check). By group: 31 free text on purpose (`value` is 4 of them: return_value, set_variable, viewer data, media playback) + 16 variable references + 7 candidate pickers (`request_type` x2, `vendor`, `provider`, `tags`, `color`, `requester`) + 2 new names + 2 I could not place from the name alone (`share`, `rate`) = 58. The table above lists `value` under candidates and counts 53; read it with this correction. The judgment is by name only. The 6 `ResourceId` fields use a lookup validated by `CommandConfigValidator` (`Platform/Pipeline/CommandConfigValidator.cs:51,152`), so a resource id is checked, not typed blind.

## Not checked
Whether each candidate really needs a picker (read each action body). How each picker is fed at runtime (a REST route, the `pipeline_options.get_options` route is the likely one). Number of actions that declare no `Fields` at all.

---

<!-- merged-from: design/capability-ledger/R1b-stream-deck.md | last change 2026-11-28 -->

# R1b: Stream Deck action mapping

Checked 2026-11-28. Sources: `Infrastructure/AutomationApi/StreamDeckActions.cs`, `dashboard/src/lib/streamDeckActions.ts`, R1 dump `actions.json`.

## How a key reaches an action
- A key names a pipeline action. The automation API runs it as an action target (`StreamDeckActions.TargetFor`, `:37-48`). Each action field becomes a `{field}` placeholder that the key's settings fill.
- The server only accepts action names with an allowlisted prefix: `music_` and `obs_` (`StreamDeckActions.cs:28`). Any other action type is refused as a Stream Deck action.
- The dashboard list (`streamDeckActions.ts`, 25 entries by `type:` count) copies the plugin's tray keys. A test ties it to the plugin manifest.

## Reach
- Registered actions: 126. Matching the two prefixes: 43. The other 83 are not reachable from a key by this rule.
- Not matched although related: 14 `song_*` actions are music-category but have no `music_` prefix. Also unmatched: `vts_` 6, `tts_` 3, `scene_` 2, `redemption_` 2 (reward), `shoutout`, `widget`, `ban`, `timeout`, `delete` and the rest.
- So the prefix list, not the owner decision of 2026-10-13 ("every action reachable from any place"), decides Stream Deck reach today. The comment in the file says a new device family adds its prefix, so a new family is a code change.

## For R4 and R8
- Row cell `Deck` is `same` only for the 43 prefixed actions. All other capabilities are `missing` there.
- Under option C (one capability catalogue) the prefix allowlist goes away: a key picks any capability the user may run, with arguments from the same field descriptors.
- Getters: a key can only run actions, so reads (list, get) cannot be a key target. R4 must decide if a read result may show on a key title. This is a design question for R8.

---

<!-- merged-from: design/capability-ledger/R2-domain-inventory.md | last change 2026-11-28 -->

# R2 first cut: domains and where the entries sit

Made 2026-11-28 by script over the R1 dump (`R1-csharp-extract.md`). Grouping keys:
REST by the first IAM action-key prefix, else the endpoint name; events by `Domain/<Folder>/Events`; actions by `category`.
These are candidate domains for the R7 tree. Names are not final (R7 is a Stoney gate).

## Counts per domain (largest first; REST routes that carry an IAM prefix)

| Domain candidate | REST | Events | Pipeline actions | Reading |
|---|---|---|---|---|
| moderation | 96 | 32 | 3 | 93 routes have no action |
| economy | 48 | 17 | 5 | 43 routes have no action |
| obs | 44 | 7 | 21 | half covered |
| music | 33 | 13 | 38 | actions exceed routes (queue, devices, playback) |
| discord | 31 | 4 | 1 | |
| tts | 29 | 5 | 6 | |
| widget | 26 | 9 | 3 | |
| live-ops | 24 | (stream 18) | 4 (stream) | |
| reward | 20 | 17 | 2 | pilot: 2 of 19 owner methods have an action |
| webhooks | 19 | 5 | 1 | |
| commands | 19 | 4 | 0 (chat 4) | |
| giveaways | 19 | 3 | 3 | |
| pipelines | 15 | 0 | 0 (flow 9) | |
| billing | 14 | 9 | 1 | |
| code (scripts) | 14 | 2 | 1 | |
| chat | 14 | 16 | 4 | |
| dashboard | 14 | 0 | 0 | |
| community | 12 | 19 | 0 | |
| guest-star | 12 | (twitch) | 0 | |
| roles | 11 | (identity 32) | 0 (identity 5) | |
| integration | 11 | 6 | 0 | |
| setup, analytics, spam, customdata, media | 10 each | | | |
| timers | 8 | 0 | 0 | |
| eventresponses | 8 | 0 | 0 | |

Domains with events and no REST prefix of their own: Identity (32), Platform (6), Federation (6), Marketplace (1), Supporters (1, REST 4), Quotes (1, REST 6 and 1 action).
Pipeline action categories without a REST domain of the same name: counters (2), flow (9), pick_lists (1, REST `picklists` 7), sound (2, REST `sounds` 15), viewer_data (3, REST `viewerdata` 3).

## Headline for R4
- Routes outnumber actions in most domains by 10 to 1 or more. The two surfaces that reach the API through actions (script, overlay) therefore reach a small part of it.
  Total: 996 routes, 126 actions.
- Domains where REST has no action at all (0 actions): commands, pipelines, community, guest-star, roles, integration, timers, eventresponses, dashboard.
- 305 distinct REST groups appear by key or endpoint name. Many are one-route admin or auth endpoints. R7 folds them into the tree.

## Not done yet in R2 (the plan check: unmapped raw entries = 0)
- Mapping every one of the 996 + 75 + 257 + 126 + 93 + 912 + 42 + 153 + 175 entries to exactly one capability. Only the grouping above exists.
- The reverse walk (dashboard screens, chat commands, service interfaces).
- Duplicate and double-job records.
Run these domain by domain after the pilot rows are approved, using the `reward` row format.

---

<!-- merged-from: design/capability-ledger/R2-rest-ledger.md | last change 2026-11-28 -->

# R2: REST route ledger (script-generated, one row per route)

Generated 2026-11-28 by `scratch-r0/rest-ledger.mjs` from `rest.json`. Id = controller domain + action method (draft; R7 renames). Kind is verb-based (a POST that reads shows as do). Other surface cells are not filled here: they come from the per-domain files and the R4 matrix. Columns: IAM = policies and action keys; Roles = role gates; D = destructive flag; A = anonymous.

## action_defaults_admin (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| action_defaults_admin.list | get | GET `admin/platform-defaults/actions` | platform:defaults:manage |  |  |  |
| action_defaults_admin.set | do | PUT `admin/platform-defaults/actions/{actionKey}` | platform:defaults:manage |  |  |  |
| action_defaults_admin.preview | get | GET `admin/platform-defaults/actions/{actionKey}/blast-radius` | platform:defaults:manage |  |  |  |

## action_permissions (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| action_permissions.matrix | get | GET `channels/{channelId}/action-permissions` | rbac:roles:read, roles:read |  |  |  |
| action_permissions.reset_override | do | DELETE `channels/{channelId}/action-permissions/{actionKey}` | rbac:roles:manage, roles:manage |  |  |  |
| action_permissions.set_override | do | PUT `channels/{channelId}/action-permissions/{actionKey}` | rbac:roles:manage, roles:manage |  |  |  |

## admin (23 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin.list_channels | get | GET `admin/channels` | tenant:read |  |  |  |
| admin.get_error_budget | get | GET `admin/error-budget` | iam:manage |  |  |  |
| admin.get_events | get | GET `admin/events` | iam:manage |  |  |  |
| admin.list_replayable_projections | get | GET `admin/eventstore/projections` | iam:manage |  |  |  |
| admin.execute_event_replay | do | POST `admin/eventstore/replay/execute` | iam:manage |  |  |  |
| admin.preview_event_replay | do | POST `admin/eventstore/replay/preview` | iam:manage |  |  |  |
| admin.get_event_sub_health | get | GET `admin/eventsub/health` | iam:manage |  |  |  |
| admin.get_health | get | GET `admin/health` | iam:manage |  |  |  |
| admin.list_scheduled_jobs | get | GET `admin/jobs` | iam:manage |  |  |  |
| admin.retry_scheduled_job | do | POST `admin/jobs/{taskId:guid}/retry` | iam:manage |  |  |  |
| admin.get_platform_bot_status | get | GET `admin/platform-bot` | platform:bot:manage |  |  |  |
| admin.start_platform_bot_reconnect | do | POST `admin/platform-bot/reconnect/device` | platform:bot:manage |  | Y |  |
| admin.poll_platform_bot_reconnect | do | POST `admin/platform-bot/reconnect/device/poll` | platform:bot:manage |  | Y |  |
| admin.preview_platform_bot_reconnect | get | GET `admin/platform-bot/reconnect/preview` | platform:bot:manage |  |  |  |
| admin.list_provider_credentials | get | GET `admin/providers` | iam:manage |  |  |  |
| admin.clear_provider_credential | do | DELETE `admin/providers/{provider}` | iam:manage |  | Y |  |
| admin.save_provider_credential | do | PUT `admin/providers/{provider}` | iam:manage |  |  |  |
| admin.rotate_encryption_key | do | POST `admin/security/rotate-encryption-key` | iam:manage |  |  |  |
| admin.get_admin_stats | get | GET `admin/stats` | platform:analytics:read |  |  |  |
| admin.get_system_health | get | GET `admin/system` | iam:manage |  |  |  |
| admin.list_tenant_usage | get | GET `admin/usage` | iam:manage |  |  |  |
| admin.list_webhook_deliveries | get | GET `admin/webhooks/deliveries` | iam:manage |  |  |  |
| admin.replay_webhook_delivery | do | POST `admin/webhooks/deliveries/{deliveryId:long}/replay` | iam:manage |  |  |  |

## admin_billing (17 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_billing.grant_founder | do | POST `admin/billing/channels/{broadcasterId:guid}/grant-founder` | billing:write |  |  |  |
| admin_billing.grant_tier | do | POST `admin/billing/channels/{broadcasterId:guid}/grant-tier` | billing:write |  |  |  |
| admin_billing.issue_grant | do | POST `admin/billing/channels/{broadcasterId:guid}/grants` | billing:write |  |  |  |
| admin_billing.list_grants | get | GET `admin/billing/channels/{broadcasterId:guid}/grants` | billing:read |  |  |  |
| admin_billing.preview_grant | get | GET `admin/billing/channels/{broadcasterId:guid}/grants/preview` | billing:read |  |  |  |
| admin_billing.end_grant | do | POST `admin/billing/channels/{broadcasterId:guid}/grants/{grantId:guid}/end` | billing:write |  |  |  |
| admin_billing.list_invoices | get | GET `admin/billing/channels/{broadcasterId:guid}/invoices` | billing:read |  |  |  |
| admin_billing.create_invite | do | POST `admin/billing/invites` | billing:write |  |  |  |
| admin_billing.list_invites | get | GET `admin/billing/invites` | billing:read |  |  |  |
| admin_billing.revoke_invite | do | POST `admin/billing/invites/{inviteCodeId:guid}/revoke` | billing:write |  |  |  |
| admin_billing.refund_invoice | do | POST `admin/billing/invoices/{invoiceId:guid}/refund` | billing:refund |  |  |  |
| admin_billing.author_priced_unit | do | POST `admin/billing/priced-units` | billing:write |  |  |  |
| admin_billing.list_priced_units | get | GET `admin/billing/priced-units` | billing:read |  |  |  |
| admin_billing.create_tier | do | POST `admin/billing/tiers` | billing:write |  |  |  |
| admin_billing.list_tiers | get | GET `admin/billing/tiers` | billing:read |  |  |  |
| admin_billing.update_tier | do | PUT `admin/billing/tiers/{tierId:guid}` | billing:write |  |  |  |
| admin_billing.preview_tier_change | get | GET `admin/billing/tiers/{tierId:guid}/preview` | billing:read |  |  |  |

## admin_channel_diagnostics (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_channel_diagnostics.get_diagnostics | get | GET `admin/channels/{broadcasterId:guid}/diagnostics` | tenant:read |  |  |  |
| admin_channel_diagnostics.get_run | get | GET `admin/channels/{broadcasterId:guid}/diagnostics/runs/{runId:long}` | tenant:read |  |  |  |

## admin_spam_defense (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_spam_defense.get_defaults | get | GET `admin/spam-defense/defaults` | featureflag:write |  |  |  |
| admin_spam_defense.update_defaults | do | PUT `admin/spam-defense/defaults` | featureflag:write |  |  |  |

## admin_support (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_support.search_people | get | GET `admin/support/people` | user:support:view |  |  |  |
| admin_support.get_person | get | GET `admin/support/people/{subjectUserId:guid}` | user:support:view |  |  |  |
| admin_support.get_person_history | get | GET `admin/support/people/{subjectUserId:guid}/history` | user:support:view |  |  |  |
| admin_support.get_tenant_commands | get | GET `admin/support/tenants/{channelId:guid}/commands` | user:support:view |  |  |  |
| admin_support.get_tenant_pipelines | get | GET `admin/support/tenants/{channelId:guid}/pipelines` | user:support:view |  |  |  |

## admin_trust_safety (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| admin_trust_safety.get_cross_tenant_signals | get | GET `admin/trust-safety/cross-tenant-signals` | trust-safety:review |  |  |  |
| admin_trust_safety.apply_network_block | do | POST `admin/trust-safety/network-blocks` | network:block:manage |  |  |  |
| admin_trust_safety.list_network_blocks | get | GET `admin/trust-safety/network-blocks` | network:block:manage |  |  |  |
| admin_trust_safety.preview_network_block | get | GET `admin/trust-safety/network-blocks/preview` | network:block:manage |  |  |  |
| admin_trust_safety.lift_network_block | do | POST `admin/trust-safety/network-blocks/{blockId:guid}/lift` | network:block:manage |  |  |  |
| admin_trust_safety.get_review_queue | get | GET `admin/trust-safety/review-queue` | trust-safety:review |  |  |  |
| admin_trust_safety.confirm | do | POST `admin/trust-safety/review-queue/{detectionId:guid}/confirm` | trust-safety:review |  |  |  |
| admin_trust_safety.overturn | do | POST `admin/trust-safety/review-queue/{detectionId:guid}/overturn` | trust-safety:review |  |  |  |

## analytics (14 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| analytics.get_channel_by_platform | get | GET `channels/{channelId:guid}/analytics/channel/by-platform` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_channel_chat_hours | get | GET `channels/{channelId:guid}/analytics/channel/chat-hours` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_channel_daily | get | GET `channels/{channelId:guid}/analytics/channel/daily` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_channel_summary | get | GET `channels/{channelId:guid}/analytics/channel/summary` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_top_commands | get | GET `channels/{channelId:guid}/analytics/channel/top-commands` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_top_viewers | get | GET `channels/{channelId:guid}/analytics/channel/top-viewers` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.list_streams | get | GET `channels/{channelId:guid}/analytics/streams` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.get_stream | get | GET `channels/{channelId:guid}/analytics/streams/{streamId}` | rbac:analytics:read, analytics:read |  |  |  |
| analytics.list_viewers | get | GET `channels/{channelId:guid}/analytics/viewers` | rbac:analytics:viewer:read, analytics:viewer:read |  |  |  |
| analytics.get_viewer | get | GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}` | (none) |  |  |  |
| analytics.get_viewer_engagement | get | GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/engagement` | (none) |  |  |  |
| analytics.set_viewer_opt_out | do | POST `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/opt-out` | (none) |  |  |  |
| analytics.get_viewer_streak | get | GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/streak` | (none) |  |  |  |
| analytics.get_you_tube_daily | get | GET `channels/{channelId:guid}/analytics/youtube/daily` | rbac:analytics:read, analytics:read |  |  |  |

## assets (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| assets.list | get | GET `assets` | rbac:sounds:read, sounds:read |  |  |  |
| assets.upload | do | POST `assets` | rbac:sounds:write, sounds:write |  |  |  |
| assets.serve_file | get | GET `assets/file/{channelId:guid}/{name}` | (anonymous) |  |  | Y |
| assets.delete | do | DELETE `assets/{id:guid}` | rbac:sounds:write, sounds:write |  | Y |  |
| assets.get | get | GET `assets/{id:guid}` | rbac:sounds:read, sounds:read |  |  |  |
| assets.get_delete_blast_radius | get | GET `assets/{id:guid}/blast-radius` | rbac:sounds:write, sounds:write |  | Y |  |

## audio_mix (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| audio_mix.get | get | GET `audio-mix` | rbac:sounds:read, sounds:read |  |  |  |
| audio_mix.update | do | PUT `audio-mix` | rbac:sounds:write, sounds:write |  |  |  |

## auth (28 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| auth.get_my_identities | get | GET `auth/identities` | (none) |  |  |  |
| auth.unlink_identity | do | DELETE `auth/identities/{identityId:guid}` | (none) |  |  |  |
| auth.set_primary_identity | do | POST `auth/identities/{identityId:guid}/primary` | (none) |  |  |  |
| auth.start_identity_link | do | POST `auth/identities/{provider}/link` | (none) |  |  |  |
| auth.poll_identity_link | do | POST `auth/identities/{provider}/link/poll` | (none) |  |  |  |
| auth.exit_impersonation | do | POST `auth/impersonation/exit` | (none) |  |  |  |
| auth.logout | do | POST `auth/logout` | (none) |  |  |  |
| auth.logout_all | do | POST `auth/logout/all` | (none) |  |  |  |
| auth.get_current_user | get | GET `auth/me` | (none) |  |  |  |
| auth.get_login_providers | get | GET `auth/providers` | (anonymous) |  |  | Y |
| auth.refresh_token | do | POST `auth/refresh` | (anonymous) |  |  | Y |
| auth.start_twitch_oauth | get | GET `auth/twitch` | (anonymous) |  |  | Y |
| auth.disconnect_bot | do | DELETE `auth/twitch/bot` | iam:manage |  |  |  |
| auth.start_bot_oauth | get | GET `auth/twitch/bot` | iam:manage |  |  |  |
| auth.start_bot_device_login | do | POST `auth/twitch/bot/device` | (anonymous) |  |  | Y |
| auth.poll_bot_device_login | do | POST `auth/twitch/bot/device/poll` | (anonymous) |  |  | Y |
| auth.get_bot_status | get | GET `auth/twitch/bot/status` | iam:manage |  |  |  |
| auth.exchange_code | do | POST `auth/twitch/callback` | (anonymous) |  |  | Y |
| auth.handle_twitch_callback | get | GET `auth/twitch/callback` | (anonymous) |  |  | Y |
| auth.start_channel_bot_device_login | do | POST `auth/twitch/channels/{channelId:guid}/bot/device` | rbac:integration:write, integration:write |  |  |  |
| auth.poll_channel_bot_device_login | do | POST `auth/twitch/channels/{channelId:guid}/bot/device/poll` | rbac:integration:write, integration:write |  |  |  |
| auth.start_twitch_device_login | do | POST `auth/twitch/device` | (anonymous) |  |  | Y |
| auth.poll_twitch_device_login | do | POST `auth/twitch/device/poll` | (anonymous) |  |  | Y |
| auth.exchange_web_login_code | do | POST `auth/web/exchange` | (anonymous) |  |  | Y |
| auth.start_external_authorize | get | GET `auth/{provider}/authorize` | (anonymous) |  |  | Y |
| auth.handle_external_callback | get | GET `auth/{provider}/callback` | (anonymous) |  |  | Y |
| auth.start_device_login | do | POST `auth/{provider}/device` | (anonymous) |  |  | Y |
| auth.poll_device_login | do | POST `auth/{provider}/device/poll` | (anonymous) |  |  | Y |

## automation_data (19 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| automation_data.send_chat | do | POST `automation/v1/chat` | (none) |  |  |  |
| automation_data.list_commands | get | GET `automation/v1/commands` | (none) |  |  |  |
| automation_data.get_event_history | get | GET `automation/v1/events/history` | (none) |  |  |  |
| automation_data.get_info | get | GET `automation/v1/info` | (none) |  |  |  |
| automation_data.invoke | do | POST `automation/v1/invoke` | (none) |  |  |  |
| automation_data.get_music_devices | get | GET `automation/v1/music/devices` | (none) |  |  |  |
| automation_data.get_now_playing | get | GET `automation/v1/music/now-playing` | (none) |  |  |  |
| automation_data.get_music_playlists | get | GET `automation/v1/music/playlists` | (none) |  |  |  |
| automation_data.get_obs_inputs | get | GET `automation/v1/obs/inputs` | (none) |  |  |  |
| automation_data.get_obs_scene_items | get | GET `automation/v1/obs/scene-items` | (none) |  |  |  |
| automation_data.get_obs_scene_transitions | get | GET `automation/v1/obs/scene-transitions` | (none) |  |  |  |
| automation_data.get_obs_scenes | get | GET `automation/v1/obs/scenes` | (none) |  |  |  |
| automation_data.get_obs_source_filters | get | GET `automation/v1/obs/source-filters` | (none) |  |  |  |
| automation_data.get_obs_state | get | GET `automation/v1/obs/state` | (none) |  |  |  |
| automation_data.redeem_pairing | do | POST `automation/v1/pair` | (anonymous) |  |  | Y |
| automation_data.init_device_pairing | do | POST `automation/v1/pair/device/init` | (anonymous) |  |  | Y |
| automation_data.poll_device_pairing | do | POST `automation/v1/pair/device/poll` | (anonymous) |  |  | Y |
| automation_data.list_pipelines | get | GET `automation/v1/pipelines` | (none) |  |  |  |
| automation_data.refresh | do | POST `automation/v1/refresh` | (none) |  |  |  |

## automation_pairing (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| automation_pairing.mint_code | do | POST `automation/pair-codes` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_pairing.approve_device | do | POST `automation/pair/device/approve` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_pairing.approve_device_page | get | GET `automation/pair/device/approve` | (anonymous) |  |  | Y |

## automation_tokens (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| automation_tokens.get_event_catalog | get | GET `channels/{channelId:guid}/automation/events/catalog` | rbac:automation:tokens:read, automation:tokens:read |  |  |  |
| automation_tokens.create | do | POST `channels/{channelId:guid}/automation/tokens` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_tokens.list | get | GET `channels/{channelId:guid}/automation/tokens` | rbac:automation:tokens:read, automation:tokens:read |  |  |  |
| automation_tokens.revoke | do | DELETE `channels/{channelId:guid}/automation/tokens/{tokenId:guid}` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |
| automation_tokens.rotate | do | POST `channels/{channelId:guid}/automation/tokens/{tokenId:guid}/rotate` | rbac:automation:tokens:write, automation:tokens:write |  |  |  |

## billing (14 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| billing.cancel | do | POST `channels/{channelId}/billing/cancel` | rbac:billing:manage, billing:manage |  |  |  |
| billing.change_tier | do | POST `channels/{channelId}/billing/change-tier` | rbac:billing:manage, billing:manage |  |  |  |
| billing.checkout | do | POST `channels/{channelId}/billing/checkout` | rbac:billing:manage, billing:manage |  |  |  |
| billing.get_entitlement | get | GET `channels/{channelId}/billing/entitlement` | rbac:billing:read, billing:read |  |  |  |
| billing.get_founders_badge | get | GET `channels/{channelId}/billing/founders-badge` | rbac:billing:read, billing:read |  |  |  |
| billing.redeem_invite | do | POST `channels/{channelId}/billing/invite/redeem` | rbac:billing:manage, billing:manage |  |  |  |
| billing.validate_invite | do | POST `channels/{channelId}/billing/invite/validate` | rbac:billing:read, billing:read |  |  |  |
| billing.get_invoices | get | GET `channels/{channelId}/billing/invoices` | rbac:billing:read, billing:read |  |  |  |
| billing.get_limits | get | GET `channels/{channelId}/billing/limits` | rbac:billing:read, billing:read |  |  |  |
| billing.portal | do | POST `channels/{channelId}/billing/portal` | rbac:billing:manage, billing:manage |  |  |  |
| billing.resume | do | POST `channels/{channelId}/billing/resume` | rbac:billing:manage, billing:manage |  |  |  |
| billing.get_subscription | get | GET `channels/{channelId}/billing/subscription` | rbac:billing:read, billing:read |  |  |  |
| billing.get_tiers | get | GET `channels/{channelId}/billing/tiers` | rbac:billing:read, billing:read |  |  |  |
| billing.get_usage | get | GET `channels/{channelId}/billing/usage` | rbac:billing:read, billing:read |  |  |  |

## billing_webhook (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| billing_webhook.receive | do | POST `billing/webhooks/stripe` | (anonymous) |  |  | Y |

## builtin_reply_defaults_admin (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| builtin_reply_defaults_admin.list | get | GET `admin/platform-defaults/builtin-replies` | platform:defaults:manage |  |  |  |
| builtin_reply_defaults_admin.set | do | PUT `admin/platform-defaults/builtin-replies/{builtinKey}/{slot}` | platform:defaults:manage |  |  |  |
| builtin_reply_defaults_admin.preview | do | POST `admin/platform-defaults/builtin-replies/{builtinKey}/{slot}/blast-radius` | platform:defaults:manage |  |  |  |

## builtins (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| builtins.list_builtins | get | GET `channels/{channelId}/builtins` | rbac:commands:read, commands:read |  |  |  |
| builtins.list_replies | get | GET `channels/{channelId}/builtins/replies` | rbac:commands:read, commands:read |  |  |  |
| builtins.get_builtin | get | GET `channels/{channelId}/builtins/{builtinKey}` | rbac:commands:read, commands:read |  |  |  |
| builtins.set_enabled | do | PATCH `channels/{channelId}/builtins/{builtinKey}` | rbac:commands:write, commands:write |  |  |  |
| builtins.reset_reply | do | DELETE `channels/{channelId}/builtins/{builtinKey}/replies/{slot}` | rbac:commands:write, commands:write |  |  |  |
| builtins.set_reply | do | PUT `channels/{channelId}/builtins/{builtinKey}/replies/{slot}` | rbac:commands:write, commands:write |  |  |  |
| builtins.reset_builtin | do | DELETE `channels/{channelId}/builtins/{builtinKey}/settings` | rbac:commands:write, commands:write |  |  |  |
| builtins.update_settings | do | PUT `channels/{channelId}/builtins/{builtinKey}/settings` | rbac:commands:write, commands:write |  |  |  |
| builtins.set_speak_with_tts | do | PUT `channels/{channelId}/builtins/{builtinKey}/tts` | rbac:commands:write, commands:write |  |  |  |

## bundles (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| bundles.export | do | POST `channels/{channelId}/bundles/export` | rbac:bundles:export, bundles:export |  |  |  |
| bundles.import | do | POST `channels/{channelId}/bundles/import` | rbac:bundles:import, bundles:import |  |  |  |
| bundles.inspect | do | POST `channels/{channelId}/bundles/inspect` | rbac:bundles:import, bundles:import |  |  |  |
| bundles.list_installed | get | GET `channels/{channelId}/bundles/installed` | rbac:bundles:read, bundles:read |  |  |  |
| bundles.uninstall | do | DELETE `channels/{channelId}/bundles/installed/{id:guid}` | rbac:bundles:import, bundles:import |  | Y |  |
| bundles.get_uninstall_blast_radius | get | GET `channels/{channelId}/bundles/installed/{id:guid}/blast-radius` | rbac:bundles:read, bundles:read |  | Y |  |

## catalog (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| catalog.create_item | do | POST `channels/{channelId}/economy/catalog` | rbac:economy:catalog:create, economy:catalog:create |  |  |  |
| catalog.list_items | get | GET `channels/{channelId}/economy/catalog` | rbac:economy:catalog:read, economy:catalog:read |  |  |  |
| catalog.list_purchases | get | GET `channels/{channelId}/economy/catalog/purchases` | rbac:economy:catalog:purchases:read, economy:catalog:purchases:read |  |  |  |
| catalog.refund | do | POST `channels/{channelId}/economy/catalog/purchases/{purchaseId:long}/refund` | rbac:economy:catalog:refund, economy:catalog:refund |  |  |  |
| catalog.delete_item | do | DELETE `channels/{channelId}/economy/catalog/{itemId:guid}` | rbac:economy:catalog:delete, economy:catalog:delete |  | Y |  |
| catalog.get_item | get | GET `channels/{channelId}/economy/catalog/{itemId:guid}` | rbac:economy:catalog:read, economy:catalog:read |  |  |  |
| catalog.update_item | do | PATCH `channels/{channelId}/economy/catalog/{itemId:guid}` | rbac:economy:catalog:update, economy:catalog:update |  |  |  |
| catalog.get_delete_item_blast_radius | get | GET `channels/{channelId}/economy/catalog/{itemId:guid}/blast-radius` | rbac:economy:catalog:read, economy:catalog:read |  | Y |  |
| catalog.purchase | do | POST `channels/{channelId}/economy/catalog/{itemId:guid}/purchase` | rbac:economy:catalog:purchase, economy:catalog:purchase |  |  |  |

## channel_action_run (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channel_action_run.run | do | POST `channels/{channelId}/actions/run` | rbac:pipelines:write, pipelines:write |  |  |  |

## channel_bot (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channel_bot.disconnect_channel_bot | do | DELETE `channels/{channelId}/bot` | rbac:channelbot:disconnect, channelbot:disconnect |  |  |  |
| channel_bot.start_channel_bot_oauth | get | GET `channels/{channelId}/bot/connect` | rbac:channelbot:connect, channelbot:connect |  |  |  |
| channel_bot.get_channel_bot_status | get | GET `channels/{channelId}/bot/status` | rbac:channelbot:read, channelbot:read |  |  |  |
| channel_bot.get_scopes | get | GET `channels/{channelId}/scopes` | rbac:channelbot:read, channelbot:read |  |  |  |

## channel_federation (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channel_federation.list | get | GET `channels/{channelId}/federation/opt-ins` | rbac:federation:optin:read, federation:optin:read |  |  |  |
| channel_federation.upsert | do | PUT `channels/{channelId}/federation/opt-ins` | rbac:federation:optin:write, federation:optin:write |  |  |  |
| channel_federation.disable | do | DELETE `channels/{channelId}/federation/opt-ins/{optInId:guid}` | rbac:federation:optin:delete, federation:optin:delete |  |  |  |

## channels (20 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| channels.list_channels | get | GET `channels` | (none) |  |  |  |
| channels.onboard_channel | do | POST `channels` | (none) |  |  |  |
| channels.search_directory | get | GET `channels/directory` | (none) |  |  |  |
| channels.get_moderated_channels | get | GET `channels/moderated` | (none) |  |  |  |
| channels.enter_moderated_channel | do | POST `channels/moderated/{twitchBroadcasterId}/enter` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.delete_channel | do | DELETE `channels/{channelId}` | rbac:setup:write, setup:write |  | Y |  |
| channels.get_channel | get | GET `channels/{channelId}` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.update_channel_settings | do | PUT `channels/{channelId}` | rbac:setup:write, setup:write |  |  |  |
| channels.preview_delete_channel | get | GET `channels/{channelId}/delete-preview` | rbac:setup:write, setup:write |  |  |  |
| channels.join_channel | do | POST `channels/{channelId}/join` | rbac:setup:write, setup:write |  |  |  |
| channels.leave_channel | do | POST `channels/{channelId}/leave` | rbac:setup:write, setup:write |  |  |  |
| channels.get_overlay_token | get | GET `channels/{channelId}/overlay-token` | rbac:widget:read, widget:read |  |  |  |
| channels.rotate_overlay_token | do | POST `channels/{channelId}/overlay-token/rotate` | rbac:widget:write, widget:write |  |  |  |
| channels.reset_channel | do | POST `channels/{channelId}/reset` | rbac:setup:write, setup:write |  |  |  |
| channels.preview_reset_channel | get | GET `channels/{channelId}/reset-preview` | rbac:setup:write, setup:write |  |  |  |
| channels.restore_channel | do | POST `channels/{channelId}/restore` | rbac:setup:write, setup:write |  |  |  |
| channels.get_basics | get | GET `channels/{channelId}/settings/basics` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.update_basics | do | PUT `channels/{channelId}/settings/basics` | rbac:setup:write, setup:write |  |  |  |
| channels.get_personality | get | GET `channels/{channelId}/settings/personality` | rbac:dashboard:read, dashboard:read |  |  |  |
| channels.set_personality | do | PUT `channels/{channelId}/settings/personality` | rbac:setup:write, setup:write |  |  |  |

## chat (12 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat.announce | do | POST `channels/{channelId}/chat/announce` | rbac:chat:announce, chat:announce |  |  |  |
| chat.get_emotes | get | GET `channels/{channelId}/chat/emotes` | rbac:chat:read, chat:read |  |  |  |
| chat.get_messages | get | GET `channels/{channelId}/chat/messages` | rbac:chat:read, chat:read |  |  |  |
| chat.send_message | do | POST `channels/{channelId}/chat/messages` | rbac:chat:send, chat:send |  |  |  |
| chat.delete_message | do | DELETE `channels/{channelId}/chat/messages/{messageId}` | rbac:moderation:delete_message, moderation:delete_message |  |  |  |
| chat.get_thread | get | GET `channels/{channelId}/chat/messages/{messageId}/thread` | rbac:chat:read, chat:read |  |  |  |
| chat.get_safety_status | get | GET `channels/{channelId}/chat/safety-status` | rbac:moderation:read, moderation:read |  |  |  |
| chat.search_messages | get | GET `channels/{channelId}/chat/search` | rbac:chat:read, chat:read |  |  |  |
| chat.get_settings | get | GET `channels/{channelId}/chat/settings` | rbac:moderation:chat:settings:read, moderation:chat:settings:read |  |  |  |
| chat.patch_settings | do | PATCH `channels/{channelId}/chat/settings` | rbac:moderation:chat:settings:write, moderation:chat:settings:write |  |  |  |
| chat.update_settings | do | PUT `channels/{channelId}/chat/settings` | rbac:moderation:chat:settings:write, moderation:chat:settings:write |  |  |  |
| chat.get_user_messages | get | GET `channels/{channelId}/chat/users/{userId}/messages` | rbac:chat:read, chat:read |  |  |  |

## chat_filters (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_filters.create_filter | do | POST `channels/{channelId}/moderation/chat-filters` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| chat_filters.list_filters | get | GET `channels/{channelId}/moderation/chat-filters` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| chat_filters.test_filter | do | POST `channels/{channelId}/moderation/chat-filters/test` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| chat_filters.delete_filter | do | DELETE `channels/{channelId}/moderation/chat-filters/{filterId:guid}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| chat_filters.get_filter | get | GET `channels/{channelId}/moderation/chat-filters/{filterId:guid}` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| chat_filters.update_filter | do | PUT `channels/{channelId}/moderation/chat-filters/{filterId:guid}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |

## chat_identity (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_identity.get | get | GET `channels/{channelId}/chat-identity` | rbac:chat:read, chat:read |  |  |  |
| chat_identity.set_color | do | PUT `channels/{channelId}/chat-identity/color` | rbac:chat:read, chat:read |  |  |  |

## chat_polls (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_polls.list_polls | get | GET `channels/{channelId}/chat-polls` | rbac:chatpolls:read, chatpolls:read |  |  |  |
| chat_polls.open_poll | do | POST `channels/{channelId}/chat-polls` | rbac:chatpolls:write, chatpolls:write |  |  |  |
| chat_polls.get_poll | get | GET `channels/{channelId}/chat-polls/{pollId:guid}` | rbac:chatpolls:read, chatpolls:read |  |  |  |
| chat_polls.close_poll | do | POST `channels/{channelId}/chat-polls/{pollId:guid}/close` | rbac:chatpolls:write, chatpolls:write |  |  |  |

## chat_triggers (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| chat_triggers.create_trigger | do | POST `channels/{channelId}/chat-triggers` | rbac:chattriggers:write, chattriggers:write |  |  |  |
| chat_triggers.list_triggers | get | GET `channels/{channelId}/chat-triggers` | rbac:chattriggers:read, chattriggers:read |  |  |  |
| chat_triggers.delete_trigger | do | DELETE `channels/{channelId}/chat-triggers/{triggerId:guid}` | rbac:chattriggers:write, chattriggers:write |  |  |  |
| chat_triggers.update_trigger | do | PATCH `channels/{channelId}/chat-triggers/{triggerId:guid}` | rbac:chattriggers:write, chattriggers:write |  |  |  |

## clips (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| clips.get_clips | get | GET `channels/{channelId:guid}/clips` | rbac:live-ops:clips:write, live-ops:clips:write |  |  |  |
| clips.upload_to_you_tube | do | POST `channels/{channelId:guid}/clips/{clipId}/youtube` | rbac:live-ops:clips:write, live-ops:clips:write |  |  |  |

## code_scripts (14 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| code_scripts.create | do | POST `code-scripts` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.list | get | GET `code-scripts` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.list_test_triggers | get | GET `code-scripts/test-triggers` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.delete | do | DELETE `code-scripts/{id:guid}` | rbac:code:script:author, code:script:author |  | Y |  |
| code_scripts.get | get | GET `code-scripts/{id:guid}` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.get_delete_blast_radius | get | GET `code-scripts/{id:guid}/blast-radius` | rbac:code:script:author, code:script:author |  | Y |  |
| code_scripts.set_enabled | do | PATCH `code-scripts/{id:guid}/enabled` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.get_project | get | GET `code-scripts/{id:guid}/project` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.save_project | do | PUT `code-scripts/{id:guid}/project` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.test_run | do | POST `code-scripts/{id:guid}/test-run` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.create_version | do | POST `code-scripts/{id:guid}/versions` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.list_versions | get | GET `code-scripts/{id:guid}/versions` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.delete_version | do | DELETE `code-scripts/{id:guid}/versions/{versionId:guid}` | rbac:code:script:author, code:script:author |  |  |  |
| code_scripts.publish | do | POST `code-scripts/{id:guid}/versions/{versionId:guid}/publish` | rbac:code:script:author, code:script:author |  |  |  |

## commands (8 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| commands.list_presets | get | GET `channels/{channelId}/command-presets` | rbac:commands:read, commands:read |  |  |  |
| commands.create_command | do | POST `channels/{channelId}/commands` | rbac:commands:write, commands:write |  |  |  |
| commands.list_commands | get | GET `channels/{channelId}/commands` | rbac:commands:read, commands:read |  |  |  |
| commands.delete_command | do | DELETE `channels/{channelId}/commands/{commandName}` | rbac:commands:write, commands:write |  |  |  |
| commands.get_command | get | GET `channels/{channelId}/commands/{commandName}` | rbac:commands:read, commands:read |  |  |  |
| commands.update_command | do | PUT `channels/{channelId}/commands/{commandName}` | rbac:commands:write, commands:write |  |  |  |
| commands.get_command_delete_blast_radius | get | GET `channels/{channelId}/commands/{commandName}/blast-radius` | rbac:commands:write, commands:write |  |  |  |
| commands.reset_to_preset | do | POST `channels/{channelId}/commands/{commandName}/reset-to-preset` | rbac:commands:write, commands:write |  |  |  |

## community (14 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| community.list_members | get | GET `channels/{channelId}/community` | rbac:community:read, community:read |  |  |  |
| community.get_bans | get | GET `channels/{channelId}/community/bans` | rbac:community:read, community:read |  |  |  |
| community.lookup_platform_viewer | get | GET `channels/{channelId}/community/lookup` | rbac:community:read, community:read |  |  |  |
| community.get_my_standing | get | GET `channels/{channelId}/community/me/standing` | (none) |  |  |  |
| community.search_viewers | get | GET `channels/{channelId}/community/search` | rbac:community:read, community:read |  |  |  |
| community.get_stats | get | GET `channels/{channelId}/community/stats` | rbac:community:read, community:read |  |  |  |
| community.get_person_emotes | get | GET `channels/{channelId}/community/{userId:guid}/emotes` | rbac:community:read, community:read |  |  |  |
| community.get_profile | get | GET `channels/{channelId}/community/{userId:guid}/profile` | rbac:community:read, community:read |  |  |  |
| community.get_user_detail | get | GET `channels/{channelId}/community/{userId}` | rbac:community:read, community:read |  |  |  |
| community.ban_user | do | POST `channels/{channelId}/community/{userId}/ban` | rbac:moderation:ban, moderation:ban |  |  |  |
| community.unban_user | do | DELETE `channels/{channelId}/community/{userId}/ban` | rbac:moderation:unban, moderation:unban |  |  |  |
| community.set_trust_level | do | PUT `channels/{channelId}/community/{userId}/trust` | rbac:community:trust:write, community:trust:write |  |  |  |
| community.add_vip | do | POST `channels/{channelId}/community/{userId}/vip` | rbac:moderation:vip, moderation:vip |  |  |  |
| community.remove_vip | do | DELETE `channels/{channelId}/community/{userId}/vip` | rbac:moderation:vip, moderation:vip |  |  |  |

## compliance (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| compliance.list_erasure_requests | get | GET `compliance/erasure` | audit:read |  |  |  |
| compliance.request_erasure | do | POST `compliance/erasure` | compliance:erasure |  | Y |  |
| compliance.preview_erasure | get | GET `compliance/erasure/preview` | compliance:erasure |  |  |  |
| compliance.get_erasure_request_summary | get | GET `compliance/erasure/summary` | audit:read |  |  |  |
| compliance.retry_erasure | do | POST `compliance/erasure/{erasureRequestId:guid}/retry` | compliance:erasure |  | Y |  |
| compliance.export_subject_data | get | GET `compliance/export` | compliance:erasure |  |  |  |

## currency (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| currency.list_accounts | get | GET `channels/{channelId}/economy/accounts` | rbac:economy:accounts:read, economy:accounts:read |  |  |  |
| currency.get_my_account | get | GET `channels/{channelId}/economy/accounts/me` | (none) |  |  |  |
| currency.get_account | get | GET `channels/{channelId}/economy/accounts/{viewerUserId:guid}` | rbac:economy:account:read, economy:account:read |  |  |  |
| currency.adjust | do | POST `channels/{channelId}/economy/accounts/{viewerUserId:guid}/adjust` | rbac:economy:account:adjust, economy:account:adjust |  |  |  |
| currency.freeze | do | POST `channels/{channelId}/economy/accounts/{viewerUserId:guid}/freeze` | rbac:economy:account:freeze, economy:account:freeze |  |  |  |
| currency.get_ledger | get | GET `channels/{channelId}/economy/accounts/{viewerUserId:guid}/ledger` | rbac:economy:ledger:read, economy:ledger:read |  |  |  |
| currency.get_config | get | GET `channels/{channelId}/economy/config` | rbac:economy:config:read, economy:config:read |  |  |  |
| currency.upsert_config | do | PUT `channels/{channelId}/economy/config` | rbac:economy:config:write, economy:config:write |  |  |  |
| currency.list_earning_rules | get | GET `channels/{channelId}/economy/earning-rules` | rbac:economy:earning-rules:read, economy:earning-rules:read |  |  |  |
| currency.upsert_earning_rule | do | PUT `channels/{channelId}/economy/earning-rules` | rbac:economy:earning-rules:write, economy:earning-rules:write |  |  |  |
| currency.delete_earning_rule | do | DELETE `channels/{channelId}/economy/earning-rules/{ruleId:guid}` | rbac:economy:earning-rules:delete, economy:earning-rules:delete |  |  |  |
| currency.transfer | do | POST `channels/{channelId}/economy/transfer` | rbac:economy:transfer:write, economy:transfer:write |  |  |  |

## custom_data_sources (10 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| custom_data_sources.create | do | POST `custom-data-sources` | rbac:customdata:write, customdata:write |  |  |  |
| custom_data_sources.list | get | GET `custom-data-sources` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.list_presets | get | GET `custom-data-sources/presets` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.search | get | GET `custom-data-sources/search` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.delete | do | DELETE `custom-data-sources/{id:guid}` | rbac:customdata:write, customdata:write |  | Y |  |
| custom_data_sources.get | get | GET `custom-data-sources/{id:guid}` | rbac:customdata:read, customdata:read |  |  |  |
| custom_data_sources.update | do | PUT `custom-data-sources/{id:guid}` | rbac:customdata:write, customdata:write |  |  |  |
| custom_data_sources.get_delete_blast_radius | get | GET `custom-data-sources/{id:guid}/blast-radius` | rbac:customdata:write, customdata:write |  | Y |  |
| custom_data_sources.test | do | POST `custom-data-sources/{id:guid}/test` | rbac:customdata:write, customdata:write |  |  |  |
| custom_data_sources.test_fetch | do | POST `custom-data-sources/{id:guid}/test-fetch` | rbac:customdata:write, customdata:write |  |  |  |

## dashboard (7 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| dashboard.get_activity | get | GET `dashboard/{channelId}/activity` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.replay_activity | do | POST `dashboard/{channelId}/activity/{eventId}/replay` | rbac:dashboard:replay, dashboard:replay |  |  |  |
| dashboard.get_stats | get | GET `dashboard/{channelId}/stats` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.list_stream_recaps | get | GET `dashboard/{channelId}/stream-recaps` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.build_stream_recap | do | POST `dashboard/{channelId}/stream-recaps/{streamId}` | rbac:dashboard:recap:build, dashboard:recap:build |  |  |  |
| dashboard.get_stream_recap | get | GET `dashboard/{channelId}/stream-recaps/{streamId}` | rbac:dashboard:read, dashboard:read |  |  |  |
| dashboard.get_stream_stats | get | GET `dashboard/{channelId}/stream-stats` | rbac:dashboard:read, dashboard:read |  |  |  |

## discord (31 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| discord.delete_config | do | DELETE `channels/{channelId:guid}/discord/configs/{configId:guid}` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.update_config | do | PUT `channels/{channelId:guid}/discord/configs/{configId:guid}` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.preview_config | get | GET `channels/{channelId:guid}/discord/configs/{configId:guid}/preview` | rbac:discord:config:read, discord:config:read |  |  |  |
| discord.get_connections | get | GET `channels/{channelId:guid}/discord/connections` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.disconnect | do | DELETE `channels/{channelId:guid}/discord/connections/{connectionId:guid}` | rbac:discord:connection:write, discord:connection:write |  | Y |  |
| discord.get_connection | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_disconnect_blast_radius | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/blast-radius` | rbac:discord:connection:read, discord:connection:read |  | Y |  |
| discord.create_config | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/configs` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.get_configs | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/configs` | rbac:discord:config:read, discord:config:read |  |  |  |
| discord.get_dispatch_log | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/dispatch-log` | rbac:discord:dispatch:read, discord:dispatch:read |  |  |  |
| discord.get_guild | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_guild_channels | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/channels` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_postable_guild_channels | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/channels/postable` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.get_guild_roles | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/roles` | rbac:discord:role:read, discord:role:read |  |  |  |
| discord.get_assignable_guild_roles | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/guild/roles/assignable` | rbac:discord:role:read, discord:role:read |  |  |  |
| discord.create_live_role | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.delete_live_role | do | DELETE `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.get_live_role | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:read, discord:config:read |  |  |  |
| discord.update_live_role | do | PUT `channels/{channelId:guid}/discord/connections/{connectionId:guid}/live-role` | rbac:discord:config:write, discord:config:write |  |  |  |
| discord.refresh_presence | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/presence` | rbac:discord:connection:read, discord:connection:read |  |  |  |
| discord.create_role | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/roles` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.get_roles | get | GET `channels/{channelId:guid}/discord/connections/{connectionId:guid}/roles` | rbac:discord:role:read, discord:role:read |  |  |  |
| discord.approve_server_consent | do | POST `channels/{channelId:guid}/discord/connections/{connectionId:guid}/server-consent` | rbac:discord:connection:write, discord:connection:write |  |  |  |
| discord.revoke_server_consent | do | DELETE `channels/{channelId:guid}/discord/connections/{connectionId:guid}/server-consent` | rbac:discord:connection:write, discord:connection:write |  |  |  |
| discord.set_streamer_enabled | do | PUT `channels/{channelId:guid}/discord/connections/{connectionId:guid}/streamer-enabled` | rbac:discord:connection:write, discord:connection:write |  |  |  |
| discord.delete_role | do | DELETE `channels/{channelId:guid}/discord/roles/{roleId:guid}` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.update_role | do | PUT `channels/{channelId:guid}/discord/roles/{roleId:guid}` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.post_opt_in_button | do | POST `channels/{channelId:guid}/discord/roles/{roleId:guid}/button` | rbac:discord:role:write, discord:role:write |  |  |  |
| discord.opt_in | do | POST `channels/{channelId:guid}/discord/roles/{roleId:guid}/opt-in` | rbac:discord:optin:write, discord:optin:write |  |  |  |
| discord.opt_out | do | POST `channels/{channelId:guid}/discord/roles/{roleId:guid}/opt-out` | rbac:discord:optin:write, discord:optin:write |  |  |  |
| discord.get_triggers | get | GET `channels/{channelId:guid}/discord/triggers` | rbac:discord:config:read, discord:config:read |  |  |  |

## discord_interactions (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| discord_interactions.receive | do | POST `discord/interactions` | (anonymous) |  |  | Y |

## discord_oauth (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| discord_oauth.start_discord_oauth | get | GET `channels/{channelId}/integrations/discord/callback/start` | (anonymous) |  |  | Y |
| discord_oauth.handle_discord_callback | get | GET `integrations/discord/callback` | (anonymous) |  |  | Y |

## economy_leaderboards (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| economy_leaderboards.list_configs | get | GET `channels/{channelId}/economy/leaderboards/configs` | rbac:economy:leaderboards:config:read, economy:leaderboards:config:read |  |  |  |
| economy_leaderboards.upsert_config | do | PUT `channels/{channelId}/economy/leaderboards/configs` | rbac:economy:leaderboards:config:write, economy:leaderboards:config:write |  |  |  |
| economy_leaderboards.delete_config | do | DELETE `channels/{channelId}/economy/leaderboards/configs/{configId:guid}` | rbac:economy:leaderboards:config:delete, economy:leaderboards:config:delete |  | Y |  |
| economy_leaderboards.get_delete_config_blast_radius | get | GET `channels/{channelId}/economy/leaderboards/configs/{configId:guid}/blast-radius` | rbac:economy:leaderboards:read, economy:leaderboards:read |  | Y |  |
| economy_leaderboards.get_consent | get | GET `channels/{channelId}/economy/leaderboards/consent` | rbac:economy:leaderboards:opt-in, economy:leaderboards:opt-in |  |  |  |
| economy_leaderboards.opt_in | do | POST `channels/{channelId}/economy/leaderboards/opt-in/{viewerUserId:guid}` | rbac:economy:leaderboards:opt-in, economy:leaderboards:opt-in |  |  |  |
| economy_leaderboards.opt_out | do | POST `channels/{channelId}/economy/leaderboards/opt-out/{viewerUserId:guid}` | rbac:economy:leaderboards:opt-out, economy:leaderboards:opt-out |  |  |  |
| economy_leaderboards.get_ranking | get | GET `channels/{channelId}/economy/leaderboards/{configId:guid}` | rbac:economy:leaderboards:read, economy:leaderboards:read |  |  |  |

## egress_allowlist (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| egress_allowlist.create | do | POST `channels/{channelId:guid}/egress-allowlist` | rbac:egress:allowlist:write, egress:allowlist:write |  |  |  |
| egress_allowlist.list | get | GET `channels/{channelId:guid}/egress-allowlist` | rbac:egress:allowlist:read, egress:allowlist:read |  |  |  |
| egress_allowlist.delete | do | DELETE `channels/{channelId:guid}/egress-allowlist/{allowlistId:guid}` | rbac:egress:allowlist:write, egress:allowlist:write |  | Y |  |
| egress_allowlist.get_delete_blast_radius | get | GET `channels/{channelId:guid}/egress-allowlist/{allowlistId:guid}/blast-radius` | rbac:egress:allowlist:read, egress:allowlist:read |  | Y |  |
| egress_allowlist.set_enabled | do | PUT `channels/{channelId:guid}/egress-allowlist/{allowlistId:guid}/enabled` | rbac:egress:allowlist:write, egress:allowlist:write |  |  |  |

## engagement (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| engagement.get_config | get | GET `engagement/config` | rbac:engagement:read, engagement:read |  |  |  |
| engagement.update_config | do | PUT `engagement/config` | rbac:engagement:write, engagement:write |  |  |  |
| engagement.get_config_defaults | get | GET `engagement/config/defaults` | rbac:engagement:read, engagement:read |  |  |  |

## event_response_defaults_admin (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_response_defaults_admin.list | get | GET `admin/platform-defaults/event-responses` | platform:defaults:manage |  |  |  |
| event_response_defaults_admin.set | do | PUT `admin/platform-defaults/event-responses/{eventType}` | platform:defaults:manage |  |  |  |
| event_response_defaults_admin.preview | do | POST `admin/platform-defaults/event-responses/{eventType}/blast-radius` | platform:defaults:manage |  |  |  |

## event_responses (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_responses.list_event_responses | get | GET `channels/{channelId}/event-responses` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_alert_queue | get | GET `channels/{channelId}/event-responses/alert-queue` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_catalog | get | GET `channels/{channelId}/event-responses/catalog` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_overlay | get | GET `channels/{channelId}/event-responses/overlay` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.get_event_response | get | GET `channels/{channelId}/event-responses/{eventType}` | rbac:eventresponses:read, eventresponses:read |  |  |  |
| event_responses.upsert_event_response | do | PUT `channels/{channelId}/event-responses/{eventType}` | rbac:eventresponses:write, eventresponses:write |  |  |  |
| event_responses.reset_event_response | do | POST `channels/{channelId}/event-responses/{eventType}/reset` | rbac:eventresponses:write, eventresponses:write |  |  |  |
| event_responses.test_event_response | do | POST `channels/{channelId}/event-responses/{eventType}/test` | rbac:eventresponses:write, eventresponses:write |  |  |  |

## event_store (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_store.export | do | POST `event-store/channels/{channelId}/export` | rbac:eventstore:export, eventstore:export |  |  |  |
| event_store.import | do | POST `event-store/channels/{channelId}/import` | rbac:eventstore:import, eventstore:import |  |  |  |
| event_store.import_legacy | do | POST `event-store/channels/{channelId}/import-legacy` | rbac:eventstore:import:legacy, eventstore:import:legacy |  |  |  |
| event_store.read_journal | get | GET `event-store/channels/{channelId}/journal` | rbac:eventstore:journal:read, eventstore:journal:read |  |  |  |
| event_store.rebuild_projections | do | POST `event-store/channels/{channelId}/rebuild-projections` | rbac:eventstore:projection:rebuild, eventstore:projection:rebuild |  |  |  |
| event_store.replay | do | POST `event-store/channels/{channelId}/replay` | rbac:eventstore:replay:write, eventstore:replay:write |  |  |  |

## event_sub (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| event_sub.reconcile | do | POST `channels/{channelId}/eventsub/reconcile` | rbac:eventsub:subscribe, eventsub:subscribe |  |  |  |
| event_sub.create_subscription | do | POST `channels/{channelId}/eventsub/subscriptions` | rbac:eventsub:subscribe, eventsub:subscribe |  |  |  |
| event_sub.list_subscriptions | get | GET `channels/{channelId}/eventsub/subscriptions` | rbac:eventsub:read, eventsub:read |  |  |  |
| event_sub.delete_subscription | do | DELETE `channels/{channelId}/eventsub/subscriptions/{id:guid}` | rbac:eventsub:unsubscribe, eventsub:unsubscribe |  |  |  |

## favorite_emotes (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| favorite_emotes.add | do | PUT `users/me/favorite-emotes` | (none) |  |  |  |
| favorite_emotes.list | get | GET `users/me/favorite-emotes` | (none) |  |  |  |
| favorite_emotes.remove | do | DELETE `users/me/favorite-emotes/{provider}/{emoteId}` | (none) |  |  |  |

## feature_flag_admin (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| feature_flag_admin.list | get | GET `admin/feature-flags` | featureflag:write |  |  |  |
| feature_flag_admin.set_flag | do | PUT `admin/feature-flags` | featureflag:write |  |  |  |
| feature_flag_admin.list_overrides | get | GET `admin/feature-flags/overrides` | featureflag:write |  |  |  |
| feature_flag_admin.preview_global_toggle | get | GET `admin/feature-flags/{flagKey}/blast-radius` | featureflag:write |  |  |  |
| feature_flag_admin.remove_override | do | DELETE `admin/feature-flags/{flagKey}/overrides/{broadcasterId:guid}` | featureflag:write |  |  |  |
| feature_flag_admin.set_override | do | PUT `admin/feature-flags/{flagKey}/overrides/{broadcasterId:guid}` | featureflag:write |  |  |  |

## features (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| features.get_features | get | GET `channels/{channelId}/features` | rbac:feature:read, feature:read |  |  |  |
| features.toggle_feature | do | POST `channels/{channelId}/features/{featureKey}/toggle` | rbac:feature:write, feature:write |  |  |  |

## federation (7 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| federation.list_peers | get | GET `federation/peers` | audit:read |  |  |  |
| federation.register_peer | do | POST `federation/peers` | iam:manage |  |  |  |
| federation.get_peer | get | GET `federation/peers/{peerId:guid}` | audit:read |  |  |  |
| federation.add_peer_key | do | POST `federation/peers/{peerId:guid}/keys` | iam:manage |  |  |  |
| federation.deactivate_peer_key | do | DELETE `federation/peers/{peerId:guid}/keys/{keyId}` | iam:manage |  |  |  |
| federation.revoke_peer | do | POST `federation/peers/{peerId:guid}/revoke` | iam:manage |  |  |  |
| federation.trust_peer | do | POST `federation/peers/{peerId:guid}/trust` | iam:manage |  |  |  |

## game_sessions (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| game_sessions.list | get | GET `channels/{channelId}/games/sessions` | rbac:games:session:read, games:session:read |  |  |  |
| game_sessions.start | do | POST `channels/{channelId}/games/sessions` | rbac:games:session:start, games:session:start |  |  |  |
| game_sessions.get_active | get | GET `channels/{channelId}/games/sessions/active` | rbac:games:session:read, games:session:read |  |  |  |
| game_sessions.get_catalog | get | GET `channels/{channelId}/games/sessions/catalog` | rbac:games:session:read, games:session:read |  |  |  |
| game_sessions.cancel | do | DELETE `channels/{channelId}/games/sessions/{sessionId:guid}` | rbac:games:session:cancel, games:session:cancel |  |  |  |

## games (8 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| games.list_games | get | GET `channels/{channelId}/economy/games` | rbac:economy:games:read, economy:games:read |  |  |  |
| games.upsert_game | do | PUT `channels/{channelId}/economy/games` | rbac:economy:games:write, economy:games:write |  |  |  |
| games.grant_consent | do | POST `channels/{channelId}/economy/games/consent` | rbac:economy:consent:write, economy:consent:write |  |  |  |
| games.get_consent | get | GET `channels/{channelId}/economy/games/consent/{viewerUserId:guid}` | rbac:economy:consent:read, economy:consent:read |  |  |  |
| games.revoke_consent | do | DELETE `channels/{channelId}/economy/games/consent/{viewerUserId:guid}` | rbac:economy:consent:revoke, economy:consent:revoke |  |  |  |
| games.get_history | get | GET `channels/{channelId}/economy/games/history` | rbac:economy:games:history:read, economy:games:history:read |  |  |  |
| games.play | do | POST `channels/{channelId}/economy/games/{gameConfigId:guid}/play` | rbac:economy:games:play, economy:games:play |  |  |  |
| games.reset_game | do | POST `channels/{channelId}/economy/games/{gameType}/reset` | rbac:economy:games:write, economy:games:write |  |  |  |

## gdpr (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| gdpr.grant_consent | do | POST `gdpr/consents` | (none) |  |  |  |
| gdpr.list_consents | get | GET `gdpr/consents` | (none) |  |  |  |
| gdpr.withdraw_consent | do | DELETE `gdpr/consents/{consentType}` | (none) |  |  |  |
| gdpr.request_erasure | do | POST `gdpr/erasure` | (none) |  | Y |  |
| gdpr.preview_erasure | get | GET `gdpr/erasure/preview` | (none) |  |  |  |
| gdpr.export_data | get | GET `gdpr/export` | (none) |  |  |  |
| gdpr.request_opt_out | do | POST `gdpr/opt-out` | (none) |  |  |  |
| gdpr.list_requests | get | GET `gdpr/requests` | (none) |  |  |  |
| gdpr.get_request | get | GET `gdpr/requests/{id:guid}` | (none) |  |  |  |

## giveaway_code_pools (7 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| giveaway_code_pools.create | do | POST `giveaways/code-pools` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.list | get | GET `giveaways/code-pools` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.delete | do | DELETE `giveaways/code-pools/{poolId:guid}` | rbac:giveaways:codes:write, giveaways:codes:write |  | Y |  |
| giveaway_code_pools.get | get | GET `giveaways/code-pools/{poolId:guid}` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.get_delete_blast_radius | get | GET `giveaways/code-pools/{poolId:guid}/blast-radius` | rbac:giveaways:codes:write, giveaways:codes:write |  | Y |  |
| giveaway_code_pools.add_codes | do | POST `giveaways/code-pools/{poolId:guid}/codes` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |
| giveaway_code_pools.reveal_winner_code | get | GET `giveaways/{id:guid}/winners/{winnerId:guid}/code` | rbac:giveaways:codes:write, giveaways:codes:write |  |  |  |

## giveaways (12 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| giveaways.create | do | POST `giveaways` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.list | get | GET `giveaways` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.delete | do | DELETE `giveaways/{id:guid}` | rbac:giveaways:write, giveaways:write |  | Y |  |
| giveaways.get | get | GET `giveaways/{id:guid}` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.update | do | PUT `giveaways/{id:guid}` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.get_delete_blast_radius | get | GET `giveaways/{id:guid}/blast-radius` | rbac:giveaways:read, giveaways:read |  | Y |  |
| giveaways.close | do | POST `giveaways/{id:guid}/close` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.draw | do | POST `giveaways/{id:guid}/draw` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.entries | get | GET `giveaways/{id:guid}/entries` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.open | do | POST `giveaways/{id:guid}/open` | rbac:giveaways:write, giveaways:write |  |  |  |
| giveaways.winners | get | GET `giveaways/{id:guid}/winners` | rbac:giveaways:read, giveaways:read |  |  |  |
| giveaways.redraw | do | POST `giveaways/{id:guid}/winners/{winnerId:guid}/redraw` | rbac:giveaways:write, giveaways:write |  |  |  |

## guest_star (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| guest_star.create_session | do | POST `channels/{channelId:guid}/guest-star/session` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.get_session | get | GET `channels/{channelId:guid}/guest-star/session` | rbac:guest-star:read, guest-star:read |  |  |  |
| guest_star.end_session | do | DELETE `channels/{channelId:guid}/guest-star/sessions/{sessionId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.get_invites | get | GET `channels/{channelId:guid}/guest-star/sessions/{sessionId}/invites` | rbac:guest-star:read, guest-star:read |  |  |  |
| guest_star.send_invite | do | POST `channels/{channelId:guid}/guest-star/sessions/{sessionId}/invites` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.delete_invite | do | DELETE `channels/{channelId:guid}/guest-star/sessions/{sessionId}/invites/{guestTwitchUserId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.assign_slot | do | POST `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.delete_slot | do | DELETE `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots/{slotId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.move_slot | do | PATCH `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots/{slotId}` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.update_slot_settings | do | PATCH `channels/{channelId:guid}/guest-star/sessions/{sessionId}/slots/{slotId}/settings` | rbac:guest-star:write, guest-star:write |  |  |  |
| guest_star.get_settings | get | GET `channels/{channelId:guid}/guest-star/settings` | rbac:guest-star:read, guest-star:read |  |  |  |
| guest_star.update_settings | do | PUT `channels/{channelId:guid}/guest-star/settings` | rbac:guest-star:write, guest-star:write |  |  |  |

## import (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| import.import_stream_elements | do | POST `channels/{channelId}/import/streamelements` | rbac:commands:write, commands:write |  |  |  |

## inbound_webhook (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| inbound_webhook.receive | do | POST `webhooks/in/{token}` | (anonymous) |  |  | Y |

## integration_oauth (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| integration_oauth.get_status | get | GET `channels/{channelId}/integrations/status` | rbac:integration:read, integration:read |  |  |  |
| integration_oauth.connect | do | POST `channels/{channelId}/integrations/{provider}/connect` | rbac:integration:write, integration:write |  |  |  |
| integration_oauth.disconnect | do | POST `channels/{channelId}/integrations/{provider}/disconnect` | rbac:integration:write, integration:write |  |  |  |
| integration_oauth.callback | get | GET `integrations/{provider}/callback` | (anonymous) |  |  | Y |

## integrations (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| integrations.list_integrations | get | GET `channels/{channelId}/integrations` | rbac:integration:read, integration:read |  |  |  |
| integrations.clear_spotify_credentials | do | DELETE `channels/{channelId}/integrations/spotify/credentials` | rbac:integration:write, integration:write |  |  |  |
| integrations.get_spotify_credentials | get | GET `channels/{channelId}/integrations/spotify/credentials` | rbac:integration:read, integration:read |  |  |  |
| integrations.set_spotify_credentials | do | PUT `channels/{channelId}/integrations/spotify/credentials` | rbac:integration:write, integration:write |  |  |  |
| integrations.disconnect | do | DELETE `channels/{channelId}/integrations/{integrationId}` | rbac:integration:write, integration:write |  | Y |  |
| integrations.get_disconnect_blast_radius | get | GET `channels/{channelId}/integrations/{integrationId}/blast-radius` | rbac:integration:read, integration:read |  | Y |  |

## invites (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| invites.get_invite | get | GET `billing/invites/{code}` | (anonymous) |  |  | Y |

## ipc_dev_mode (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| ipc_dev_mode.get_enabled | get | GET `system/ipc` | system:ipc:manage |  |  |  |
| ipc_dev_mode.create_key | do | POST `system/ipc/keys` | system:ipc:manage |  |  |  |
| ipc_dev_mode.list_keys | get | GET `system/ipc/keys` | system:ipc:manage |  |  |  |
| ipc_dev_mode.revoke_key | do | DELETE `system/ipc/keys/{keyId:guid}` | system:ipc:manage |  |  |  |

## kick_webhook (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| kick_webhook.receive | do | POST `webhooks/kick` | (anonymous) |  |  | Y |

## live_ops (22 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| live_ops.start_commercial | do | POST `channels/{channelId}/live-ops/ads/commercial` | rbac:live-ops:ads:write, live-ops:ads:write |  |  |  |
| live_ops.get_ad_schedule | get | GET `channels/{channelId}/live-ops/ads/schedule` | rbac:live-ops:ads:read, live-ops:ads:read |  |  |  |
| live_ops.snooze_next_ad | do | POST `channels/{channelId}/live-ops/ads/snooze` | rbac:live-ops:ads:write, live-ops:ads:write |  |  |  |
| live_ops.create_clip | do | POST `channels/{channelId}/live-ops/clips` | rbac:live-ops:clips:write, live-ops:clips:write |  |  |  |
| live_ops.create_stream_marker | do | POST `channels/{channelId}/live-ops/markers` | rbac:live-ops:marker:create, live-ops:marker:create |  |  |  |
| live_ops.create_poll | do | POST `channels/{channelId}/live-ops/polls` | rbac:live-ops:polls:write, live-ops:polls:write |  |  |  |
| live_ops.get_polls | get | GET `channels/{channelId}/live-ops/polls` | rbac:live-ops:polls:read, live-ops:polls:read |  |  |  |
| live_ops.end_poll | do | PATCH `channels/{channelId}/live-ops/polls/{pollId}/end` | rbac:live-ops:polls:write, live-ops:polls:write |  |  |  |
| live_ops.create_prediction | do | POST `channels/{channelId}/live-ops/predictions` | rbac:live-ops:predictions:write, live-ops:predictions:write |  |  |  |
| live_ops.get_predictions | get | GET `channels/{channelId}/live-ops/predictions` | rbac:live-ops:predictions:read, live-ops:predictions:read |  |  |  |
| live_ops.end_prediction | do | PATCH `channels/{channelId}/live-ops/predictions/{predictionId}/end` | rbac:live-ops:predictions:write, live-ops:predictions:write |  |  |  |
| live_ops.cancel_raid | do | DELETE `channels/{channelId}/live-ops/raids` | rbac:live-ops:raids:write, live-ops:raids:write |  |  |  |
| live_ops.start_raid | do | POST `channels/{channelId}/live-ops/raids` | rbac:live-ops:raids:write, live-ops:raids:write |  |  |  |
| live_ops.get_raid_scoring_rules | get | GET `channels/{channelId}/live-ops/raids/scoring-rules` | rbac:live-ops:raids:read, live-ops:raids:read |  |  |  |
| live_ops.update_raid_scoring_rules | do | PUT `channels/{channelId}/live-ops/raids/scoring-rules` | rbac:live-ops:raids:write, live-ops:raids:write |  |  |  |
| live_ops.get_schedule | get | GET `channels/{channelId}/live-ops/schedule` | rbac:live-ops:schedule:read, live-ops:schedule:read |  |  |  |
| live_ops.get_schedule_icalendar | get | GET `channels/{channelId}/live-ops/schedule/icalendar` | rbac:live-ops:schedule:read, live-ops:schedule:read |  |  |  |
| live_ops.subscribe_schedule_icalendar | get | GET `channels/{channelId}/live-ops/schedule/icalendar/subscribe` | (anonymous) |  |  | Y |
| live_ops.create_schedule_segment | do | POST `channels/{channelId}/live-ops/schedule/segment` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |
| live_ops.delete_schedule_segment | do | DELETE `channels/{channelId}/live-ops/schedule/segment/{segmentId}` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |
| live_ops.update_schedule_segment | do | PATCH `channels/{channelId}/live-ops/schedule/segment/{segmentId}` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |
| live_ops.update_schedule_settings | do | PUT `channels/{channelId}/live-ops/schedule/settings` | rbac:live-ops:schedule:write, live-ops:schedule:write |  |  |  |

## marketplace (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| marketplace.search_items | get | GET `channels/{channelId}/marketplace/items` | rbac:bundles:read, bundles:read |  |  |  |
| marketplace.get_item | get | GET `channels/{channelId}/marketplace/items/{itemId}` | rbac:bundles:read, bundles:read |  |  |  |
| marketplace.install_item | do | POST `channels/{channelId}/marketplace/items/{itemId}/install` | rbac:bundles:import, bundles:import |  |  |  |
| marketplace.publish | do | POST `channels/{channelId}/marketplace/publish` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.clear_publisher_token | do | DELETE `channels/{channelId}/marketplace/publisher-token` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.get_publisher_token_status | get | GET `channels/{channelId}/marketplace/publisher-token` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.set_publisher_token | do | PUT `channels/{channelId}/marketplace/publisher-token` | rbac:bundles:publish, bundles:publish |  |  |  |
| marketplace.get_submission | get | GET `channels/{channelId}/marketplace/submissions/{submissionId}` | rbac:bundles:publish, bundles:publish |  |  |  |

## media_share (10 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| media_share.get_config | get | GET `media-share/config` | rbac:media:read, media:read |  |  |  |
| media_share.update_config | do | PUT `media-share/config` | rbac:media:write, media:write |  |  |  |
| media_share.get_next | get | GET `media-share/next` | rbac:media:read, media:read |  |  |  |
| media_share.get_player | get | GET `media-share/player` | rbac:media:read, media:read |  |  |  |
| media_share.get_queue | get | GET `media-share/queue` | rbac:media:read, media:read |  |  |  |
| media_share.approve | do | POST `media-share/{id:guid}/approve` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.mark_played | do | POST `media-share/{id:guid}/played` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.reject | do | POST `media-share/{id:guid}/reject` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.reorder | do | POST `media-share/{id:guid}/reorder` | rbac:media:moderate, media:moderate |  |  |  |
| media_share.skip | do | POST `media-share/{id:guid}/skip` | rbac:media:moderate, media:moderate |  |  |  |

## moderation (80 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| moderation.list_actions | get | GET `channels/{channelId}/moderation/actions` | rbac:moderation:action:read, moderation:action:read |  |  |  |
| moderation.perform_action | do | POST `channels/{channelId}/moderation/actions` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.ban_user | do | POST `channels/{channelId}/moderation/actions/ban` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.mass_ban | do | POST `channels/{channelId}/moderation/actions/mass-ban` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.list_mass_ban_batches | get | GET `channels/{channelId}/moderation/actions/mass-ban/batches` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.preview_mass_ban | get | GET `channels/{channelId}/moderation/actions/mass-ban/channels` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.list_mass_ban_opt_ins | get | GET `channels/{channelId}/moderation/actions/mass-ban/opt-ins` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.opt_in_mass_ban_channel | do | PUT `channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin}` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.remove_mass_ban_opt_in | do | DELETE `channels/{channelId}/moderation/actions/mass-ban/opt-ins/{broadcasterLogin}` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.unban_user_scoped | do | POST `channels/{channelId}/moderation/actions/unban` | rbac:moderation:unban, moderation:unban |  |  |  |
| moderation.get_auto_shoutout | get | GET `channels/{channelId}/moderation/auto-shoutout` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_auto_shoutout | do | PUT `channels/{channelId}/moderation/auto-shoutout` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_automod_config | get | GET `channels/{channelId}/moderation/automod` | rbac:moderation:automod:read, moderation:automod:read |  |  |  |
| moderation.save_automod_config | do | POST `channels/{channelId}/moderation/automod` | rbac:moderation:automod:write, moderation:automod:write |  |  |  |
| moderation.list_auto_mod_queue | get | GET `channels/{channelId}/moderation/automod/queue` | rbac:moderation:queue:read, moderation:queue:read |  |  |  |
| moderation.resolve_auto_mod_queue_item | do | POST `channels/{channelId}/moderation/automod/queue/{queueItemId:guid}/resolve` | rbac:moderation:queue:resolve, moderation:queue:resolve |  |  |  |
| moderation.get_twitch_auto_mod_settings | get | GET `channels/{channelId}/moderation/automod/twitch` | rbac:moderation:automod:twitch:read, moderation:automod:twitch:read |  |  |  |
| moderation.update_twitch_auto_mod_settings | do | PUT `channels/{channelId}/moderation/automod/twitch` | rbac:moderation:automod:twitch:manage, moderation:automod:twitch:manage |  |  |  |
| moderation.get_banned_users | get | GET `channels/{channelId}/moderation/bans` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.unban_user | do | DELETE `channels/{channelId}/moderation/bans/{userId}` | rbac:moderation:unban, moderation:unban |  |  |  |
| moderation.add_blocked_term | do | POST `channels/{channelId}/moderation/blocked-terms` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.get_blocked_terms | get | GET `channels/{channelId}/moderation/blocked-terms` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| moderation.add_blocked_term_everywhere | do | POST `channels/{channelId}/moderation/blocked-terms/all-moderated` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.remove_blocked_term_everywhere | do | DELETE `channels/{channelId}/moderation/blocked-terms/all-moderated/{term}` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.remove_blocked_term | do | DELETE `channels/{channelId}/moderation/blocked-terms/{term}` | rbac:moderation:blocklist:write, moderation:blocklist:write |  |  |  |
| moderation.clear_chat | do | POST `channels/{channelId}/moderation/chat/clear` | rbac:moderation:delete_message, moderation:delete_message |  |  |  |
| moderation.get_escalation_policy | get | GET `channels/{channelId}/moderation/escalation` | rbac:moderation:escalation:read, moderation:escalation:read |  |  |  |
| moderation.upsert_escalation_policy | do | PUT `channels/{channelId}/moderation/escalation` | rbac:moderation:escalation:write, moderation:escalation:write |  |  |  |
| moderation.reset_escalation | do | POST `channels/{channelId}/moderation/escalation/users/{userId:guid}/reset` | rbac:moderation:escalation:write, moderation:escalation:write |  |  |  |
| moderation.get_history | get | GET `channels/{channelId}/moderation/history` | rbac:moderation:history:read, moderation:history:read |  |  |  |
| moderation.get_history_for_user | get | GET `channels/{channelId}/moderation/history/{userId:guid}` | rbac:moderation:history:read, moderation:history:read |  |  |  |
| moderation.add_history_note | do | POST `channels/{channelId}/moderation/history/{userId:guid}/notes` | rbac:moderation:history:write, moderation:history:write |  |  |  |
| moderation.get_mod_log | get | GET `channels/{channelId}/moderation/log` | rbac:moderation:action:read, moderation:action:read |  |  |  |
| moderation.get_mass_ban_opt_in | get | GET `channels/{channelId}/moderation/mass-ban-opt-in` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_mass_ban_opt_in | do | PUT `channels/{channelId}/moderation/mass-ban-opt-in` | rbac:moderation:massban:optout, moderation:massban:optout |  |  |  |
| moderation.add_moderator | do | POST `channels/{channelId}/moderation/moderators` | rbac:moderation:moderator:write, moderation:moderator:write |  |  |  |
| moderation.get_moderators | get | GET `channels/{channelId}/moderation/moderators` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.remove_moderator | do | DELETE `channels/{channelId}/moderation/moderators/{userId}` | rbac:moderation:moderator:write, moderation:moderator:write |  |  |  |
| moderation.get_network_block_opt_in | get | GET `channels/{channelId}/moderation/network-block-opt-in` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_network_block_opt_in | do | PUT `channels/{channelId}/moderation/network-block-opt-in` | rbac:moderation:networkblock:optin, moderation:networkblock:optin |  |  |  |
| moderation.delete_user_note | do | DELETE `channels/{channelId}/moderation/notes/{noteId:int}` | rbac:moderation:note:write, moderation:note:write |  |  |  |
| moderation.update_user_note | do | PUT `channels/{channelId}/moderation/notes/{noteId:int}` | rbac:moderation:note:write, moderation:note:write |  |  |  |
| moderation.list_nuke_batches | get | GET `channels/{channelId}/moderation/nuke` | rbac:moderation:nuke:read, moderation:nuke:read |  |  |  |
| moderation.nuke | do | POST `channels/{channelId}/moderation/nuke` | rbac:moderation:nuke, moderation:nuke |  |  |  |
| moderation.revert_nuke | do | POST `channels/{channelId}/moderation/nuke/{batchId:guid}/revert` | rbac:moderation:nuke, moderation:nuke |  |  |  |
| moderation.get_protection_status | get | GET `channels/{channelId}/moderation/protection-status` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.file_report | do | POST `channels/{channelId}/moderation/reports` | rbac:moderation:report:file, moderation:report:file |  |  |  |
| moderation.list_reports | get | GET `channels/{channelId}/moderation/reports` | rbac:moderation:report:read, moderation:report:read |  |  |  |
| moderation.resolve_report | do | PATCH `channels/{channelId}/moderation/reports/{reportId:guid}` | rbac:moderation:report:triage, moderation:report:triage |  |  |  |
| moderation.create_rule | do | POST `channels/{channelId}/moderation/rules` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| moderation.list_rules | get | GET `channels/{channelId}/moderation/rules` | rbac:moderation:filter:read, moderation:filter:read |  |  |  |
| moderation.delete_rule | do | DELETE `channels/{channelId}/moderation/rules/{ruleId:int}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| moderation.update_rule | do | PUT `channels/{channelId}/moderation/rules/{ruleId:int}` | rbac:moderation:filter:write, moderation:filter:write |  |  |  |
| moderation.get_shared_ban_settings | get | GET `channels/{channelId}/moderation/shared-bans` | rbac:moderation:sharedban:read, moderation:sharedban:read |  |  |  |
| moderation.save_shared_ban_settings | do | PUT `channels/{channelId}/moderation/shared-bans` | rbac:moderation:sharedban:write, moderation:sharedban:write |  |  |  |
| moderation.add_shared_ban_trusted_channel | do | POST `channels/{channelId}/moderation/shared-bans/trusted` | rbac:moderation:sharedban:write, moderation:sharedban:write |  |  |  |
| moderation.remove_shared_ban_trusted_channel | do | DELETE `channels/{channelId}/moderation/shared-bans/trusted/{trustedChannelId:guid}` | rbac:moderation:sharedban:write, moderation:sharedban:write |  |  |  |
| moderation.get_shield_mode | get | GET `channels/{channelId}/moderation/shield` | rbac:moderation:shieldmode:read, moderation:shieldmode:read |  |  |  |
| moderation.set_shield_mode | do | PATCH `channels/{channelId}/moderation/shield` | rbac:moderation:shieldmode:write, moderation:shieldmode:write |  |  |  |
| moderation.shoutout | do | POST `channels/{channelId}/moderation/shoutout` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_shoutout_overrides | get | GET `channels/{channelId}/moderation/shoutout-overrides` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_shoutout_override | do | PUT `channels/{channelId}/moderation/shoutout-overrides` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.delete_shoutout_override | do | DELETE `channels/{channelId}/moderation/shoutout-overrides/{targetTwitchUserId}` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_shoutout_suggestions | get | GET `channels/{channelId}/moderation/shoutout-suggestions` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.dismiss_shoutout_suggestion | do | POST `channels/{channelId}/moderation/shoutout-suggestions/{twitchUserId}/dismiss` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_shoutout_template | get | GET `channels/{channelId}/moderation/shoutout-template` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_shoutout_template | do | PUT `channels/{channelId}/moderation/shoutout-template` | rbac:moderation:shoutout, moderation:shoutout |  |  |  |
| moderation.get_own_name_spam_removal | get | GET `channels/{channelId}/moderation/spam-defense/own-name-removal` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.set_own_name_spam_removal | do | PUT `channels/{channelId}/moderation/spam-defense/own-name-removal` | rbac:moderation:ban, moderation:ban |  |  |  |
| moderation.get_stats | get | GET `channels/{channelId}/moderation/stats` | rbac:moderation:read, moderation:read |  |  |  |
| moderation.set_suspicious_status | do | POST `channels/{channelId}/moderation/suspicious` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.clear_suspicious_status | do | DELETE `channels/{channelId}/moderation/suspicious/{userId}` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.get_unban_requests | get | GET `channels/{channelId}/moderation/unban-requests` | rbac:moderation:unbanrequest:read, moderation:unbanrequest:read |  |  |  |
| moderation.resolve_unban_request | do | POST `channels/{channelId}/moderation/unban-requests/{unbanRequestId}/resolve` | rbac:moderation:unbanrequest:resolve, moderation:unbanrequest:resolve |  |  |  |
| moderation.get_user_context | get | GET `channels/{channelId}/moderation/users/{userId}/context` | rbac:moderation:usercontext:read, moderation:usercontext:read |  |  |  |
| moderation.add_user_note | do | POST `channels/{channelId}/moderation/users/{userId}/notes` | rbac:moderation:note:write, moderation:note:write |  |  |  |
| moderation.list_user_notes | get | GET `channels/{channelId}/moderation/users/{userId}/notes` | rbac:moderation:usercontext:read, moderation:usercontext:read |  |  |  |
| moderation.clear_moderation_standing | do | DELETE `channels/{channelId}/moderation/users/{userId}/standing` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.set_moderation_standing | do | POST `channels/{channelId}/moderation/users/{userId}/standing` | rbac:moderation:suspicioususer:write, moderation:suspicioususer:write |  |  |  |
| moderation.warn_user | do | POST `channels/{channelId}/moderation/warn` | rbac:moderation:warn, moderation:warn |  |  |  |

## music (31 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| music.block_track | do | POST `channels/{channelId}/music/blocked-tracks` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.list_blocked_tracks | get | GET `channels/{channelId}/music/blocked-tracks` | rbac:music:config:read, music:config:read |  |  |  |
| music.unblock_track | do | DELETE `channels/{channelId}/music/blocked-tracks/{blockedTrackId:guid}` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.get_config | get | GET `channels/{channelId}/music/config` | rbac:music:config:read, music:config:read |  |  |  |
| music.update_config | do | PUT `channels/{channelId}/music/config` | rbac:music:config:write, music:config:write |  |  |  |
| music.get_config_defaults | get | GET `channels/{channelId}/music/config/defaults` | rbac:music:config:read, music:config:read |  |  |  |
| music.get_devices | get | GET `channels/{channelId}/music/devices` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.get_history | get | GET `channels/{channelId}/music/history` | rbac:music:config:read, music:config:read |  |  |  |
| music.get_now_playing | get | GET `channels/{channelId}/music/now-playing` | rbac:music:queue:read, music:queue:read |  |  |  |
| music.pause | do | POST `channels/{channelId}/music/pause` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.play_context | do | POST `channels/{channelId}/music/play-context` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.get_playlists | get | GET `channels/{channelId}/music/playlists` | rbac:music:library:write, music:library:write |  |  |  |
| music.previous | do | POST `channels/{channelId}/music/previous` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.add_to_queue | do | POST `channels/{channelId}/music/queue` | rbac:music:request:submit, music:request:submit |  |  |  |
| music.get_queue | get | GET `channels/{channelId}/music/queue` | rbac:music:queue:read, music:queue:read |  |  |  |
| music.remove_requester_songs | do | POST `channels/{channelId}/music/queue/remove-by-requester` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.set_requests_open | do | PUT `channels/{channelId}/music/queue/requests-open` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.remove_from_queue | do | DELETE `channels/{channelId}/music/queue/{position:int}` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.ban_queued_track | do | POST `channels/{channelId}/music/queue/{position:int}/ban` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.move_in_queue | do | POST `channels/{channelId}/music/queue/{position:int}/move` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.promote_to_top | do | POST `channels/{channelId}/music/queue/{position:int}/promote` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.set_repeat | do | PATCH `channels/{channelId}/music/repeat` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.resume | do | POST `channels/{channelId}/music/resume` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.seek | do | POST `channels/{channelId}/music/seek` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.set_shuffle | do | PATCH `channels/{channelId}/music/shuffle` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.skip | do | POST `channels/{channelId}/music/skip` | rbac:music:queue:moderate, music:queue:moderate |  |  |  |
| music.get_sr_page_token | get | GET `channels/{channelId}/music/sr-page-token` | rbac:music:token:read, music:token:read |  |  |  |
| music.rotate_sr_page_token | do | POST `channels/{channelId}/music/sr-page-token/rotate` | rbac:music:token:rotate, music:token:rotate |  |  |  |
| music.get_top_requesters | get | GET `channels/{channelId}/music/top-requesters` | rbac:music:config:read, music:config:read |  |  |  |
| music.transfer | do | POST `channels/{channelId}/music/transfer` | rbac:music:remote:control, music:remote:control |  |  |  |
| music.set_volume | do | PUT `channels/{channelId}/music/volume` | rbac:music:remote:control, music:remote:control |  |  |  |

## notifications (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| notifications.get_action_required_items | get | GET `channels/{channelId}/notifications/action-required` | rbac:dashboard:read, dashboard:read |  |  |  |
| notifications.dismiss_action_required_items | do | POST `channels/{channelId}/notifications/action-required/dismiss` | rbac:notifications:dismiss, notifications:dismiss |  |  |  |

## oauth_relay (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| oauth_relay.get | get | GET `oauth-relay` | (anonymous) |  |  | Y |
| oauth_relay.get_script | get | GET `oauth-relay.js` | (anonymous) |  |  | Y |

## obs (44 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| obs.rotate_bridge_token | do | POST `channels/{channelId:guid}/obs/bridge/rotate-token` | rbac:obs:config:write, obs:config:write |  |  |  |
| obs.get_bridge_setup | get | GET `channels/{channelId:guid}/obs/bridge/setup` | rbac:obs:config:write, obs:config:write |  |  |  |
| obs.get_bridge_status | get | GET `channels/{channelId:guid}/obs/bridge/status` | rbac:obs:config:read, obs:config:read |  |  |  |
| obs.get_connection | get | GET `channels/{channelId:guid}/obs/connection` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.upsert_connection | do | PUT `channels/{channelId:guid}/obs/connection` | rbac:obs:config:write, obs:config:write |  |  |  |
| obs.get_hotkeys | get | GET `channels/{channelId:guid}/obs/hotkeys` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.trigger_hotkey | do | POST `channels/{channelId:guid}/obs/hotkeys/trigger` | rbac:obs:control, obs:control |  |  |  |
| obs.get_inputs | get | GET `channels/{channelId:guid}/obs/inputs` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.trigger_media_action | do | POST `channels/{channelId:guid}/obs/inputs/media` | rbac:obs:control, obs:control |  |  |  |
| obs.set_input_mute | do | POST `channels/{channelId:guid}/obs/inputs/mute` | rbac:obs:control, obs:control |  |  |  |
| obs.refresh_browser_input | do | POST `channels/{channelId:guid}/obs/inputs/refresh-browser` | rbac:obs:control, obs:control |  |  |  |
| obs.set_input_volume | do | POST `channels/{channelId:guid}/obs/inputs/volume` | rbac:obs:control, obs:control |  |  |  |
| obs.install_overlays | do | POST `channels/{channelId:guid}/obs/overlays/install` | rbac:obs:control, obs:control |  |  |  |
| obs.probe | get | GET `channels/{channelId:guid}/obs/probe` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.get_profiles | get | GET `channels/{channelId:guid}/obs/profiles` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_current_profile | do | POST `channels/{channelId:guid}/obs/profiles/current` | rbac:obs:control, obs:control |  |  |  |
| obs.set_recording | do | POST `channels/{channelId:guid}/obs/recording` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.set_replay_buffer | do | POST `channels/{channelId:guid}/obs/replay-buffer` | rbac:obs:control, obs:control |  |  |  |
| obs.save_replay_buffer | do | POST `channels/{channelId:guid}/obs/replay-buffer/save` | rbac:obs:control, obs:control |  |  |  |
| obs.raw_request | do | POST `channels/{channelId:guid}/obs/request` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.raw_request_batch | do | POST `channels/{channelId:guid}/obs/request/batch` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.call_vendor | do | POST `channels/{channelId:guid}/obs/request/vendor` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.switch_scene | do | POST `channels/{channelId:guid}/obs/scene` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scene_collections | get | GET `channels/{channelId:guid}/obs/scene-collections` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_current_scene_collection | do | POST `channels/{channelId:guid}/obs/scene-collections/current` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scene_items | get | GET `channels/{channelId:guid}/obs/scene-items` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_scene_item_enabled | do | POST `channels/{channelId:guid}/obs/scene-items/enabled` | rbac:obs:control, obs:control |  |  |  |
| obs.set_scene_item_locked | do | POST `channels/{channelId:guid}/obs/scene-items/locked` | rbac:obs:control, obs:control |  |  |  |
| obs.set_source_visibility | do | POST `channels/{channelId:guid}/obs/scene-items/visibility` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scene_transitions | get | GET `channels/{channelId:guid}/obs/scene-transitions` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_current_transition | do | POST `channels/{channelId:guid}/obs/scene-transitions/current` | rbac:obs:control, obs:control |  |  |  |
| obs.set_preview_scene | do | POST `channels/{channelId:guid}/obs/scene/preview` | rbac:obs:control, obs:control |  |  |  |
| obs.get_scenes | get | GET `channels/{channelId:guid}/obs/scenes` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.get_source_filters | get | GET `channels/{channelId:guid}/obs/source-filters` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_filter_enabled | do | POST `channels/{channelId:guid}/obs/source-filters/enabled` | rbac:obs:control, obs:control |  |  |  |
| obs.capture_screenshot | do | POST `channels/{channelId:guid}/obs/source-screenshot` | rbac:obs:control, obs:control |  |  |  |
| obs.get_state | get | GET `channels/{channelId:guid}/obs/state` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.get_stats | get | GET `channels/{channelId:guid}/obs/stats` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_streaming | do | POST `channels/{channelId:guid}/obs/streaming` | rbac:obs:control:broadcast, obs:control:broadcast |  |  |  |
| obs.get_studio_mode | get | GET `channels/{channelId:guid}/obs/studio-mode` | rbac:obs:scene:read, obs:scene:read |  |  |  |
| obs.set_studio_mode | do | POST `channels/{channelId:guid}/obs/studio-mode` | rbac:obs:control, obs:control |  |  |  |
| obs.trigger_studio_transition | do | POST `channels/{channelId:guid}/obs/studio-mode/transition` | rbac:obs:control, obs:control |  |  |  |
| obs.set_virtual_cam | do | POST `channels/{channelId:guid}/obs/virtual-cam` | rbac:obs:control, obs:control |  |  |  |
| obs.get_virtual_cam_status | get | GET `channels/{channelId:guid}/obs/virtual-cam/status` | rbac:obs:scene:read, obs:scene:read |  |  |  |

## obs_bridge_host (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| obs_bridge_host.get | get | GET `obs-bridge` | (anonymous) |  |  | Y |

## overlay (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay.get_bundle | get | GET `overlay/bundle/{widgetId}` | (anonymous) |  |  | Y |
| overlay.get_manifest | get | GET `overlay/manifest` | (anonymous) |  |  | Y |
| overlay.get_now_playing_snapshot | get | GET `overlay/now-playing` | (anonymous) |  |  | Y |
| overlay.get_queue_snapshot | get | GET `overlay/queue` | (anonymous) |  |  | Y |
| overlay.get_spotify_playback_token | get | GET `overlay/spotify-token` | (anonymous) |  |  | Y |
| overlay.get_script_storage_value | get | GET `overlay/storage/{key}` | (anonymous) |  |  | Y |
| overlay.get_stream_stats | get | GET `overlay/stream-stats` | (anonymous) |  |  | Y |
| overlay.render_template | get | GET `overlay/template-render` | (anonymous) |  |  | Y |

## overlay_drop_pack (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_drop_pack.get | get | GET `overlay/drop-packs/{packId}/{file}` | (anonymous) |  |  | Y |

## overlay_host (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_host.get | get | GET `overlay` | (anonymous) |  |  | Y |

## overlay_images (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_images.get | get | GET `overlay/images` | (anonymous) |  |  | Y |

## overlay_sdk (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_sdk.get | get | GET `overlay/sdk.js` | (anonymous) |  |  | Y |

## overlay_theme (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_theme.get_stylesheet | get | GET `overlay/theme.css` | (anonymous) |  |  | Y |
| overlay_theme.get_font | get | GET `overlay/theme/font-{range}.woff2` | (anonymous) |  |  | Y |

## overlay_theme_color (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_theme_color.get | get | GET `overlay-theme-color` | rbac:widget:read, widget:read |  |  |  |
| overlay_theme_color.update | do | PUT `overlay-theme-color` | rbac:widget:write, widget:write |  |  |  |

## overlay_ticket (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_ticket.issue_ticket | do | POST `overlay/ticket` | (anonymous) |  |  | Y |

## overlay_vue_runtime (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| overlay_vue_runtime.get | get | GET `overlay/vue.js` | (anonymous) |  |  | Y |

## permissions (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| permissions.grant_permission | do | POST `channels/{channelId}/permissions` | rbac:roles:manage, roles:manage |  |  |  |
| permissions.list_permissions | get | GET `channels/{channelId}/permissions` | rbac:roles:read, roles:read |  |  |  |
| permissions.revoke_permission | do | DELETE `channels/{channelId}/permissions/{userId}` | rbac:roles:manage, roles:manage |  |  |  |

## permits (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| permits.list | get | GET `channels/{channelId}/permits` | rbac:roles:read, roles:read |  |  |  |
| permits.grant_capability | do | POST `channels/{channelId}/permits/capability` | rbac:permit:issue, permit:issue |  |  |  |
| permits.grant_role | do | POST `channels/{channelId}/permits/role` | rbac:permit:issue, permit:issue |  |  |  |
| permits.revoke | do | DELETE `channels/{channelId}/permits/{userId:guid}` | rbac:permit:issue, permit:issue |  |  |  |

## pick_lists (7 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pick_lists.create_pick_list | do | POST `picklists` | rbac:picklists:write, picklists:write |  |  |  |
| pick_lists.list_pick_lists | get | GET `picklists` | rbac:picklists:read, picklists:read |  |  |  |
| pick_lists.delete_pick_list | do | DELETE `picklists/{id:guid}` | rbac:picklists:delete, picklists:delete |  | Y |  |
| pick_lists.get_pick_list | get | GET `picklists/{id:guid}` | rbac:picklists:read, picklists:read |  |  |  |
| pick_lists.update_pick_list | do | PUT `picklists/{id:guid}` | rbac:picklists:write, picklists:write |  |  |  |
| pick_lists.get_delete_blast_radius | get | GET `picklists/{id:guid}/blast-radius` | rbac:picklists:read, picklists:read |  | Y |  |
| pick_lists.preview_pick | get | GET `picklists/{id:guid}/pick` | rbac:picklists:read, picklists:read |  |  |  |

## pipeline_executions (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pipeline_executions.list_executions | get | GET `channels/{channelId}/pipeline-executions` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipeline_executions.get_execution | get | GET `channels/{channelId}/pipeline-executions/{id:long}` | rbac:pipelines:read, pipelines:read |  |  |  |

## pipeline_options (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pipeline_options.get_options | get | GET `pipelines/options/{kind}` | rbac:pipelines:read, pipelines:read |  |  |  |

## pipelines (11 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pipelines.create_pipeline | do | POST `channels/{channelId}/pipelines` | rbac:pipelines:write, pipelines:write |  |  |  |
| pipelines.list_pipelines | get | GET `channels/{channelId}/pipelines` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.list_action_catalogue | get | GET `channels/{channelId}/pipelines/actions` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.validate_pipeline | do | POST `channels/{channelId}/pipelines/validate` | rbac:pipelines:validate, pipelines:validate |  |  |  |
| pipelines.delete_pipeline | do | DELETE `channels/{channelId}/pipelines/{id:guid}` | rbac:pipelines:write, pipelines:write |  | Y |  |
| pipelines.get_pipeline | get | GET `channels/{channelId}/pipelines/{id:guid}` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.update_pipeline | do | PUT `channels/{channelId}/pipelines/{id:guid}` | rbac:pipelines:write, pipelines:write |  |  |  |
| pipelines.get_pipeline_blast_radius | get | GET `channels/{channelId}/pipelines/{id:guid}/blast-radius` | rbac:pipelines:write, pipelines:write |  | Y |  |
| pipelines.get_platform_default | get | GET `channels/{channelId}/pipelines/{id:guid}/platform-default` | rbac:pipelines:read, pipelines:read |  |  |  |
| pipelines.restore_platform_default | do | POST `channels/{channelId}/pipelines/{id:guid}/platform-default/restore` | rbac:pipelines:write, pipelines:write |  |  |  |
| pipelines.test_run_pipeline | do | POST `channels/{channelId}/pipelines/{id:guid}/test-run` | rbac:pipelines:write, pipelines:write |  |  |  |

## platform_admin (19 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_admin.end_tenant_access | do | DELETE `admin/access/{accessGrantId:guid}` | tenant:access |  |  |  |
| platform_admin.search_audit | get | GET `admin/audit` | audit:read |  |  |  |
| platform_admin.end_impersonation | do | DELETE `admin/impersonation/{accessGrantId:guid}` | user:impersonate |  |  |  |
| platform_admin.get_support_contact | get | GET `admin/support-contact` | tenant:read |  |  |  |
| platform_admin.set_support_contact | do | PUT `admin/support-contact` | tenant:suspend |  |  |  |
| platform_admin.list_tenants | get | GET `admin/tenants` | tenant:read |  |  |  |
| platform_admin.get_tenant | get | GET `admin/tenants/{broadcasterId:guid}` | tenant:read |  |  |  |
| platform_admin.begin_tenant_access | do | POST `admin/tenants/{broadcasterId:guid}/access` | tenant:access |  |  |  |
| platform_admin.erase_tenant | do | POST `admin/tenants/{broadcasterId:guid}/erase` | tenant:erase |  | Y |  |
| platform_admin.preview_erase_tenant | get | GET `admin/tenants/{broadcasterId:guid}/erase/preview` | tenant:erase |  |  |  |
| platform_admin.export_tenant | get | GET `admin/tenants/{broadcasterId:guid}/export` | tenant:erase |  |  |  |
| platform_admin.list_tenant_limit_overrides | get | GET `admin/tenants/{broadcasterId:guid}/limits` | tenant:read |  |  |  |
| platform_admin.set_tenant_limit_override | do | PUT `admin/tenants/{broadcasterId:guid}/limits` | tenant:quota:manage |  |  |  |
| platform_admin.clear_tenant_limit_override | do | DELETE `admin/tenants/{broadcasterId:guid}/limits/{limitKey}` | tenant:quota:manage |  |  |  |
| platform_admin.list_tenant_members | get | GET `admin/tenants/{broadcasterId:guid}/members` | tenant:read |  |  |  |
| platform_admin.reinstate_tenant | do | POST `admin/tenants/{broadcasterId:guid}/reinstate` | tenant:suspend |  |  |  |
| platform_admin.force_remigration | do | POST `admin/tenants/{broadcasterId:guid}/remigrate` | tenant:remigrate |  |  |  |
| platform_admin.suspend_tenant | do | POST `admin/tenants/{broadcasterId:guid}/suspend` | tenant:suspend |  |  |  |
| platform_admin.impersonate | do | POST `admin/users/{userId:guid}/impersonate` | user:impersonate |  |  |  |

## platform_analytics (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_analytics.get_stats | get | GET `platform/analytics/stats` | platform:analytics:read |  |  |  |

## platform_audio_assets (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_audio_assets.list | get | GET `platform/content/audio-assets` | content:read |  |  |  |
| platform_audio_assets.upload | do | POST `platform/content/audio-assets` | content:author |  |  |  |
| platform_audio_assets.delete | do | DELETE `platform/content/audio-assets/{id:guid}` | content:author |  |  |  |

## platform_content (10 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_content.create_definition | do | POST `platform/content/definitions` | content:author |  |  |  |
| platform_content.list_definitions | get | GET `platform/content/definitions` | content:read |  |  |  |
| platform_content.get_definition | get | GET `platform/content/definitions/{id:guid}` | content:read |  |  |  |
| platform_content.retire_definition | do | DELETE `platform/content/definitions/{id:guid}` | content:author |  |  |  |
| platform_content.draft_version | do | POST `platform/content/definitions/{id:guid}/versions` | content:author |  |  |  |
| platform_content.get_version | get | GET `platform/content/definitions/{id:guid}/versions/{versionId:guid}` | content:read |  |  |  |
| platform_content.publish | do | POST `platform/content/definitions/{id:guid}/versions/{versionId:guid}/publish` | content:publish |  |  |  |
| platform_content.preview_publish | do | POST `platform/content/definitions/{id:guid}/versions/{versionId:guid}/publish-preview` | content:author |  |  |  |
| platform_content.list_event_response_types | get | GET `platform/content/event-response-types` | content:read |  |  |  |
| platform_content.get_publish_job | get | GET `platform/content/publish-jobs/{id:guid}` | content:read |  |  |  |

## platform_iam (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_iam.assign_role | do | POST `platform/iam/assignments` | iam:manage |  |  |  |
| platform_iam.revoke_assignment | do | DELETE `platform/iam/assignments/{assignmentId:guid}` | iam:manage |  |  |  |
| platform_iam.create_principal | do | POST `platform/iam/principals` | iam:principal:create |  |  |  |
| platform_iam.list_principals | get | GET `platform/iam/principals` | iam:manage |  |  |  |
| platform_iam.deactivate_principal | do | POST `platform/iam/principals/{principalId:guid}/deactivate` | iam:manage |  |  |  |
| platform_iam.get_effective_permissions | get | GET `platform/iam/principals/{principalId:guid}/permissions` | iam:manage |  |  |  |
| platform_iam.reactivate_principal | do | POST `platform/iam/principals/{principalId:guid}/reactivate` | iam:manage |  |  |  |
| platform_iam.list_roles | get | GET `platform/iam/roles` | iam:manage |  |  |  |

## platform_templates (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| platform_templates.list | get | GET `channels/{channelId}/platform-templates` | rbac:dashboard:read, dashboard:read |  |  |  |
| platform_templates.list_updates | get | GET `channels/{channelId}/platform-templates/updates` | rbac:dashboard:read, dashboard:read |  |  |  |
| platform_templates.apply_update | do | POST `channels/{channelId}/platform-templates/{definitionId:guid}/copies/{rowId:guid}/update` | (none) |  |  |  |
| platform_templates.install | do | POST `channels/{channelId}/platform-templates/{definitionId:guid}/install` | (none) |  |  |  |

## player_buttons (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| player_buttons.get | get | GET `channels/{channelId}/music/player-buttons` | rbac:music:queue:read, music:queue:read |  |  |  |
| player_buttons.replace | do | PUT `channels/{channelId}/music/player-buttons` | rbac:music:config:write, music:config:write |  |  |  |

## poll_prediction_history (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| poll_prediction_history.get_history | get | GET `channels/{channelId}/live-ops/history` | rbac:live-ops:polls:read, live-ops:polls:read |  |  |  |

## pronouns (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| pronouns.get_catalog | get | GET `pronouns/catalog` | (anonymous) |  |  | Y |
| pronouns.get_me | get | GET `pronouns/me` | (none) |  |  |  |
| pronouns.put_me | do | PUT `pronouns/me` | rbac:pronouns:self:write, pronouns:self:write |  |  |  |

## public_song_request (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| public_song_request.get_page_by_channel | get | GET `public/sr/by-channel/{channelName}` | (anonymous) |  |  | Y |
| public_song_request.submit_by_channel | do | POST `public/sr/by-channel/{channelName}` | (anonymous) |  |  | Y |
| public_song_request.get_page | get | GET `public/sr/{token}` | (anonymous) |  |  | Y |
| public_song_request.submit | do | POST `public/sr/{token}` | (anonymous) |  |  | Y |

## quotes (6 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| quotes.add_quote | do | POST `quotes` | rbac:quotes:write, quotes:write |  |  |  |
| quotes.list_quotes | get | GET `quotes` | rbac:quotes:read, quotes:read |  |  |  |
| quotes.get_random_quote | get | GET `quotes/random` | rbac:quotes:read, quotes:read |  |  |  |
| quotes.delete_quote | do | DELETE `quotes/{number:int}` | rbac:quotes:delete, quotes:delete |  |  |  |
| quotes.edit_quote | do | PUT `quotes/{number:int}` | rbac:quotes:write, quotes:write |  |  |  |
| quotes.get_quote | get | GET `quotes/{number:int}` | rbac:quotes:read, quotes:read |  |  |  |

## raid_assessments (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| raid_assessments.list_assessments | get | GET `channels/{channelId}/moderation/raid-assessments` | rbac:moderation:queue:read, moderation:queue:read |  |  |  |

## read_aloud (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| read_aloud.speak | do | POST `api/v1/public/read-aloud` | (anonymous) |  |  | Y |
| read_aloud.speak_cached | get | GET `api/v1/public/read-aloud` | (anonymous) |  |  | Y |

## render_manifest (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| render_manifest.get_manifest | get | GET `channels/{channelId}/render-manifest` | (none) |  |  |  |

## rewards (20 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| rewards.create_reward | do | POST `channels/{channelId}/rewards` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.list_rewards | get | GET `channels/{channelId}/rewards` | rbac:reward:read, reward:read |  |  |  |
| rewards.get_availability | get | GET `channels/{channelId}/rewards/availability` | rbac:reward:read, reward:read |  |  |  |
| rewards.import_rewards | do | POST `channels/{channelId}/rewards/import` | rbac:reward:sync, reward:sync |  |  |  |
| rewards.get_leaderboard | get | GET `channels/{channelId}/rewards/leaderboard` | rbac:reward:read, reward:read |  |  |  |
| rewards.list_redemption_timers | get | GET `channels/{channelId}/rewards/redemption-timers` | rbac:reward:read, reward:read |  |  |  |
| rewards.cancel_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/cancel` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.complete_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/complete` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.pause_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/pause` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.resume_redemption_timer | do | POST `channels/{channelId}/rewards/redemption-timers/{timerId:guid}/resume` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.list_redemptions | get | GET `channels/{channelId}/rewards/redemptions` | rbac:reward:read, reward:read |  |  |  |
| rewards.fulfill_redemption | do | POST `channels/{channelId}/rewards/redemptions/{redemptionId}/fulfill` | rbac:reward:redemption:fulfill, reward:redemption:fulfill |  |  |  |
| rewards.refund_redemption | do | POST `channels/{channelId}/rewards/redemptions/{redemptionId}/refund` | rbac:reward:redemption:refund, reward:redemption:refund |  |  |  |
| rewards.sync_rewards | do | POST `channels/{channelId}/rewards/sync` | rbac:reward:sync, reward:sync |  |  |  |
| rewards.delete_reward | do | DELETE `channels/{channelId}/rewards/{rewardId}` | rbac:reward:manage, reward:manage |  | Y |  |
| rewards.get_reward | get | GET `channels/{channelId}/rewards/{rewardId}` | rbac:reward:read, reward:read |  |  |  |
| rewards.patch_reward | do | PATCH `channels/{channelId}/rewards/{rewardId}` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.update_reward | do | PUT `channels/{channelId}/rewards/{rewardId}` | rbac:reward:manage, reward:manage |  |  |  |
| rewards.get_reward_delete_blast_radius | get | GET `channels/{channelId}/rewards/{rewardId}/blast-radius` | rbac:reward:manage, reward:manage |  | Y |  |
| rewards.recreate_reward | do | POST `channels/{channelId}/rewards/{rewardId}/recreate` | rbac:reward:sync, reward:sync |  |  |  |

## roles (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| roles.list | get | GET `channels/{channelId}/roles` | rbac:roles:read, roles:read |  |  |  |
| roles.set_role | do | PUT `channels/{channelId}/roles` | rbac:roles:manage, roles:manage |  |  |  |
| roles.effective_me | get | GET `channels/{channelId}/roles/effective/me` | (none) |  |  |  |
| roles.effective | get | GET `channels/{channelId}/roles/effective/{userId:guid}` | rbac:roles:read, roles:read |  |  |  |
| roles.remove_role | do | DELETE `channels/{channelId}/roles/{userId:guid}` | rbac:roles:manage, roles:manage |  |  |  |

## savings_jars (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| savings_jars.create_jar | do | POST `channels/{channelId}/economy/jars` | rbac:economy:jars:create, economy:jars:create |  |  |  |
| savings_jars.list_jars | get | GET `channels/{channelId}/economy/jars` | rbac:economy:jars:read, economy:jars:read |  |  |  |
| savings_jars.revoke_membership | do | DELETE `channels/{channelId}/economy/jars/memberships/{membershipId:guid}` | rbac:economy:jars:membership:revoke, economy:jars:membership:revoke |  |  |  |
| savings_jars.accept_membership | do | POST `channels/{channelId}/economy/jars/memberships/{membershipId:guid}/accept` | rbac:economy:jars:membership:accept, economy:jars:membership:accept |  |  |  |
| savings_jars.delete_jar | do | DELETE `channels/{channelId}/economy/jars/{jarId:guid}` | rbac:economy:jars:delete, economy:jars:delete |  | Y |  |
| savings_jars.get_jar | get | GET `channels/{channelId}/economy/jars/{jarId:guid}` | rbac:economy:jars:read, economy:jars:read |  |  |  |
| savings_jars.update_jar | do | PATCH `channels/{channelId}/economy/jars/{jarId:guid}` | rbac:economy:jars:update, economy:jars:update |  |  |  |
| savings_jars.get_delete_jar_blast_radius | get | GET `channels/{channelId}/economy/jars/{jarId:guid}/blast-radius` | rbac:economy:jars:read, economy:jars:read |  | Y |  |
| savings_jars.contribute | do | POST `channels/{channelId}/economy/jars/{jarId:guid}/contribute` | rbac:economy:jars:contribute, economy:jars:contribute |  |  |  |
| savings_jars.get_history | get | GET `channels/{channelId}/economy/jars/{jarId:guid}/history` | rbac:economy:jars:history:read, economy:jars:history:read |  |  |  |
| savings_jars.invite | do | POST `channels/{channelId}/economy/jars/{jarId:guid}/invite` | rbac:economy:jars:invite, economy:jars:invite |  |  |  |
| savings_jars.withdraw | do | POST `channels/{channelId}/economy/jars/{jarId:guid}/withdraw` | rbac:economy:jars:withdraw, economy:jars:withdraw |  |  |  |

## sdk (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| sdk.get_event_catalog | get | GET `sdk/event-catalog` | rbac:sdk:read, sdk:read |  |  |  |
| sdk.get_types | get | GET `sdk/types.d.ts` | rbac:sdk:read, sdk:read |  |  |  |

## sound_clips (9 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| sound_clips.list | get | GET `sound-clips` | rbac:sounds:read, sounds:read |  |  |  |
| sound_clips.upload | do | POST `sound-clips` | rbac:sounds:write, sounds:write |  |  |  |
| sound_clips.stop | do | POST `sound-clips/stop` | rbac:sounds:write, sounds:write |  |  |  |
| sound_clips.stream | get | GET `sound-clips/stream/{*storageKey}` | (anonymous) |  |  | Y |
| sound_clips.delete | do | DELETE `sound-clips/{id:guid}` | rbac:sounds:write, sounds:write |  | Y |  |
| sound_clips.get | get | GET `sound-clips/{id:guid}` | rbac:sounds:read, sounds:read |  |  |  |
| sound_clips.update | do | PUT `sound-clips/{id:guid}` | rbac:sounds:write, sounds:write |  |  |  |
| sound_clips.get_delete_blast_radius | get | GET `sound-clips/{id:guid}/blast-radius` | rbac:sounds:write, sounds:write |  | Y |  |
| sound_clips.preview | do | POST `sound-clips/{id:guid}/preview` | rbac:sounds:write, sounds:write |  |  |  |

## spam_defense (10 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| spam_defense.get_campaigns | get | GET `channels/{channelId}/spam-defense/campaigns` | rbac:spam:detections:read, spam:detections:read |  |  |  |
| spam_defense.get_detections | get | GET `channels/{channelId}/spam-defense/detections` | rbac:spam:detections:read, spam:detections:read |  |  |  |
| spam_defense.overturn_detection | do | POST `channels/{channelId}/spam-defense/detections/{detectionId}/overturn` | rbac:spam:detections:manage, spam:detections:manage |  |  |  |
| spam_defense.get_follow_bot_blocks | get | GET `channels/{channelId}/spam-defense/follow-bot-blocks` | rbac:spam:detections:read, spam:detections:read |  |  |  |
| spam_defense.restore_follow_bot_batch | do | POST `channels/{channelId}/spam-defense/follow-bot-blocks/{batchId}/restore` | rbac:spam:detections:manage, spam:detections:manage |  |  |  |
| spam_defense.engage_lockdown | do | POST `channels/{channelId}/spam-defense/lockdown` | rbac:spam:lockdown:manage, spam:lockdown:manage |  |  |  |
| spam_defense.get_lockdown | get | GET `channels/{channelId}/spam-defense/lockdown` | rbac:spam:lockdown:read, spam:lockdown:read |  |  |  |
| spam_defense.end_lockdown | do | POST `channels/{channelId}/spam-defense/lockdown/end` | rbac:spam:lockdown:manage, spam:lockdown:manage |  |  |  |
| spam_defense.get_policy | get | GET `channels/{channelId}/spam-defense/policy` | rbac:spam:policy:read, spam:policy:read |  |  |  |
| spam_defense.update_policy | do | PUT `channels/{channelId}/spam-defense/policy` | rbac:spam:policy:manage, spam:policy:manage |  |  |  |

## stream (8 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| stream.get_stream_info | get | GET `channels/{channelId}/stream` | rbac:stream:read, stream:read |  |  |  |
| stream.update_stream_info | do | PUT `channels/{channelId}/stream` | rbac:channel:title:write, channel:title:write |  |  |  |
| stream.search_categories | get | GET `channels/{channelId}/stream/categories` | rbac:stream:read, stream:read |  |  |  |
| stream.search_channels | get | GET `channels/{channelId}/stream/channels` | rbac:stream:read, stream:read |  |  |  |
| stream.update_game | do | PATCH `channels/{channelId}/stream/game` | rbac:channel:game:write, channel:game:write |  |  |  |
| stream.get_status | get | GET `channels/{channelId}/stream/status` | rbac:stream:read, stream:read |  |  |  |
| stream.update_tags | do | PATCH `channels/{channelId}/stream/tags` | rbac:channel:tags:write, channel:tags:write |  |  |  |
| stream.update_title | do | PATCH `channels/{channelId}/stream/title` | rbac:channel:title:write, channel:title:write |  |  |  |

## stream_playlist (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| stream_playlist.playlist | get | GET `api/v1/stream/playlist/{encoded}/index.m3u8` | (anonymous) |  |  | Y |

## supporters (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| supporters.list_connections | get | GET `supporters/connections` | rbac:supporters:read, supporters:read |  |  |  |
| supporters.upsert_connection | do | PUT `supporters/connections` | rbac:supporters:config:write, supporters:config:write |  |  |  |
| supporters.delete_connection | do | DELETE `supporters/connections/{sourceKey}` | rbac:supporters:config:write, supporters:config:write |  |  |  |
| supporters.list_events | get | GET `supporters/events` | rbac:supporters:read, supporters:read |  |  |  |

## system (12 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| system.get_pronouns | get | GET `system/pronouns` | (anonymous) |  |  | Y |
| system.get_bot_oauth_url | get | GET `system/setup/bot/oauth-url` | (anonymous) |  |  | Y |
| system.get_bot_status | get | GET `system/setup/bot/status` | (anonymous) |  |  | Y |
| system.complete_setup | do | POST `system/setup/complete` | (anonymous) |  |  | Y |
| system.save_discord_credentials | do | PUT `system/setup/credentials/discord` | (anonymous) |  |  | Y |
| system.save_kick_credentials | do | PUT `system/setup/credentials/kick` | (anonymous) |  |  | Y |
| system.save_spotify_credentials | do | PUT `system/setup/credentials/spotify` | (anonymous) |  |  | Y |
| system.save_twitch_credentials | do | PUT `system/setup/credentials/twitch` | (anonymous) |  |  | Y |
| system.use_shared_twitch_app | do | POST `system/setup/credentials/twitch/use-shared` | (anonymous) |  |  | Y |
| system.save_you_tube_credentials | do | PUT `system/setup/credentials/youtube` | (anonymous) |  |  | Y |
| system.get_wizard | get | GET `system/setup/wizard` | (anonymous) |  |  | Y |
| system.get_status | get | GET `system/status` | (anonymous) |  |  | Y |

## templates (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| templates.get_helpers | get | GET `templates/helpers` | rbac:commands:read, commands:read |  |  |  |

## timers (8 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| timers.create_timer | do | POST `channels/{channelId}/timers` | rbac:timers:write, timers:write |  |  |  |
| timers.list_timers | get | GET `channels/{channelId}/timers` | rbac:timers:read, timers:read |  |  |  |
| timers.delete_timer | do | DELETE `channels/{channelId}/timers/{id:guid}` | rbac:timers:write, timers:write |  |  |  |
| timers.get_timer | get | GET `channels/{channelId}/timers/{id:guid}` | rbac:timers:read, timers:read |  |  |  |
| timers.update_timer | do | PUT `channels/{channelId}/timers/{id:guid}` | rbac:timers:write, timers:write |  |  |  |
| timers.get_platform_default | get | GET `channels/{channelId}/timers/{id:guid}/platform-default` | rbac:timers:read, timers:read |  |  |  |
| timers.restore_platform_default | do | POST `channels/{channelId}/timers/{id:guid}/platform-default/restore` | rbac:timers:write, timers:write |  |  |  |
| timers.toggle_timer | do | POST `channels/{channelId}/timers/{id:guid}/toggle` | rbac:timers:write, timers:write |  |  |  |

## trust_policy (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| trust_policy.get_trust_policy | get | GET `channels/{channelId}/trust/policy` | rbac:trust:policy:read, trust:policy:read |  |  |  |
| trust_policy.update_trust_policy | do | PUT `channels/{channelId}/trust/policy` | rbac:trust:policy:manage, trust:policy:manage |  |  |  |
| trust_policy.get_trust_policy_defaults | get | GET `channels/{channelId}/trust/policy/defaults` | rbac:trust:policy:read, trust:policy:read |  |  |  |

## tts_config (26 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_config.get_config | get | GET `channels/{channelId}/tts/config` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.update_config | do | PUT `channels/{channelId}/tts/config` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.clear_byok_key | do | DELETE `channels/{channelId}/tts/config/byok/{provider}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.set_byok_key | do | PUT `channels/{channelId}/tts/config/byok/{provider}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.get_config_defaults | get | GET `channels/{channelId}/tts/config/defaults` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.get_config_options | get | GET `channels/{channelId}/tts/config/options` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.reset_config | do | POST `channels/{channelId}/tts/config/reset` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.create_lexicon_entry | do | POST `channels/{channelId}/tts/lexicon` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.get_lexicon | get | GET `channels/{channelId}/tts/lexicon` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.delete_lexicon_entry | do | DELETE `channels/{channelId}/tts/lexicon/{entryId}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.update_lexicon_entry | do | PUT `channels/{channelId}/tts/lexicon/{entryId}` | rbac:tts:config:write, tts:config:write |  |  |  |
| tts_config.clear_own_voice | do | DELETE `channels/{channelId}/tts/me/voice` | (none) |  |  |  |
| tts_config.get_own_voice | get | GET `channels/{channelId}/tts/me/voice` | (none) |  |  |  |
| tts_config.set_own_voice | do | PUT `channels/{channelId}/tts/me/voice` | (none) |  |  |  |
| tts_config.get_overlay | get | GET `channels/{channelId}/tts/overlay` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_config.test_overlay | do | POST `channels/{channelId}/tts/overlay/test` | rbac:tts:voice:test, tts:voice:test |  |  |  |
| tts_config.clear_playback | do | POST `channels/{channelId}/tts/playback/clear` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.pause_playback | do | POST `channels/{channelId}/tts/playback/pause` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.resume_playback | do | POST `channels/{channelId}/tts/playback/resume` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.skip_playback | do | POST `channels/{channelId}/tts/playback/skip` | rbac:tts:playback:control, tts:playback:control |  |  |  |
| tts_config.test_voice | do | POST `channels/{channelId}/tts/test` | rbac:tts:voice:test, tts:voice:test |  |  |  |
| tts_config.clear_user_voice | do | DELETE `channels/{channelId}/tts/users/{userId}/voice` | rbac:tts:uservoice:write, tts:uservoice:write |  |  |  |
| tts_config.get_user_voice | get | GET `channels/{channelId}/tts/users/{userId}/voice` | rbac:tts:voice:read, tts:voice:read |  |  |  |
| tts_config.set_user_voice | do | PUT `channels/{channelId}/tts/users/{userId}/voice` | rbac:tts:uservoice:write, tts:uservoice:write |  |  |  |
| tts_config.get_voices | get | GET `channels/{channelId}/tts/voices` | rbac:tts:voice:read, tts:voice:read |  |  |  |
| tts_config.import_voice_assignments | do | POST `channels/{channelId}/tts/voices/assignments/import` | rbac:tts:config:write, tts:config:write |  |  |  |

## tts_history (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_history.list | get | GET `channels/{channelId}/tts/history` | rbac:tts:config:read, tts:config:read |  |  |  |

## tts_name_pronunciation (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_name_pronunciation.get | get | GET `channels/{channelId}/tts/name-pronunciation` | rbac:tts:config:read, tts:config:read |  |  |  |
| tts_name_pronunciation.set | do | PUT `channels/{channelId}/tts/name-pronunciation` | rbac:tts:config:write, tts:config:write |  |  |  |

## tts_queue (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_queue.get_queue | get | GET `channels/{channelId}/tts/queue` | rbac:tts:queue:review, tts:queue:review |  |  |  |
| tts_queue.approve | do | POST `channels/{channelId}/tts/queue/{entryId:guid}/approve` | rbac:tts:queue:review, tts:queue:review |  |  |  |
| tts_queue.reject | do | POST `channels/{channelId}/tts/queue/{entryId:guid}/reject` | rbac:tts:queue:review, tts:queue:review |  |  |  |

## tts_voice_defaults_admin (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| tts_voice_defaults_admin.get | get | GET `admin/platform-defaults/tts-voice` | platform:defaults:manage |  |  |  |
| tts_voice_defaults_admin.set | do | PUT `admin/platform-defaults/tts-voice` | platform:defaults:manage |  |  |  |
| tts_voice_defaults_admin.preview | do | POST `admin/platform-defaults/tts-voice/blast-radius` | platform:defaults:manage |  |  |  |
| tts_voice_defaults_admin.candidates | get | GET `admin/platform-defaults/tts-voice/candidates` | platform:defaults:manage |  |  |  |

## twitch_diagnostics (3 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| twitch_diagnostics.get_missing_scopes | get | GET `twitch/diagnostics/missing-scopes` | rbac:twitch:diagnostics:read, twitch:diagnostics:read |  |  |  |
| twitch_diagnostics.start_scope_regrant | do | POST `twitch/diagnostics/regrant` | rbac:twitch:diagnostics:read, twitch:diagnostics:read |  |  |  |
| twitch_diagnostics.get_scope_diagnostics | get | GET `twitch/diagnostics/scopes` | rbac:twitch:diagnostics:read, twitch:diagnostics:read |  |  |  |

## users (6 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| users.search_users | get | GET `users` | rbac:community:read, community:read |  |  |  |
| users.get_user | get | GET `users/{userId}` | (none) |  |  |  |
| users.get_user_channels | get | GET `users/{userId}/channels` | (none) |  |  |  |
| users.get_user_profile | get | GET `users/{userId}/profile` | (none) |  |  |  |
| users.update_user_profile | do | PUT `users/{userId}/profile` | (none) |  |  |  |
| users.get_user_stats | get | GET `users/{userId}/stats` | (none) |  |  |  |

## viewer_chat (4 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_chat.get_emotes | get | GET `channels/{channelId}/chat/viewer/emotes` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |
| viewer_chat.get_messages | get | GET `channels/{channelId}/chat/viewer/messages` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |
| viewer_chat.send_message | do | POST `channels/{channelId}/chat/viewer/messages` | rbac:chat:viewer:send, chat:viewer:send |  |  |  |
| viewer_chat.get_thread | get | GET `channels/{channelId}/chat/viewer/messages/{messageId}/thread` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |

## viewer_data (3 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_data.list | get | GET `viewers/{viewerId}/data` | rbac:viewerdata:read, viewerdata:read |  |  |  |
| viewer_data.delete | do | DELETE `viewers/{viewerId}/data/{key}` | rbac:viewerdata:write, viewerdata:write |  |  |  |
| viewer_data.set | do | PUT `viewers/{viewerId}/data/{key}` | rbac:viewerdata:write, viewerdata:write |  |  |  |

## viewer_profile (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_profile.get_profile | get | GET `channels/{channelId}/chat/viewer/users/{userId}/profile` | rbac:chat:viewer:read, chat:viewer:read |  |  |  |

## viewer_self (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| viewer_self.get_my_summary | get | GET `channels/{channelId:guid}/viewer/me` | (none) |  |  |  |
| viewer_self.get_my_commands | get | GET `channels/{channelId:guid}/viewer/me/commands` | (none) |  |  |  |
| viewer_self.get_my_messages | get | GET `channels/{channelId:guid}/viewer/me/messages` | (none) |  |  |  |
| viewer_self.get_my_queue | get | GET `channels/{channelId:guid}/viewer/me/queue` | (none) |  |  |  |
| viewer_self.get_watched_channels | get | GET `me/watched-channels` | (none) |  |  |  |

## voice_listener_page (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| voice_listener_page.get | get | GET `voice-listener` | (anonymous) |  |  | Y |

## voice_trigger_report (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| voice_trigger_report.report | do | POST `overlay/voice-trigger/report` | (anonymous) |  |  | Y |

## voice_triggers (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| voice_triggers.create_trigger | do | POST `channels/{channelId}/voice-triggers` | rbac:voicetriggers:write, voicetriggers:write |  |  |  |
| voice_triggers.list_triggers | get | GET `channels/{channelId}/voice-triggers` | rbac:voicetriggers:read, voicetriggers:read |  |  |  |
| voice_triggers.get_listener_link | get | GET `channels/{channelId}/voice-triggers/listener-link` | rbac:voicetriggers:read, voicetriggers:read |  |  |  |
| voice_triggers.delete_trigger | do | DELETE `channels/{channelId}/voice-triggers/{triggerId:guid}` | rbac:voicetriggers:write, voicetriggers:write |  |  |  |
| voice_triggers.update_trigger | do | PATCH `channels/{channelId}/voice-triggers/{triggerId:guid}` | rbac:voicetriggers:write, voicetriggers:write |  |  |  |

## vts (6 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| vts.get_connection | get | GET `channels/{channelId:guid}/vts/connection` | rbac:vts:config:read, vts:config:read |  |  |  |
| vts.upsert_connection | do | PUT `channels/{channelId:guid}/vts/connection` | rbac:vts:config:write, vts:config:write |  |  |  |
| vts.authorize | do | POST `channels/{channelId:guid}/vts/connection/authorize` | rbac:vts:config:write, vts:config:write |  |  |  |
| vts.rotate_bridge_token | do | POST `channels/{channelId:guid}/vts/connection/rotate-bridge-token` | rbac:vts:config:write, vts:config:write |  |  |  |
| vts.control | do | POST `channels/{channelId:guid}/vts/control` | rbac:vts:control, vts:control |  |  |  |
| vts.get_inventory | get | GET `channels/{channelId:guid}/vts/inventory` | rbac:vts:config:read, vts:config:read |  |  |  |

## webhooks (19 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| webhooks.create_inbound | do | POST `channels/{channelId:guid}/webhooks/inbound` | rbac:webhooks:inbound:write, webhooks:inbound:write |  |  |  |
| webhooks.list_inbound | get | GET `channels/{channelId:guid}/webhooks/inbound` | rbac:webhooks:inbound:read, webhooks:inbound:read |  |  |  |
| webhooks.delete_inbound | do | DELETE `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}` | rbac:webhooks:inbound:write, webhooks:inbound:write |  | Y |  |
| webhooks.get_inbound | get | GET `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}` | rbac:webhooks:inbound:read, webhooks:inbound:read |  |  |  |
| webhooks.update_inbound | do | PUT `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}` | rbac:webhooks:inbound:write, webhooks:inbound:write |  |  |  |
| webhooks.get_delete_inbound_blast_radius | get | GET `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}/blast-radius` | rbac:webhooks:inbound:read, webhooks:inbound:read |  | Y |  |
| webhooks.rotate_inbound_token | do | POST `channels/{channelId:guid}/webhooks/inbound/{endpointId:guid}/rotate-token` | rbac:webhooks:inbound:write, webhooks:inbound:write |  |  |  |
| webhooks.create_outbound | do | POST `channels/{channelId:guid}/webhooks/outbound` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.list_outbound | get | GET `channels/{channelId:guid}/webhooks/outbound` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.get_outbound_event_catalogue | get | GET `channels/{channelId:guid}/webhooks/outbound/event-catalogue` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.delete_outbound | do | DELETE `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}` | rbac:webhooks:outbound:write, webhooks:outbound:write |  | Y |  |
| webhooks.get_outbound | get | GET `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.update_outbound | do | PUT `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.get_outbound_blast_radius | get | GET `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/blast-radius` | rbac:webhooks:outbound:read, webhooks:outbound:read |  | Y |  |
| webhooks.list_outbound_deliveries | get | GET `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/deliveries` | rbac:webhooks:outbound:read, webhooks:outbound:read |  |  |  |
| webhooks.retry_outbound_delivery | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/deliveries/{deliveryId:long}/retry` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.reenable_outbound | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/reenable` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.rotate_outbound_secret | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/rotate-secret` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |
| webhooks.test_outbound | do | POST `channels/{channelId:guid}/webhooks/outbound/{endpointId:guid}/test` | rbac:webhooks:outbound:write, webhooks:outbound:write |  |  |  |

## widget_gallery (5 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widget_gallery.list_gallery_items | get | GET `widget-gallery` | (anonymous) |  |  | Y |
| widget_gallery.submit_gallery_item | do | POST `widget-gallery` | (none) |  |  |  |
| widget_gallery.get_gallery_item | get | GET `widget-gallery/{galleryItemId}` | (anonymous) |  |  | Y |
| widget_gallery.update_gallery_item_pin | do | POST `widget-gallery/{galleryItemId}/pin` | gallery:review |  |  |  |
| widget_gallery.review_gallery_item | do | POST `widget-gallery/{galleryItemId}/review` | gallery:review |  |  |  |

## widget_preview_action (1 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widget_preview_action.run | do | POST `channels/{channelId}/widgets/preview-action` | rbac:widget:write, widget:write |  |  |  |

## widget_test_event (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widget_test_event.samples | get | GET `channels/{channelId}/widgets/test-event/samples` | rbac:widget:read, widget:read |  |  |  |
| widget_test_event.fire | do | POST `channels/{channelId}/widgets/{widgetId}/test-event` | rbac:widget:write, widget:write |  |  |  |

## widgets (19 routes)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| widgets.get_required_overlays | get | GET `channels/{channelId}/overlays/required` | rbac:widget:read, widget:read |  |  |  |
| widgets.create_widget | do | POST `channels/{channelId}/widgets` | rbac:widget:write, widget:write |  |  |  |
| widgets.list_widgets | get | GET `channels/{channelId}/widgets` | rbac:widget:read, widget:read |  |  |  |
| widgets.clone_widget | do | POST `channels/{channelId}/widgets/clone` | rbac:widget:write, widget:write |  |  |  |
| widgets.install_widget | do | POST `channels/{channelId}/widgets/install/{galleryItemId}` | rbac:widget:install, widget:install |  |  |  |
| widgets.list_widget_templates | get | GET `channels/{channelId}/widgets/templates` | rbac:widget:read, widget:read |  |  |  |
| widgets.delete_widget | do | DELETE `channels/{channelId}/widgets/{widgetId}` | rbac:widget:write, widget:write |  | Y |  |
| widgets.get_widget | get | GET `channels/{channelId}/widgets/{widgetId}` | rbac:widget:read, widget:read |  |  |  |
| widgets.update_widget | do | PUT `channels/{channelId}/widgets/{widgetId}` | rbac:widget:write, widget:write |  |  |  |
| widgets.get_widget_delete_blast_radius | get | GET `channels/{channelId}/widgets/{widgetId}/blast-radius` | rbac:widget:write, widget:write |  | Y |  |
| widgets.compile_widget | do | POST `channels/{channelId}/widgets/{widgetId}/compile` | rbac:widget:compile, widget:compile |  |  |  |
| widgets.rotate_widget_overlay_token | do | POST `channels/{channelId}/widgets/{widgetId}/overlay-token/rotate` | rbac:widget:write, widget:write |  |  |  |
| widgets.get_widget_project | get | GET `channels/{channelId}/widgets/{widgetId}/project` | rbac:widget:read, widget:read |  |  |  |
| widgets.save_widget_project | do | PUT `channels/{channelId}/widgets/{widgetId}/project` | rbac:widget:write, widget:write |  |  |  |
| widgets.rollback_widget | do | POST `channels/{channelId}/widgets/{widgetId}/rollback/{versionId}` | rbac:widget:rollback, widget:rollback |  |  |  |
| widgets.get_widget_settings_schema | get | GET `channels/{channelId}/widgets/{widgetId}/settings-schema` | rbac:widget:read, widget:read |  |  |  |
| widgets.update_widget_from_gallery | do | POST `channels/{channelId}/widgets/{widgetId}/update-from-gallery` | rbac:widget:write, widget:write |  |  |  |
| widgets.list_widget_versions | get | GET `channels/{channelId}/widgets/{widgetId}/versions` | rbac:widget:version:read, widget:version:read |  |  |  |
| widgets.get_widget_version | get | GET `channels/{channelId}/widgets/{widgetId}/versions/{versionId}` | rbac:widget:version:read, widget:version:read |  |  |  |

## you_tube_members (2 routes, no pipeline action namespace of this name)

| id | kind | route | IAM | roles | D | A |
|---|---|---|---|---|---|---|
| you_tube_members.get_members | get | GET `channels/{channelId:guid}/community/youtube/members` | rbac:community:read, community:read |  |  |  |
| you_tube_members.get_member_count | get | GET `channels/{channelId:guid}/community/youtube/members/count` | rbac:community:read, community:read |  |  |  |

Totals: 996 routes, 137 domains, 66 with no IAM key and not anonymous, 72 anonymous.

---

<!-- merged-from: design/capability-ledger/R2-reverse-map.md | last change 2026-11-28 -->

# R2: reverse map (script-generated)

Generated 2026-11-28 by `scratch-r0/reverse.mjs`. Each non-REST entry is matched to a REST domain by normalized name. A miss means: no REST domain with that name. It does not mean the capability is missing: the capability may sit under another name (R7). Misses are the first list to review for unmapped capabilities.

## Pipeline actions (by namespace): 98 of 126 have a REST domain of the same name

No REST domain of that name (28): `run_code` (CustomCode), `check_balance` (Economy), `deduct_currency` (Economy), `grant_currency` (Economy), `jar_contribute` (Economy), `play_game` (Economy), `permit` (Identity), `set_pronoun` (Identity), `unpermit` (Identity), `unwhitelist` (Identity), `whitelist` (Identity), `break` (Platform), `continue` (Platform), `return_value` (Platform), `run_pipeline` (Platform), `set_variable` (Platform), `stop` (Platform), `wait` (Platform), `wait_for_event` (Platform), `play_sound` (Sound), `stop_sound` (Sound), `stage_effect` (Stage), `play_tts` (Tts), `scene_release` (Tts), `scene_reserve` (Tts), `tts_clear_voice` (Tts), `tts_set_voice` (Tts), `tts_synthesize` (Tts)

## Domain events (by name prefix): 183 of 257 have a REST domain of the same name

No REST domain of that name (74): `automation.token.issued` (automation), `automation.token.revoked` (automation), `customcode.code.script.validated` (customcode), `customcode.code.script.version.published` (customcode), `customevents.custom.data.received` (customevents), `customevents.custom.data.source.changed` (customevents), `economy.age.consent.granted` (economy), `economy.age.consent.revoked` (economy), `economy.catalog.item.purchased` (economy), `economy.catalog.purchase.refunded` (economy), `economy.currency.credited` (economy), `economy.currency.debited` (economy), `economy.currency.earned` (economy), `economy.game.played` (economy), `economy.jar.contributed` (economy), `economy.jar.goal.reached` (economy), `economy.jar.withdrawn` (economy), `economy.ledger.entry.recorded` (economy), `economy.live.game.cancelled` (economy), `economy.live.game.resolved` (economy), `economy.live.game.started` (economy), `economy.savings.jar.invite.sent` (economy), `economy.savings.jar.membership.changed` (economy), `identity.action.level.overridden` (identity), `identity.authorization.denied` (identity), `identity.bot.account.authorized` (identity), `identity.bot.account.disconnected` (identity), `identity.channel.onboarded` (identity), `identity.channel.reinstated` (identity), `identity.channel.suspended` (identity), `identity.community.standing.changed` (identity), `identity.consent.changed` (identity), `identity.iam.access.evaluated` (identity), `identity.impersonation.ended` (identity), `identity.impersonation.started` (identity), `identity.management.role.changed` (identity), `identity.permission.changed` (identity), `identity.permit.granted` (identity), `identity.permit.revoked` (identity), `identity.platform.access.changed` (identity), `identity.primary.identity.changed` (identity), `identity.refresh.token.reuse.detected` (identity), `identity.subject.data.exported` (identity), `identity.subject.erasure.completed` (identity), `identity.subject.erasure.failed` (identity), `identity.subject.erasure.requested` (identity), `identity.tenant.access.granted` (identity), `identity.tenant.suspension.changed` (identity), `identity.user.identity.linked` (identity), `identity.user.identity.unlinked` (identity), `identity.user.logged.in` (identity), `identity.user.logged.out` (identity), `identity.user.registered` (identity), `identity.user.updated` (identity), `identity.viewer.row.absorbed` (identity), `platform.channel.config.changed` (platform), `platform.defaults.changed` (platform), `platform.deployment.profile.resolved` (platform), `platform.feature.flag.administered` (platform), `platform.feature.flag.changed` (platform), `platform.feature.toggled` (platform), `tts.budget.warning` (tts), `tts.utterance.dispatched` (tts), `tts.utterance.queued` (tts), `tts.utterance.rejected` (tts), `tts.utterance.reviewed` (tts), `twitch.event.sub.connected` (twitch), `twitch.event.sub.disconnected` (twitch), `twitch.event.sub.notification.journaled` (twitch), `twitch.event.sub.revoked` (twitch), `twitch.event.sub.subscription.status.changed` (twitch), `twitch.helix.circuit.opened` (twitch), `twitch.helix.rate.limited` (twitch), `twitch.helix.reauth.required` (twitch)

## Built-in commands (by namespace): 34 of 42 have a REST domain of the same name

No REST domain of that name (8): `!forgetme` (Identity), `!gdpr` (Identity), `!mydata` (Identity), `!permit` (Identity), `!unpermit` (Identity), `!unwhitelist` (Identity), `!voice` (Tts), `!whitelist` (Identity)

## Duplicate REST ids (0)

none

---

<!-- merged-from: design/capability-ledger/R3-vendor-discord-endpoints.md | last change 2026-11-28 -->

# R3b: Discord REST, per-endpoint diff

Checked 2026-11-28. Vendor: the official OpenAPI spec `discord/discord-api-spec` `specs/openapi.json` (v10, fetched by `scratch-r0/discord-ops.mjs`): 157 paths, 250 operations. Code: Grep `DiscordApiBase|discord.com/api|HttpMethod.(Put|Delete|Patch)` over `server/src`, plus the call-site Greps of `DiscordRestBotGateway.cs` and `DiscordOAuthController.cs`.

## Method note (a probe I rejected)
My first script guessed "used" from the last path segment. It said 80 of 250. That is too loose (a word like `commands` or `members` matches unrelated code). I did not use that number. The count below comes from reading each call site.

## Operations the code calls (13 of 250)
Gateway `DiscordRestBotGateway` (owner interface `IDiscordBotGateway`):
1. POST `/channels/{id}/messages` (line 977)
2. POST `/users/@me/channels` (open DM, line 269)
3. PUT `/channels/{id}/permissions/{overwrite}` (line 215)
4. PUT `/guilds/{g}/members/{u}/roles/{r}` (line 360)
5. DELETE `/guilds/{g}/members/{u}/roles/{r}` (line 376)
6. GET `/guilds/{g}` (line 391)
7. GET `/guilds/{g}/roles` (line 418)
8. GET `/guilds/{g}/members/search` (line 451)
9. GET `/guilds/{g}/members/{u}` (line 482, also line 762 for the bot)
10. GET `/guilds/{g}/channels` (lines 173, 519, 700)
11. POST `/channels/{id}/invites` (line 551)
12. GET `/users/@me` (line 750)
OAuth `DiscordOAuthController`:
13. GET `/users/@me/connections` (line 332). The OAuth authorize and token calls are not REST resources.

Result: 13 of 250 operations are implemented, 237 are not. That is about 5%.

## Not in code, by vendor area (path prefix, from the spec)
Counted from the spec paths; each area is a gap to ADD unless a fixed reason applies.
- Application commands (global and guild, with permissions): 14 operations. The code has no slash-command registration at all.
- Application emojis, entitlements, SKUs, subscriptions, role-connection metadata, activity instances, attachment: all absent.
- Channels beyond send: edit, delete, pins, bulk delete, crosspost, reactions (6 forms), threads, typing, followers, permissions delete: absent.
- Messages: get, edit, delete, list: absent (only send).
- Guild: ban and unban, kick, member edit, role create/edit/delete, scheduled events, auto moderation, stickers, emojis, templates, audit logs, welcome screen, onboarding, prune, vanity url, widget: absent.
- Webhooks (create, execute, edit, delete), polls, stage instances, soundboard, lobbies, voice state: absent.
- Invite get and delete: absent (create exists).
Exact per-operation list: rerun `scratch-r0/discord-ops.mjs`. It prints method, path and tag for all 250. I did not commit the 250-row table because my usage column was wrong; the next step is to commit a table with an exact column.

## Which gaps are possible for a bot
A bot token can call most of the above. User-only exceptions exist (for example some DM and relationship routes). Each reason `not possible: vendor does not offer it` must be set from the vendor page, not guessed. Status: `?` for every gap until read.

## Gateway events
Discord's push events (Gateway Events page) versus our 4 Discord domain events (R1): still not diffed. `?`.

## Not done
Exact 250-row table with a verified used column. Per-operation permission mapping (bot needs the Discord permission bit, so R6 needs the bit per operation). Gateway events diff.

---

<!-- merged-from: design/capability-ledger/R3-vendor-discord-gateway.md | last change 2026-11-28 -->

# R3b: Discord gateway events versus the code

Checked 2026-11-28. Vendor: https://docs.discord.com/developers/events/gateway-events (fetched this turn). I counted the list by hand in groups: 82 names, of which 6 are connection plumbing (HELLO, READY, RESUMED, RECONNECT, RATE_LIMITED, INVALID_SESSION) and 76 are domain events. Code: Grep `GUILD_MEMBER_ADD|MESSAGE_CREATE|INTERACTION_CREATE|IDENTIFY|Identify|DiscordGateway|wss://gateway` over `server/src`: 5 files, all OBS (`DirectObsTransport`, `IObsSocket`, `OBSRelayHub`, `IOBSRelayClient`, `ObsBridgeHostController`). No Discord file.

## Finding
- The code has no Discord gateway connection. Discord is REST only (`R3-vendor-discord-endpoints.md`: 13 of 250 operations).
- So 0 of 76 Discord domain events reach the event system. The 4 Discord events in the R1 inventory are our own events (onboarding style), not vendor events.
- Groups the vendor offers (count): auto moderation 4, channel 5, thread 6, entitlement 3, guild and members 13, role 3, scheduled events 5, soundboard 5, integration 3, invite 2, message 4, reaction 4, presence 1, stage 3, subscription 3, typing 1, user 1, voice 5, webhooks 1, poll votes 2, interactions 1, application command permissions 1. These add up to 76 (the guild group of 13 includes the audit log entry, bans, emojis, stickers, integrations and member events).

## Rule check
Project rule: implement every event. The default is expose. Some events need a gateway intent that Discord limits: message content, guild members and presence are privileged intents that a bot above 100 servers must apply for. That is graceful degradation (feature works where the intent is granted, and shows why it is off elsewhere), not `withheld`, and not a reason to skip.

## Delivery to surfaces (not built)
Each event needs: a typed event in the event ledger, an EventSub-style subscription for webhooks, overlay and script delivery, and a pipeline trigger with its fields. None exists. This is the largest single event gap found so far (76 events, one platform).

## Not done
Which intents each event needs (read from the vendor page per event). Whether to run the gateway in the API process or a separate worker. A design question for R8.

---

<!-- merged-from: design/capability-ledger/R3-vendor-discord-permissions.md | last change 2026-11-28 -->

# R3b: Discord permission bit per operation, where the data lives

Checked 2026-11-28. Method: fetched the official OpenAPI document (`discord/discord-api-spec`, `specs/openapi.json`, 250 operations) and searched every operation's text for permission data.

## Finding
- The OpenAPI document carries no per-operation permission requirement. Each operation has only `operationId`, `responses` and `security`. Of 250 operations, 4 matched "permission", and all 4 are routes with "permissions" in the path (for example `GET /channels/{channel_id}/permissions/member/{user_id}`), not requirements.
- So the permission bit (for example `BAN_MEMBERS`, `MANAGE_CHANNELS`) cannot be generated from the spec. It is written in the prose of each endpoint page on docs.discord.com.
- Consequence for the plan: the permission column of the Discord rows is a per-operation read from the vendor page, done in the slice that adds the operation. It is not a bulk step now. Each such row must record the page URL it was read from.

## What the catalogue needs
Two different checks, kept apart in the capability row:
1. The NomNomzBot IAM key (who in the channel may fire it). This is our model (R6).
2. The Discord permission the bot itself needs in the guild (`BAN_MEMBERS` and so on). If the bot lacks it, the call fails upstream. The row needs a field `vendorPermission`, and the dashboard should show "the bot lacks X in this server" as an actionable error (project rule: errors surface globally).

## Not done
Reading the 13 implemented operations' pages for their bits (the smallest useful set). Do this with the first Discord slice.

---

<!-- merged-from: design/capability-ledger/R3-vendor-discord-table.md | last change 2026-11-28 -->

# R3b: Discord REST operations (generated)

Generated by gen-discord-table.mjs from discord/discord-api-spec openapi.json. 250 operations, 13 used in code.

| operation | spec id | used |
|---|---|---|
| GET /applications/@me | get_my_application | gap |
| PATCH /applications/@me | update_my_application | gap |
| GET /applications/{application_id} | get_application | gap |
| PATCH /applications/{application_id} | update_application | gap |
| GET /applications/{application_id}/activity-instances/{instance_id} | applications_get_activity_instance | gap |
| POST /applications/{application_id}/attachment | upload_application_attachment | gap |
| GET /applications/{application_id}/commands | list_application_commands | gap |
| POST /applications/{application_id}/commands | create_application_command | gap |
| PUT /applications/{application_id}/commands | bulk_set_application_commands | gap |
| GET /applications/{application_id}/commands/{command_id} | get_application_command | gap |
| PATCH /applications/{application_id}/commands/{command_id} | update_application_command | gap |
| DELETE /applications/{application_id}/commands/{command_id} | delete_application_command | gap |
| GET /applications/{application_id}/emojis | list_application_emojis | gap |
| POST /applications/{application_id}/emojis | create_application_emoji | gap |
| GET /applications/{application_id}/emojis/{emoji_id} | get_application_emoji | gap |
| PATCH /applications/{application_id}/emojis/{emoji_id} | update_application_emoji | gap |
| DELETE /applications/{application_id}/emojis/{emoji_id} | delete_application_emoji | gap |
| GET /applications/{application_id}/entitlements | get_entitlements | gap |
| POST /applications/{application_id}/entitlements | create_entitlement | gap |
| GET /applications/{application_id}/entitlements/{entitlement_id} | get_entitlement | gap |
| DELETE /applications/{application_id}/entitlements/{entitlement_id} | delete_entitlement | gap |
| POST /applications/{application_id}/entitlements/{entitlement_id}/consume | consume_entitlement | gap |
| GET /applications/{application_id}/guilds/{guild_id}/commands | list_guild_application_commands | gap |
| POST /applications/{application_id}/guilds/{guild_id}/commands | create_guild_application_command | gap |
| PUT /applications/{application_id}/guilds/{guild_id}/commands | bulk_set_guild_application_commands | gap |
| GET /applications/{application_id}/guilds/{guild_id}/commands/permissions | list_guild_application_command_permissions | gap |
| GET /applications/{application_id}/guilds/{guild_id}/commands/{command_id} | get_guild_application_command | gap |
| PATCH /applications/{application_id}/guilds/{guild_id}/commands/{command_id} | update_guild_application_command | gap |
| DELETE /applications/{application_id}/guilds/{guild_id}/commands/{command_id} | delete_guild_application_command | gap |
| GET /applications/{application_id}/guilds/{guild_id}/commands/{command_id}/permissions | get_guild_application_command_permissions | gap |
| PUT /applications/{application_id}/guilds/{guild_id}/commands/{command_id}/permissions | set_guild_application_command_permissions | gap |
| GET /applications/{application_id}/role-connections/metadata | get_application_role_connections_metadata | gap |
| PUT /applications/{application_id}/role-connections/metadata | update_application_role_connections_metadata | gap |
| GET /channels/{channel_id} | get_channel | gap |
| PATCH /channels/{channel_id} | update_channel | gap |
| DELETE /channels/{channel_id} | delete_channel | gap |
| POST /channels/{channel_id}/followers | follow_channel | gap |
| GET /channels/{channel_id}/invites | list_channel_invites | gap |
| POST /channels/{channel_id}/invites | create_channel_invite | DiscordRestBotGateway.cs:551 |
| GET /channels/{channel_id}/messages | list_messages | gap |
| POST /channels/{channel_id}/messages | create_message | DiscordRestBotGateway.cs:977 |
| POST /channels/{channel_id}/messages/bulk-delete | bulk_delete_messages | gap |
| GET /channels/{channel_id}/messages/pins | list_pins | gap |
| PUT /channels/{channel_id}/messages/pins/{message_id} | create_pin | gap |
| DELETE /channels/{channel_id}/messages/pins/{message_id} | delete_pin | gap |
| GET /channels/{channel_id}/messages/{message_id} | get_message | gap |
| PATCH /channels/{channel_id}/messages/{message_id} | update_message | gap |
| DELETE /channels/{channel_id}/messages/{message_id} | delete_message | gap |
| POST /channels/{channel_id}/messages/{message_id}/crosspost | crosspost_message | gap |
| DELETE /channels/{channel_id}/messages/{message_id}/reactions | delete_all_message_reactions | gap |
| GET /channels/{channel_id}/messages/{message_id}/reactions/{emoji_name} | list_message_reactions_by_emoji | gap |
| DELETE /channels/{channel_id}/messages/{message_id}/reactions/{emoji_name} | delete_all_message_reactions_by_emoji | gap |
| PUT /channels/{channel_id}/messages/{message_id}/reactions/{emoji_name}/@me | add_my_message_reaction | gap |
| DELETE /channels/{channel_id}/messages/{message_id}/reactions/{emoji_name}/@me | delete_my_message_reaction | gap |
| DELETE /channels/{channel_id}/messages/{message_id}/reactions/{emoji_name}/{user_id} | delete_user_message_reaction | gap |
| POST /channels/{channel_id}/messages/{message_id}/threads | create_thread_from_message | gap |
| GET /channels/{channel_id}/permissions/member/{user_id} | get_channel_member_permissions | gap |
| GET /channels/{channel_id}/permissions/role/{role_id} | get_channel_role_permissions | gap |
| PUT /channels/{channel_id}/permissions/{overwrite_id} | set_channel_permission_overwrite | DiscordRestBotGateway.cs:215 |
| DELETE /channels/{channel_id}/permissions/{overwrite_id} | delete_channel_permission_overwrite | gap |
| GET /channels/{channel_id}/pins | deprecated_list_pins | gap |
| PUT /channels/{channel_id}/pins/{message_id} | deprecated_create_pin | gap |
| DELETE /channels/{channel_id}/pins/{message_id} | deprecated_delete_pin | gap |
| GET /channels/{channel_id}/polls/{message_id}/answers/{answer_id} | get_answer_voters | gap |
| POST /channels/{channel_id}/polls/{message_id}/expire | poll_expire | gap |
| PUT /channels/{channel_id}/recipients/{user_id} | add_group_dm_user | gap |
| DELETE /channels/{channel_id}/recipients/{user_id} | delete_group_dm_user | gap |
| POST /channels/{channel_id}/send-soundboard-sound | send_soundboard_sound | gap |
| GET /channels/{channel_id}/thread-members | list_thread_members | gap |
| PUT /channels/{channel_id}/thread-members/@me | join_thread | gap |
| DELETE /channels/{channel_id}/thread-members/@me | leave_thread | gap |
| GET /channels/{channel_id}/thread-members/{user_id} | get_thread_member | gap |
| PUT /channels/{channel_id}/thread-members/{user_id} | add_thread_member | gap |
| DELETE /channels/{channel_id}/thread-members/{user_id} | delete_thread_member | gap |
| POST /channels/{channel_id}/threads | create_thread | gap |
| GET /channels/{channel_id}/threads/archived/private | list_private_archived_threads | gap |
| GET /channels/{channel_id}/threads/archived/public | list_public_archived_threads | gap |
| GET /channels/{channel_id}/threads/search | thread_search | gap |
| POST /channels/{channel_id}/typing | trigger_typing_indicator | gap |
| GET /channels/{channel_id}/users/@me/threads/archived/private | list_my_private_archived_threads | gap |
| PUT /channels/{channel_id}/voice-status | update_voice_channel_status | gap |
| GET /channels/{channel_id}/webhooks | list_channel_webhooks | gap |
| POST /channels/{channel_id}/webhooks | create_webhook | gap |
| GET /gateway | get_gateway | gap |
| GET /gateway/bot | get_bot_gateway | gap |
| GET /guilds/templates/{code} | get_guild_template | gap |
| GET /guilds/{guild_id} | get_guild | DiscordRestBotGateway.cs:391 |
| PATCH /guilds/{guild_id} | update_guild | gap |
| GET /guilds/{guild_id}/audit-logs | list_guild_audit_log_entries | gap |
| GET /guilds/{guild_id}/auto-moderation/rules | list_auto_moderation_rules | gap |
| POST /guilds/{guild_id}/auto-moderation/rules | create_auto_moderation_rule | gap |
| GET /guilds/{guild_id}/auto-moderation/rules/{rule_id} | get_auto_moderation_rule | gap |
| PATCH /guilds/{guild_id}/auto-moderation/rules/{rule_id} | update_auto_moderation_rule | gap |
| DELETE /guilds/{guild_id}/auto-moderation/rules/{rule_id} | delete_auto_moderation_rule | gap |
| GET /guilds/{guild_id}/bans | list_guild_bans | gap |
| GET /guilds/{guild_id}/bans/{user_id} | get_guild_ban | gap |
| PUT /guilds/{guild_id}/bans/{user_id} | ban_user_from_guild | gap |
| DELETE /guilds/{guild_id}/bans/{user_id} | unban_user_from_guild | gap |
| POST /guilds/{guild_id}/bulk-ban | bulk_ban_users_from_guild | gap |
| GET /guilds/{guild_id}/channels | list_guild_channels | DiscordRestBotGateway.cs:173 |
| POST /guilds/{guild_id}/channels | create_guild_channel | gap |
| PATCH /guilds/{guild_id}/channels | bulk_update_guild_channels | gap |
| GET /guilds/{guild_id}/emojis | list_guild_emojis | gap |
| POST /guilds/{guild_id}/emojis | create_guild_emoji | gap |
| GET /guilds/{guild_id}/emojis/{emoji_id} | get_guild_emoji | gap |
| PATCH /guilds/{guild_id}/emojis/{emoji_id} | update_guild_emoji | gap |
| DELETE /guilds/{guild_id}/emojis/{emoji_id} | delete_guild_emoji | gap |
| PUT /guilds/{guild_id}/incident-actions | update_guild_incident_actions | gap |
| GET /guilds/{guild_id}/integrations | list_guild_integrations | gap |
| DELETE /guilds/{guild_id}/integrations/{integration_id} | delete_guild_integration | gap |
| GET /guilds/{guild_id}/invites | list_guild_invites | gap |
| GET /guilds/{guild_id}/members | list_guild_members | gap |
| PATCH /guilds/{guild_id}/members/@me | update_my_guild_member | gap |
| GET /guilds/{guild_id}/members/search | search_guild_members | DiscordRestBotGateway.cs:451 |
| GET /guilds/{guild_id}/members/{user_id} | get_guild_member | DiscordRestBotGateway.cs:482 |
| PUT /guilds/{guild_id}/members/{user_id} | add_guild_member | gap |
| PATCH /guilds/{guild_id}/members/{user_id} | update_guild_member | gap |
| DELETE /guilds/{guild_id}/members/{user_id} | delete_guild_member | gap |
| PUT /guilds/{guild_id}/members/{user_id}/roles/{role_id} | add_guild_member_role | DiscordRestBotGateway.cs:360 |
| DELETE /guilds/{guild_id}/members/{user_id}/roles/{role_id} | delete_guild_member_role | DiscordRestBotGateway.cs:376 |
| GET /guilds/{guild_id}/messages/search | guild_search | gap |
| GET /guilds/{guild_id}/new-member-welcome | get_guild_new_member_welcome | gap |
| GET /guilds/{guild_id}/onboarding | get_guilds_onboarding | gap |
| PUT /guilds/{guild_id}/onboarding | put_guilds_onboarding | gap |
| GET /guilds/{guild_id}/permissions/member/{user_id} | get_guild_member_permissions | gap |
| GET /guilds/{guild_id}/permissions/role/{role_id} | get_guild_role_permissions | gap |
| GET /guilds/{guild_id}/preview | get_guild_preview | gap |
| GET /guilds/{guild_id}/prune | preview_prune_guild | gap |
| POST /guilds/{guild_id}/prune | prune_guild | gap |
| GET /guilds/{guild_id}/regions | list_guild_voice_regions | gap |
| GET /guilds/{guild_id}/requests | get_guild_join_requests | gap |
| PATCH /guilds/{guild_id}/requests/{request_id} | action_guild_join_request | gap |
| GET /guilds/{guild_id}/roles | list_guild_roles | DiscordRestBotGateway.cs:418 |
| POST /guilds/{guild_id}/roles | create_guild_role | gap |
| PATCH /guilds/{guild_id}/roles | bulk_update_guild_roles | gap |
| GET /guilds/{guild_id}/roles/member-counts | guild_role_member_counts | gap |
| GET /guilds/{guild_id}/roles/{role_id} | get_guild_role | gap |
| PATCH /guilds/{guild_id}/roles/{role_id} | update_guild_role | gap |
| DELETE /guilds/{guild_id}/roles/{role_id} | delete_guild_role | gap |
| GET /guilds/{guild_id}/scheduled-events | list_guild_scheduled_events | gap |
| POST /guilds/{guild_id}/scheduled-events | create_guild_scheduled_event | gap |
| GET /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id} | get_guild_scheduled_event | gap |
| PATCH /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id} | update_guild_scheduled_event | gap |
| DELETE /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id} | delete_guild_scheduled_event | gap |
| POST /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id}/exceptions | create_guild_scheduled_event_exception | gap |
| PATCH /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id}/exceptions/{exception_id} | update_guild_scheduled_event_exception | gap |
| DELETE /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id}/exceptions/{exception_id} | delete_guild_scheduled_event_exception | gap |
| GET /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id}/users | list_guild_scheduled_event_users | gap |
| GET /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id}/users/counts | count_guild_scheduled_event_users | gap |
| GET /guilds/{guild_id}/scheduled-events/{guild_scheduled_event_id}/{guild_scheduled_event_exception_id}/users | list_guild_scheduled_event_exception_users | gap |
| GET /guilds/{guild_id}/soundboard-sounds | list_guild_soundboard_sounds | gap |
| POST /guilds/{guild_id}/soundboard-sounds | create_guild_soundboard_sound | gap |
| GET /guilds/{guild_id}/soundboard-sounds/{sound_id} | get_guild_soundboard_sound | gap |
| PATCH /guilds/{guild_id}/soundboard-sounds/{sound_id} | update_guild_soundboard_sound | gap |
| DELETE /guilds/{guild_id}/soundboard-sounds/{sound_id} | delete_guild_soundboard_sound | gap |
| GET /guilds/{guild_id}/stickers | list_guild_stickers | gap |
| POST /guilds/{guild_id}/stickers | create_guild_sticker | gap |
| GET /guilds/{guild_id}/stickers/{sticker_id} | get_guild_sticker | gap |
| PATCH /guilds/{guild_id}/stickers/{sticker_id} | update_guild_sticker | gap |
| DELETE /guilds/{guild_id}/stickers/{sticker_id} | delete_guild_sticker | gap |
| GET /guilds/{guild_id}/templates | list_guild_templates | gap |
| POST /guilds/{guild_id}/templates | create_guild_template | gap |
| PUT /guilds/{guild_id}/templates/{code} | sync_guild_template | gap |
| PATCH /guilds/{guild_id}/templates/{code} | update_guild_template | gap |
| DELETE /guilds/{guild_id}/templates/{code} | delete_guild_template | gap |
| GET /guilds/{guild_id}/threads/active | get_active_guild_threads | gap |
| GET /guilds/{guild_id}/vanity-url | get_guild_vanity_url | gap |
| GET /guilds/{guild_id}/voice-states/@me | get_self_voice_state | gap |
| PATCH /guilds/{guild_id}/voice-states/@me | update_self_voice_state | gap |
| GET /guilds/{guild_id}/voice-states/{user_id} | get_voice_state | gap |
| PATCH /guilds/{guild_id}/voice-states/{user_id} | update_voice_state | gap |
| GET /guilds/{guild_id}/webhooks | get_guild_webhooks | gap |
| GET /guilds/{guild_id}/welcome-screen | get_guild_welcome_screen | gap |
| PATCH /guilds/{guild_id}/welcome-screen | update_guild_welcome_screen | gap |
| GET /guilds/{guild_id}/widget | get_guild_widget_settings | gap |
| PATCH /guilds/{guild_id}/widget | update_guild_widget_settings | gap |
| GET /guilds/{guild_id}/widget.json | get_guild_widget | gap |
| GET /guilds/{guild_id}/widget.png | get_guild_widget_png | gap |
| POST /interactions/{interaction_id}/{interaction_token}/callback | create_interaction_response | gap |
| GET /invites/{code} | invite_resolve | gap |
| DELETE /invites/{code} | invite_revoke | gap |
| GET /invites/{code}/target-users | get_invite_target_users | gap |
| PUT /invites/{code}/target-users | update_invite_target_users | gap |
| POST /invites/{code}/target-users/bulk-add | bulk_add_invite_target_users | gap |
| POST /invites/{code}/target-users/bulk-delete | bulk_remove_invite_target_users | gap |
| GET /invites/{code}/target-users/job-status | get_invite_target_users_job_status | gap |
| PUT /invites/{code}/target-users/{user_id} | add_invite_target_user | gap |
| DELETE /invites/{code}/target-users/{user_id} | remove_invite_target_user | gap |
| POST /lobbies | create_lobby | gap |
| PUT /lobbies | create_or_join_lobby | gap |
| GET /lobbies/{lobby_id} | get_lobby | gap |
| PATCH /lobbies/{lobby_id} | edit_lobby | gap |
| DELETE /lobbies/{lobby_id} | delete_lobby | gap |
| PATCH /lobbies/{lobby_id}/channel-linking | edit_lobby_channel_link | gap |
| DELETE /lobbies/{lobby_id}/members/@me | leave_lobby | gap |
| POST /lobbies/{lobby_id}/members/@me/invites | create_linked_lobby_guild_invite_for_self | gap |
| POST /lobbies/{lobby_id}/members/bulk | bulk_update_lobby_members | gap |
| PUT /lobbies/{lobby_id}/members/{user_id} | add_lobby_member | gap |
| DELETE /lobbies/{lobby_id}/members/{user_id} | delete_lobby_member | gap |
| POST /lobbies/{lobby_id}/members/{user_id}/invites | create_linked_lobby_guild_invite_for_user | gap |
| GET /lobbies/{lobby_id}/messages | get_lobby_messages | gap |
| POST /lobbies/{lobby_id}/messages | create_lobby_message | gap |
| PUT /lobbies/{lobby_id}/messages/{message_id}/moderation-metadata | update_lobby_message_external_moderation_metadata | gap |
| GET /oauth2/@me | get_my_oauth2_authorization | gap |
| GET /oauth2/applications/@me | get_my_oauth2_application | gap |
| GET /oauth2/keys | get_public_keys | gap |
| GET /oauth2/userinfo | get_openid_connect_userinfo | gap |
| PUT /partner-sdk/dms/{user_id_1}/{user_id_2}/messages/{message_id}/moderation-metadata | update_user_message_external_moderation_metadata | gap |
| POST /partner-sdk/provisional-accounts/unmerge | partner_sdk_unmerge_provisional_account | gap |
| POST /partner-sdk/provisional-accounts/unmerge/bot | bot_partner_sdk_unmerge_provisional_account | gap |
| POST /partner-sdk/token | partner_sdk_token | gap |
| POST /partner-sdk/token/bot | bot_partner_sdk_token | gap |
| GET /skus/{sku_id}/subscriptions | get_sku_subscriptions | gap |
| GET /skus/{sku_id}/subscriptions/{subscription_id} | get_sku_subscription | gap |
| GET /soundboard-default-sounds | get_soundboard_default_sounds | gap |
| POST /stage-instances | create_stage_instance | gap |
| GET /stage-instances/{channel_id} | get_stage_instance | gap |
| PATCH /stage-instances/{channel_id} | update_stage_instance | gap |
| DELETE /stage-instances/{channel_id} | delete_stage_instance | gap |
| GET /sticker-packs | list_sticker_packs | gap |
| GET /sticker-packs/{pack_id} | get_sticker_pack | gap |
| GET /stickers/{sticker_id} | get_sticker | gap |
| GET /users/@me | get_my_user | DiscordRestBotGateway.cs:750 |
| PATCH /users/@me | update_my_user | gap |
| GET /users/@me/applications/{application_id}/entitlements | get_current_user_application_entitlements | gap |
| GET /users/@me/applications/{application_id}/role-connection | get_application_user_role_connection | gap |
| PUT /users/@me/applications/{application_id}/role-connection | update_application_user_role_connection | gap |
| DELETE /users/@me/applications/{application_id}/role-connection | delete_application_user_role_connection | gap |
| POST /users/@me/channels | create_dm | DiscordRestBotGateway.cs:269 |
| GET /users/@me/connections | list_my_connections | DiscordOAuthController.cs:332 |
| GET /users/@me/guilds | list_my_guilds | gap |
| DELETE /users/@me/guilds/{guild_id} | leave_guild | gap |
| GET /users/@me/guilds/{guild_id}/member | get_my_guild_member | gap |
| GET /users/{user_id} | get_user | gap |
| GET /voice/regions | list_voice_regions | gap |
| GET /webhooks/{webhook_id} | get_webhook | gap |
| PATCH /webhooks/{webhook_id} | update_webhook | gap |
| DELETE /webhooks/{webhook_id} | delete_webhook | gap |
| GET /webhooks/{webhook_id}/{webhook_token} | get_webhook_by_token | gap |
| POST /webhooks/{webhook_id}/{webhook_token} | execute_webhook | gap |
| PATCH /webhooks/{webhook_id}/{webhook_token} | update_webhook_by_token | gap |
| DELETE /webhooks/{webhook_id}/{webhook_token} | delete_webhook_by_token | gap |
| POST /webhooks/{webhook_id}/{webhook_token}/github | execute_github_compatible_webhook | gap |
| GET /webhooks/{webhook_id}/{webhook_token}/messages/@original | get_original_webhook_message | gap |
| PATCH /webhooks/{webhook_id}/{webhook_token}/messages/@original | update_original_webhook_message | gap |
| DELETE /webhooks/{webhook_id}/{webhook_token}/messages/@original | delete_original_webhook_message | gap |
| GET /webhooks/{webhook_id}/{webhook_token}/messages/{message_id} | get_webhook_message | gap |
| PATCH /webhooks/{webhook_id}/{webhook_token}/messages/{message_id} | update_webhook_message | gap |
| DELETE /webhooks/{webhook_id}/{webhook_token}/messages/{message_id} | delete_webhook_message | gap |
| POST /webhooks/{webhook_id}/{webhook_token}/slack | execute_slack_compatible_webhook | gap |

---

<!-- merged-from: design/capability-ledger/R3-vendor-kick-endpoints.md | last change 2026-11-28 -->

# R3b: Kick endpoints against code

Fetched 2026-11-28 from https://docs.kick.com (index `llms.txt`, one page per resource). Code: `IKickApiClient` (`Application/Contracts/Kick/IKickApiClient.cs`), 10 methods:
SendMessage, DeleteMessage, TimeoutUser, BanUser, UnbanUser, ListEventSubscriptions, Subscribe, Unsubscribe, GetChannel, UpdateChannel.

## Vendor endpoints read (28)
| Group | Endpoint | Scope | Code |
|---|---|---|---|
| Users | GET `/public/v1/users` | `user:read` or app token | gap |
| Users | POST `/public/v1/token/introspect` (deprecated) | any token | gap (deprecated: check whether we need it) |
| Channels | GET `/public/v1/channels` | `channel:read` | covered (`GetChannel`) |
| Channels | PATCH `/public/v1/channels` | `channel:write` | covered (`UpdateChannel`) |
| Categories | GET `/public/v2/categories`, v1 list and by id (deprecated) | none | gap (3) |
| Livestreams | GET `/public/v2/livestreams`, v1 (deprecated), GET `/public/v1/users/livestreams`, GET `/public/v1/livestreams/stats` | none | gap (4) |
| Channel rewards | GET, POST `/channels/rewards`, PATCH and DELETE `/channels/rewards/{id}`, GET `/channels/rewards/redemptions`, POST `.../redemptions/accept`, POST `.../redemptions/reject` | `channel:rewards:read`, `:write` | gap (7) |
| Chat | POST `/public/v1/chat`, DELETE `/public/v1/chat/{message_id}` | `chat:write`, `moderation:chat_message:manage` | covered |
| Moderation | POST and DELETE `/public/v1/moderation/bans` | `moderation:ban` | covered (ban, timeout, unban) |
| KICKs | GET `/public/v1/kicks/leaderboard` | `kicks:read` | gap (1) |
| Ads | POST `/ads/ad-break`, GET `/ads/ad-break-status`, POST `/ads/enroll` | `ads:write`, `ads:read` | gap (3) |
| Drops | GET and PATCH `/public/v1/drops/claims` | app token of an organization-tied OAuth app | gap (2), restricted access |
| Organizations | no API endpoints (email registration, UI member management) | | not possible: vendor offers no such API |

Events (webhooks): all 10 covered (earlier pass, `R3-vendor-kick.md`). `ListEventSubscriptions`, `Subscribe`, `Unsubscribe` cover the subscribe endpoints.

## Result
- Covered: 6 of the 28 endpoints (channels 2, chat 2, bans 2). They are reached by 7 client methods: send, delete, timeout, ban, unban, get channel, update channel. The 3 event-subscription methods use the events API, which is not in the 28.
- Confirmed gaps: 20 endpoints (users 2, categories 3, livestreams 4, rewards 7, KICKs 1, ads 3) plus drops 2 (restricted).
- The 7 reward endpoints are the biggest: Kick channel rewards have an owner service shape in `IRewardService` for Twitch. R2 must decide that `reward.*` rows carry a Kick platform cell, not a second domain.
- Deprecated endpoints (v1 livestreams, v1 categories, token introspect) stay out of scope unless the vendor v2 does not replace them. Reason code for the row: "vendor deprecated".
- Platform note for R6: Kick has `channel:rewards:*`, `moderation:ban`, `chat:write` scopes. The scopes the user grants must be an input to the capability's `needs` field.

---

<!-- merged-from: design/capability-ledger/R3-vendor-kick.md | last change 2026-11-28 -->

# R3 first pass: Kick

Fetched 2026-11-28. Index: https://docs.kick.com/llms.txt (each page is `.md`).
Base URL `https://api.kick.com`. Pages read: channels, moderation, channel-rewards, event-types. Pages not read in detail yet: categories, users, chat, livestreams, public-key, kicks, ads, organizations, drops.

## Webhook events
Vendor lists 10: `chat.message.sent`, `channel.followed`, `channel.subscription.renewal`, `channel.subscription.gifts`, `channel.subscription.new`,
`channel.reward.redemption.updated`, `livestream.status.updated`, `livestream.metadata.updated`, `moderation.banned`, `kicks.gifted`.
Code: all 10 names found in `server/src` (3 to 5 files each). 10 of 10 covered by name. R1 must confirm each has a translator.

## REST
Code surface: `IKickApiClient` has 10 methods: send message, delete message, timeout, ban, unban, list/add/remove event subscription, get channel, update channel.
Vendor endpoints read:
- Channels: `GET`/`PATCH /public/v1/channels` (covered by get/update channel).
- Moderation: `POST`/`DELETE /public/v1/moderation/bans` (covered by ban, timeout, unban).
- Channel rewards, 7 endpoints, 0 in the client: `GET`/`POST /public/v1/channels/rewards`, `PATCH`/`DELETE .../rewards/{id}`,
  `GET .../rewards/redemptions`, `POST .../redemptions/accept`, `POST .../redemptions/reject`.
  Search terms: `channels/rewards`, `redemptions/accept`, `redemptions/reject` in `server/src` (0 hits). Positive control: `moderation/bans` (4 files).
- Probable gaps, route strings absent and the client has no matching method: livestreams, categories, users, KICKs leaderboard, ads, organizations, drops public API.
  Read each page in R3b to list the methods.
- Graceful degradation applies: Kick has no Twitch-style equivalent for some of these, so mark `not possible` only with a vendor-page reason.

---

<!-- merged-from: design/capability-ledger/R3-vendor-obs-probe.md | last change 2026-11-28 -->

# R3b: OBS full-name probe

Checked 2026-11-28. Vendor: obs-websocket `protocol.md` (149 requests, 60 events; the page text was read to 100000 of 168057 characters, the tables of contents are complete).
Method: each name searched as a fixed string in `server/src` and `dashboard/src` (`*.cs`, `*.ts`, `*.vue`; bin, obj and node_modules excluded).
Positive control: `SetInputMute` found in 6 files. (A first run with `rg` found nothing: `rg` is not on PATH. That run was void and is not used.)

## Result
- Requests with a literal name in our source: 63 of 149. No literal name: 86.
- Events with a literal name: 24 of 60. No literal name: 36.

## What "no literal name" means here
`ObsRequest(RequestType, RequestData)` and `ObsRequestBatch` are a generic pass-through (`ObsControlDtos.cs:54-61`). Any request can be sent raw through it.
So the 86 names are not unreachable. They have no named, typed wrapper. That means no typed arguments, no dropdowns, no autocomplete, no pipeline action and no script member.
This is the same "reachable but not exposed with arguments" gap that the plan asks us to close (plan section 6a).
Whether the pass-through is reachable from pipeline, script and overlay is not checked yet (R4).

## Requests with no named wrapper (86)
BroadcastCustomEvent, TriggerHotkeyByKeySequence, GetPersistentData, SetPersistentData, CreateSceneCollection, CreateProfile, RemoveProfile, GetProfileParameter, SetProfileParameter, SetVideoSettings, GetStreamServiceSettings, SetStreamServiceSettings, GetRecordDirectory, SetRecordDirectory, SaveSourceScreenshot, GetCanvasList, GetGroupList, GetCurrentPreviewScene, RemoveScene, SetSceneName, GetSceneSceneTransitionOverride, SetSceneSceneTransitionOverride, GetInputKindList, GetSpecialInputs, SetInputName, GetInputDefaultSettings, GetInputAudioBalance, SetInputAudioBalance, GetInputAudioSyncOffset, SetInputAudioSyncOffset, GetInputAudioMonitorType, SetInputAudioMonitorType, GetInputAudioTracks, SetInputAudioTracks, GetInputDeinterlaceMode, SetInputDeinterlaceMode, GetInputDeinterlaceFieldOrder, SetInputDeinterlaceFieldOrder, GetInputPropertiesListPropertyItems, GetTransitionKindList, GetCurrentSceneTransition, SetCurrentSceneTransitionSettings, GetCurrentSceneTransitionCursor, SetTBarPosition, GetSourceFilterKindList, GetSourceFilterDefaultSettings, CreateSourceFilter, RemoveSourceFilter, SetSourceFilterName, SetSourceFilterIndex, SetSourceFilterSettings, GetGroupSceneItemList, GetSceneItemSource, RemoveSceneItem, DuplicateSceneItem, GetSceneItemEnabled, GetSceneItemLocked, GetSceneItemIndex, SetSceneItemIndex, GetSceneItemBlendMode, SetSceneItemBlendMode, GetSceneItemBlendMethod, SetSceneItemBlendMethod, ToggleVirtualCam, ToggleReplayBuffer, GetLastReplayBufferReplay, GetOutputList, GetOutputStatus, ToggleOutput, StartOutput, StopOutput, GetOutputSettings, SetOutputSettings, ToggleStream, SendStreamCaption, ToggleRecordPause, CreateRecordChapter, GetMediaInputStatus, SetMediaInputCursor, OffsetMediaInputCursor, OpenInputPropertiesDialog, OpenInputFiltersDialog, OpenInputInteractDialog, GetMonitorList, OpenVideoMixProjector, OpenSourceProjector.

## Events with no literal name (36)
ExitStarted, CurrentSceneCollectionChanging, CurrentProfileChanging, CanvasCreated, CanvasRemoved, CanvasNameChanged, SceneCreated, SceneRemoved, SceneNameChanged, InputCreated, InputRemoved, InputNameChanged, InputSettingsChanged, InputAudioBalanceChanged, InputAudioSyncOffsetChanged, InputAudioTracksChanged, InputAudioMonitorTypeChanged, CurrentSceneTransitionChanged, CurrentSceneTransitionDurationChanged, SceneTransitionStarted, SceneTransitionEnded, SceneTransitionVideoEnded, SourceFilterListReindexed, SourceFilterCreated, SourceFilterRemoved, SourceFilterNameChanged, SourceFilterSettingsChanged, SceneItemCreated, SceneItemRemoved, SceneItemListReindexed, SceneItemSelected, RecordFileChanged, MediaInputPlaybackStarted, MediaInputPlaybackEnded, MediaInputActionTriggered, ScreenshotSaved.
Event path read (2026-11-28): the 36 are NOT gaps in delivery. `DirectObsTransport.cs:529` sets `ObsEventType` from the raw event, and `ObsEventTriggerSource.cs:55` dispatches every event as pipeline trigger `obs.<EventType>` with flat variables (`obs.event.type`, ...). The subscription mask is per connection (`ObsConnectionService.cs:72`, categories in `Domain/Obs/Entities/ObsEventKinds.cs`).
Open for R4: the pipeline trigger side is generic. The script, overlay and webhook event cells for OBS events are not checked, and the trigger has no typed field list per event (arguments gap, same as the requests).

## Caveats
- A name found in a file proves only that the string exists there, not that a capability is wired. Each found name still needs a row with owner method and surfaces.
- Some names may be built from parts at runtime. A spot check of 5 missing names by hand is part of the R3b re-check.

---

<!-- merged-from: design/capability-ledger/R3-vendor-obs-spotify.md | last change 2026-11-28 -->

# R3 first pass: OBS WebSocket and Spotify

Fetched 2026-11-28. Master at 77c782a28. Candidates only: R1 reflection and a per-method read must confirm each.

## OBS WebSocket 5
Source: https://raw.githubusercontent.com/obsproject/obs-websocket/master/docs/generated/protocol.md
(the page text was cut at 100000 of 168057 characters; the tables of contents list all names).
- Vendor: 149 requests, 60 events.
- Code issues request names as plain strings (`ObsControlService.cs`, `ObsController.cs`), so a name grep is valid here. No OBS client library is used.
- Positive control: `GetVersion` (5 files), `GetStats` (7), `TriggerHotkeyByName` (1) are found.
- Requests with 0 hits in `server/src` (candidate gaps, 15 probed of 149):
  `BroadcastCustomEvent`, `GetPersistentData`, `SetPersistentData`, `SaveSourceScreenshot`, `GetCanvasList`,
  `SetSceneSceneTransitionOverride`, `GetInputPropertiesListPropertyItems`, `SetTBarPosition`, `SendStreamCaption`,
  `CreateRecordChapter`, `OpenVideoMixProjector`, `GetMonitorList`, `SetSceneItemBlendMode`, `GetOutputList`, `SetOutputSettings`.
- Events with 0 hits (candidate gaps, 9 probed of 60): `CustomEvent`, `CanvasCreated`, `ScreenshotSaved`, `MediaInputActionTriggered`, `SourceFilterListReindexed`.
- Not probed yet: the other 134 requests and 51 events. The full R1 reflection must list all of them.

## Spotify Web API
Source: https://developer.spotify.com/documentation/web-api/reference/get-current-users-profile (navigation).
- Vendor categories: Albums, Artists, Audiobooks, Categories, Chapters, Episodes, Genres, Library (new), Markets, Player, Playlists, Search, Shows, Tracks, Users.
- Probed path strings with 0 hits in `server/src`: `me/player/recently-played`, `recommendations`, `audio-features`, `audio-analysis`,
  `browse/categories`, `me/audiobooks`, `me/episodes`, `me/shows`, `me/albums`, `me/top`, `featured-playlists`, `related-artists`.
- Hits (positive controls): `me/player/queue`, `me/player/shuffle`, `me/player/repeat`, `me/player/seek`, `me/following`, `me/library`, `playlists`.
- Verify before any "skip" call: the vendor may have restricted or deprecated some of these for new apps (for example recommendations, audio features, related artists, featured playlists).
  Project rule: re-verify the live docs, then build with graceful degradation. Do not delete or skip.

## Still to fetch
Kick, YouTube, X Live, Discord, VTube Studio.

---

<!-- merged-from: design/capability-ledger/R3-vendor-spotify-confirm.md | last change 2026-11-28 -->

# R3b: Spotify candidates confirmed against the vendor

Checked 2026-11-28. Vendor source read this turn: https://developer.spotify.com/blog/2024-11-27-changes-to-the-web-api ("Effective today", 2024-11-27). It restricts these for new apps and for apps in development mode without a pending extension; apps with existing extended access are unaffected.

Restricted by the vendor (8 items): Related Artists, Recommendations, Audio Features, Audio Analysis, Get Featured Playlists, Get Category's Playlists, 30-second preview URLs, algorithmic and Spotify-owned editorial playlists (no path given). The post lists no later change.

Zero-hit probes from `R3-vendor-obs-spotify.md` (12), sorted:

| Probe (0 hits in `server/src`) | Vendor status | Ledger reason |
|---|---|---|
| `related-artists` | restricted for new apps | withheld: vendor restricted, graceful degradation, keep the row |
| `recommendations` | restricted | same |
| `audio-features` | restricted | same |
| `audio-analysis` | restricted | same |
| `featured-playlists` | restricted | same |
| `browse/categories` (category playlists) | the playlists endpoint is restricted; the categories list itself is not named | partial: categories list is a gap, category playlists withheld |
| `me/player/recently-played` | not restricted | gap: add |
| `me/top` | not restricted | gap: add |
| `me/albums` | not restricted | gap: add |
| `me/shows` | not restricted | gap: add |
| `me/episodes` | not restricted | gap: add |
| `me/audiobooks` | not restricted | gap: add |

Result: 6 gaps to add (`recently-played`, `top`, `albums`, `shows`, `episodes`, `audiobooks`), 5 restricted rows that stay in the ledger as withheld with graceful degradation, 1 partial (`browse/categories`).

Project rule applied: nothing is skipped or deleted (full external-API coverage). A restricted row ships with a "vendor restricted for new apps" degradation, so apps with extended access still work.

Not done: the other Spotify reference endpoints (Albums, Artists, Audiobooks, Chapters, Episodes, Genres, Markets, Search, Shows, Tracks, Users) were not probed one by one. The 12 probes were the first sample, so the Spotify result is partial.

---

<!-- merged-from: design/capability-ledger/R3-vendor-spotify-table.md | last change 2026-11-28 -->

# R3b: Spotify Web API operations (generated)

Generated by gen-spotify-table.mjs from the official OpenAPI document. 96 operations on 70 paths. 32 operations sit on a path the code calls (path-level; the method per operation is not verified, so this is an upper bound for "used").

| operation | touched (code line) |
|---|---|
| GET /albums/{id} | gap |
| GET /albums | gap |
| GET /albums/{id}/tracks | gap |
| GET /artists/{id} | gap |
| GET /artists | gap |
| GET /artists/{id}/albums | gap |
| GET /artists/{id}/top-tracks | gap |
| GET /artists/{id}/related-artists | gap |
| GET /shows/{id} | gap |
| GET /shows | gap |
| GET /shows/{id}/episodes | gap |
| GET /episodes/{id} | gap |
| GET /episodes | gap |
| GET /audiobooks/{id} | gap |
| GET /audiobooks | gap |
| GET /audiobooks/{id}/chapters | gap |
| GET /me/audiobooks | gap |
| PUT /me/audiobooks | gap |
| DELETE /me/audiobooks | gap |
| GET /me/audiobooks/contains | gap |
| GET /chapters/{id} | gap |
| GET /chapters | gap |
| GET /tracks/{id} | SpotifyMusicProvider.cs:502 |
| GET /tracks | gap |
| GET /search | SpotifyMusicProvider.cs:382 |
| GET /me | gap |
| GET /playlists/{playlist_id} | SpotifyMusicProvider.cs:1040 |
| PUT /playlists/{playlist_id} | SpotifyMusicProvider.cs:1040 |
| GET /playlists/{playlist_id}/tracks | gap |
| POST /playlists/{playlist_id}/tracks | gap |
| PUT /playlists/{playlist_id}/tracks | gap |
| DELETE /playlists/{playlist_id}/tracks | gap |
| GET /playlists/{playlist_id}/items | SpotifyMusicProvider.cs:1111 |
| POST /playlists/{playlist_id}/items | SpotifyMusicProvider.cs:1111 |
| PUT /playlists/{playlist_id}/items | SpotifyMusicProvider.cs:1111 |
| DELETE /playlists/{playlist_id}/items | SpotifyMusicProvider.cs:1111 |
| GET /me/playlists | SpotifyMusicProvider.cs:992 |
| POST /me/playlists | SpotifyMusicProvider.cs:992 |
| PUT /me/library | SpotifyMusicProvider.cs:1368 |
| DELETE /me/library | SpotifyMusicProvider.cs:1368 |
| GET /me/library/contains | gap |
| GET /me/albums | gap |
| PUT /me/albums | gap |
| DELETE /me/albums | gap |
| GET /me/albums/contains | gap |
| GET /me/tracks | SpotifyMusicProvider.cs:1402 |
| PUT /me/tracks | SpotifyMusicProvider.cs:1402 |
| DELETE /me/tracks | SpotifyMusicProvider.cs:1402 |
| GET /me/tracks/contains | SpotifyMusicProvider.cs:1459 |
| GET /me/episodes | gap |
| PUT /me/episodes | gap |
| DELETE /me/episodes | gap |
| GET /me/episodes/contains | gap |
| GET /me/shows | gap |
| PUT /me/shows | gap |
| DELETE /me/shows | gap |
| GET /me/shows/contains | gap |
| GET /me/top/{type} | gap |
| GET /users/{user_id} | gap |
| GET /users/{user_id}/playlists | gap |
| POST /users/{user_id}/playlists | gap |
| PUT /playlists/{playlist_id}/followers | gap |
| DELETE /playlists/{playlist_id}/followers | gap |
| GET /browse/featured-playlists | gap |
| GET /browse/categories | gap |
| GET /browse/categories/{category_id} | gap |
| GET /browse/categories/{category_id}/playlists | gap |
| GET /playlists/{playlist_id}/images | gap |
| PUT /playlists/{playlist_id}/images | gap |
| GET /browse/new-releases | gap |
| GET /me/following | SpotifyMusicProvider.cs:1311 |
| PUT /me/following | SpotifyMusicProvider.cs:1311 |
| DELETE /me/following | SpotifyMusicProvider.cs:1311 |
| GET /me/following/contains | gap |
| GET /playlists/{playlist_id}/followers/contains | gap |
| GET /audio-features | gap |
| GET /audio-features/{id} | gap |
| GET /audio-analysis/{id} | gap |
| GET /recommendations | gap |
| GET /recommendations/available-genre-seeds | gap |
| GET /me/player | SpotifyMusicProvider.cs:307 |
| PUT /me/player | SpotifyMusicProvider.cs:307 |
| GET /me/player/devices | SpotifyMusicProvider.cs:856 |
| GET /me/player/currently-playing | gap |
| PUT /me/player/play | SpotifyMusicProvider.cs:213 |
| PUT /me/player/pause | SpotifyMusicProvider.cs:229 |
| POST /me/player/next | SpotifyMusicProvider.cs:245 |
| POST /me/player/previous | SpotifyMusicProvider.cs:264 |
| PUT /me/player/seek | SpotifyMusicProvider.cs:757 |
| PUT /me/player/repeat | SpotifyMusicProvider.cs:806 |
| PUT /me/player/volume | SpotifyMusicProvider.cs:282 |
| PUT /me/player/shuffle | SpotifyMusicProvider.cs:779 |
| GET /me/player/recently-played | gap |
| GET /me/player/queue | SpotifyMusicProvider.cs:636 |
| POST /me/player/queue | SpotifyMusicProvider.cs:636 |
| GET /markets | gap |

---

<!-- merged-from: design/capability-ledger/R3-vendor-twitch.md | last change 2026-11-28 -->

# R3 first pass: Twitch vendor coverage

Fetched: 2026-11-28. Master at ac8e7856e.
Status: first pass. R1 reflection must confirm every candidate.

## Sources
- Helix reference: https://dev.twitch.tv/docs/api/reference/
- EventSub reference: https://dev.twitch.tv/docs/eventsub/reference/

## Helix
- Code side: 217 distinct `*Async` methods across the `ITwitch*Api` facades in `Application/Contracts/Twitch`.
- A route-string grep gave false gaps. Routes live behind the facade, not as plain strings.
- Positive control: the earlier grep said `chat/pins` and the extension routes had 0 hits.
  The facade has `GetPinnedMessagesAsync`, `PinMessageAsync`, `UpdatePinnedMessageAsync`, `UnpinMessageAsync`
  (`ITwitchChatApi.cs:81-102`) and `GetInstalledExtensionsAsync`, `GetActiveExtensionsAsync`,
  `UpdateActiveExtensionsAsync` (`ITwitchUsersApi.cs:76-95`).
  So both groups are covered. They are removed from the gap list.
- R3b confirmation (2026-11-28). Vendor list re-read: about 160 endpoints in 29 categories, Guest Star all Beta.
  Each endpoint concept was searched in the facade interfaces (`ITwitch*Api.cs`, case-insensitive). Positive controls found: Shield 11, UnbanRequest 8, Teams 8, Suspicious 11, `GetClipDownloadUrlsAsync`, `AssignSlotAsync`, `DeleteSlotAsync`, `UpdateSlotAsync`, `UpdateSlotSettingsAsync`.
  **Confirmed gaps, 17 endpoints with 0 facade hits:**
  1. Get Extension Analytics
  2. Get Game Analytics
  3. Get Extension Transactions
  4. Get Drops Entitlements
  5. Update Drops Entitlements
  6. Get Extension Bits Products
  7. Update Extension Bits Product
  8. Send Extension Chat Message
  9. Get Extension Configuration Segment
  10. Set Extension Configuration Segment
  11. Get Extension Secrets
  12. Create Extension Secret
  13. Get Extension Live Channels
  14. Send Extension PubSub Message
  15. Get Released Extensions
  16. Set Extension Required Configuration
  17. Get Authorization By User
  Note: the extension-owner group (6 to 16) needs an extension JWT or app token, not a channel token. Build it with graceful degradation, per the project rule. Do not skip it.
  The earlier grep false alarms stay corrected: pins and the three user-extension endpoints are covered.
- Not yet compared one by one: the other roughly 145 endpoints were checked by concept keyword only for the list above. A full method-to-endpoint map is part of R4.

## EventSub
Types in the vendor list with no hit in `server/src`:
- `conduit.shard.disabled`
- `drop.entitlement.grant`
- `extension.bits_transaction.create`
- `user.authorization.grant`
- `user.authorization.revoke`

Positive control: the same search finds known types (for example `channel.follow`).
R3b confirmation (2026-11-28): the vendor reference lists 83 entries (79 distinct type names; 4 V2 variants share a name; 4 Guest Star types are Beta).
Script diff against the R1 dump (75 subscribed types): 5 vendor types are not subscribed. They are exactly the 5 above, so the earlier grep was right.
`channel.chat_settings.update` is the vendor name (my first typed guess had a dot) and is subscribed.
`channel.raid.outgoing` is in the code and not a vendor type: it is a second raid subscription with the other side's condition. Keep.
Beta types stay in scope (graceful degradation).
Rule: beta and restricted types are implemented with graceful degradation, never skipped.
Confirm against `EventSubConditionBuilder` and the translator registry in R1.

## Next
Link each vendor entry to a capability row in R4, or mark it a gap.

---

<!-- merged-from: design/capability-ledger/R3-vendor-vts-confirm.md | last change 2026-11-28 -->

# R3b: VTube Studio confirmed (requests and events)

Checked 2026-11-28. Vendor: `DenchiSoft/VTubeStudio` README (tail read from character 100000 on this turn) and the Events README (earlier). Code: `Vts/Pipeline/VtsRequestTypeOptionProvider.cs:28-63`, `Vts/Transport/DirectVtsTransport.cs:43-56,345-361`.

## Requests: no gap
- The README tail names 9 requests: ItemSort, ItemLoad, ItemList, ArtMeshSelection, ArtMeshList, ItemPin, ItemMove, PostProcessingList, PostProcessingUpdate. All 9 are in the code's found list (`R3-vendor-vts-events.md`, 37 names).
- The picker list `VtsRequestTypeOptionProvider` carries every documented request, including `Live2DParameterListRequest`, the one name the earlier pass could not find as a type. The raw `vts_request` action takes any of them. So the vendor request surface is reachable from a pipeline, and from a script through `actions.invoke:vts_request`.
- Result: R3 VTS requests are confirmed, 0 gaps. Dedicated actions exist for 6 (`vts_load_model`, `vts_trigger_hotkey`, `vts_set_expression`, `vts_move_model`, `vts_color_tint`, `vts_request`).

## Events: 4 confirmed gaps
- The transport subscribes a fixed list of 11 event names (`EventBits`, lines 43-56) through `EventSubscriptionRequest`, chosen by a bit mask. There is no generic path for other names.
- Not subscribed: `ExpressionToggledEvent`, `Live2DCubismEditorConnectedEvent`, `ArtMeshTrackingEvent`, `ArtMeshOutlineEvent`. `TestEvent` is vendor test plumbing (`not possible`, reason 4: vendor offers it for testing only; mark as plumbing).
- Per the project rule these 4 are gaps to ADD. Each needs a mask bit, a typed event, delivery to the event ledger and a way to hear it on every surface.
- The option provider says the Events page is not part of what it lists (comment lines 23-24). That is only about request names. It does not cover event names, so no event picker comes from it.

## Not done
How the 11 subscribed VTS events reach script, overlay and webhook (only the event bus publish is known: `_eventBus` field, line 63).

---

<!-- merged-from: design/capability-ledger/R3-vendor-vts-events.md | last change 2026-11-28 -->

# R3b: VTube Studio event list against code

Checked 2026-11-28. Vendor: https://raw.githubusercontent.com/DenchiSoft/VTubeStudio/master/Events/README.md (16 subscribable events).
Code: type names matching `*Request` or `*Event` under `Infrastructure/Vts` and `Application/Vts`.

## Events (16)
Found in code (11): ModelLoadedEvent, TrackingStatusChangedEvent, BackgroundChangedEvent, ModelConfigChangedEvent, ModelMovedEvent, ModelOutlineEvent, HotkeyTriggeredEvent, ModelAnimationEvent, ItemEvent, ModelClickedEvent, PostProcessingEvent.
Not found in code (5): `TestEvent` (a vendor test event, no capability needed: plumbing, reason "test only"), `ExpressionToggledEvent`, `Live2DCubismEditorConnectedEvent`, `ArtMeshTrackingEvent`, `ArtMeshOutlineEvent`.
Candidate gaps (4): ExpressionToggledEvent, Live2DCubismEditorConnectedEvent, ArtMeshTrackingEvent, ArtMeshOutlineEvent. Not confirmed: a generic subscribe path (`EventSubscriptionRequest` exists) may deliver them without a named type, as OBS does. Read it in R4.

## Requests
Names found in code (37): APIState, ArtMeshAtPosition, ArtMeshList, ArtMeshSelection, Authentication, AuthenticationToken, AvailableModels, ColorTint, CurrentModel, EventSubscription, ExpressionActivation, ExpressionState, FaceFound, GetCurrentModelPhysics, HotkeyTrigger, HotkeysInCurrentModel, InjectParameterData, InputParameterList, ItemAnimationControl, ItemList, ItemLoad, ItemMove, ItemPin, ItemSort, ItemUnload, ModelLoad, MoveModel, NDIConfig, ParameterCreation, ParameterDeletion, ParameterValue, PostProcessingList, PostProcessingUpdate, SceneColorOverlayInfo, SetCurrentModelPhysics, Statistics, VTSFolderInfo.
The vendor request list in the README was read only to 100000 of 133949 characters (see `R3-vendor-vts-x.md`). A full name-by-name diff of requests is not done. Candidate to check: `Live2DParameterList`.
Result: events are the verified part of this pass; requests stay partial.

---

<!-- merged-from: design/capability-ledger/R3-vendor-vts-x.md | last change 2026-11-28 -->

# R3 first pass: VTube Studio and X

Fetched 2026-11-28. Candidates only.

## VTube Studio
Source: https://raw.githubusercontent.com/DenchiSoft/VTubeStudio/master/README.md (text cut at 100000 of 133949 characters; the Event API is on a separate page, not yet read).
Vendor request types read: 32 (state, auth, statistics, folders, models, hotkeys, expressions, ArtMeshes, tint, overlay, face, parameters, physics, NDI, items).
Probed 13 names in `server/src`: all 13 found (1 to 4 files each), including `HotkeyTriggerRequest`, `ColorTintRequest`, `ItemLoadRequest`, `InjectParameterDataRequest`, `NDIConfigRequest`, `ModelClickedEvent`.
Result: no gap among the probed names. The other 19 request types, the item sorting, ArtMesh selection, pinning and post-processing requests (table of contents only), and the Event API list are not yet checked.

## X
Source: https://docs.x.com/x-api/introduction (index: https://docs.x.com/llms.txt, not yet read).
The intro page documents no live-video broadcast or broadcast chat endpoint, and no Account Activity webhook.
Related surfaces: Spaces lookup, filtered stream (`POST /2/tweets/search/stream/rules`, `GET /2/tweets/search/stream`), direct messages.
Code: `api.x.com` appears in 1 file, `x.com/2` in 1 file.
Plan row "X Live": mark `not possible` only after the llms.txt index shows no broadcast API. Until then it is unconfirmed.

## R3 status
First pass done for Twitch (Helix, EventSub), Kick, YouTube, X, Spotify, Discord, OBS and VTube Studio.
R3b still to do: read the remaining vendor pages (Discord index, Kick users, categories, chat, ads, KICKs, drops, organizations, X llms.txt, VTS Event API and the cut tail), and replace each "candidate" with confirmed using the R1 reflection lists.

---

<!-- merged-from: design/capability-ledger/R3-vendor-x-confirm.md | last change 2026-11-28 -->

# R3b: X (Twitter) confirmed

Checked 2026-11-28. Vendor indexes read this turn: https://docs.x.com/llms.txt, https://docs.x.com/x-api/llms.txt, https://docs.x.com/enterprise-api/llms.txt. Limit: the match is on page titles and URLs only. No page body was read.

## Plan row "X Live"
- Searched titles and URLs for live, broadcast, periscope, livestream, video: 0 matches in all three indexes.
- Closest surfaces: Spaces (live or scheduled audio rooms; 7 read-only endpoints: Get Space By Id, Get Spaces By Ids, Get Spaces By Creator Ids, Search Spaces, Get Space Posts, Get Space Ticket Buyers, plus the lookup and search guides), Stream (Posts and likes data feeds, filtered-stream rules), Chat (encrypted messaging: 15 endpoints, including send chat message and typing indicator, no live-broadcast link).
- Result: "X Live" as live video broadcast and live-stream chat is `not possible`, reason "vendor offers no such API" (on the evidence of the titles and URLs). Reopen if the X docs add a broadcast API.

## What X does offer that the code does not use
- Code state: the only X reference in `server/src` is `TwitterLoginProvider.cs` (sign-in, 2 hits). Control: the same Grep matched that file. There is no X API client.
- Candidates, all via the project rule "implement, never remove": Spaces lookup and search (7 endpoints, read-only), Filtered Stream (rules plus stream, for post events), Posts (create, read), Chat (15). Whether a streamer product needs each is a product decision for Stoney, not a vendor limit. Counts are of index entries, not read pages.

## Not done
No X endpoint page body read, so scopes, tiers and rate limits are `?`. Pricing tiers may restrict access: check before any row says "gap: add".

---

<!-- merged-from: design/capability-ledger/R3-vendor-x-discord-index.md | last change 2026-11-28 -->

# R3b: X and Discord index pages

Fetched 2026-11-28.

## X (https://docs.x.com/llms.txt)
- Sections: X API v2 (370+ pages: Posts, Users, DMs, Lists, Spaces, Streams, Compliance, Webhooks, Media), Enterprise (Account Activity, X Activity, Chat, Communities, DMs, News, Trends, Webhooks), Ads API, SDKs.
- No live video, broadcast or live-stream chat API is named. Spaces, Streams and Chat exist but the index does not say they are live-stream surfaces.
- Result: plan row "X Live" stays `unconfirmed`. Read the Spaces and Streams pages before marking `not possible`. Reason code if confirmed: "vendor offers no such API".

## Discord (https://docs.discord.com/llms.txt)
- 23 REST resource pages: application identity profile, role connection metadata, application, audit log, auto moderation, channel, emoji, entitlement, guild, guild scheduled event, guild template, invite, lobby, message, poll, SKU, soundboard, stage instance, sticker, subscription, user, voice, webhook. Plus Gateway events and Webhook events.
- Code probe (`auto-moderation`, `AutoModeration`, `scheduled-events`, `ScheduledEvent`, `stage-instances`, `soundboard`, `/polls` in `server/src`): every hit is Twitch or in-house (ModerationController, SoundClips, Twitch polls). No Discord-specific hit.
- Candidate Discord gaps (not yet confirmed against the 31 `discord` routes): auto moderation, scheduled events, stage instances, soundboard, polls, stickers, emoji, invites, templates, audit log, entitlements and SKUs.
- Next: compare these with the 31 Discord REST routes and 4 Discord events in R4. Mark each resource `covered`, `gap` or `not wanted` (a reason is needed for the last).

---

<!-- merged-from: design/capability-ledger/R3-vendor-x-live-index.md | last change 2026-11-28 -->

# R3b: X API index check for a live broadcast API

Checked 2026-11-28. Source: https://docs.x.com/llms.txt (top index) and https://docs.x.com/x-api/llms.txt (the full X API v2 page index, fetched this turn and searched for live, broadcast, periscope, spaces, stream, media).

## Finding
- No page documents creating, starting, ending or controlling a live VIDEO broadcast. No page path or title contains `live`, `broadcast` or `periscope`.
- Spaces (audio rooms): 7 read-only methods only (get by id, by ids, by creator ids, search, posts of a space, ticket buyers, plus intro pages). No create, start or end.
- Stream pages are data feeds (filtered stream, sampled stream, likes stream, compliance streams, stream rules, webhook stream links), not video.
- Media pages cover upload and metadata of files (images, video files, subtitles), not live ingest.
- Chat and direct-message media endpoints exist (upload, download).

## Rule check (plan lines 196-203)
The "X Live" platform row can be `not possible: vendor does not offer it` for broadcast control and for live chat. The evidence is the index above. Caveat: only the X API v2 index was searched; the Enterprise index (`/enterprise-api/llms.txt`) was not. Keep the row `?` for chat until that index is read and a chat read or write API is ruled out.

## What X does offer that maps to our capabilities (candidates, not diffed)
- Post create and delete, user lookup, follows, mutes, blocks, lists, bookmarks, likes, DMs, media upload, Spaces lookup, filtered stream, webhooks (X activity). The per-endpoint diff against our code is not done. First check whether our code has any X client at all: the earlier `R3-vendor-x-confirm.md` holds that answer.

## Update: Enterprise index read (https://docs.x.com/enterprise-api/llms.txt, this turn)
- No `live`, `broadcast` or `periscope` page there either. Live video broadcast control: `not possible: vendor does not offer it`, now backed by both indexes.
- A Chat section exists (about 15 methods): send message, get conversations, create group, add members, keys, typing indicator, media upload and download. It is encrypted direct messaging, not an audience chat tied to a broadcast. So "X Live chat" has no vendor API; chat of that kind cannot be a live-stream chat surface. The X chat methods are still capabilities to add under messaging (project rule), separate from live chat.
- The "X Live" platform row is therefore `not possible` for broadcast and for live-stream chat. What remains is whether the product statement means that row at all: a decision for Stoney.

## Not done
(Enterprise index: done.) Per-endpoint diff of the X API v2 pages. Whether the "X Live" platform in the product statement means chat (a Post stream) or video.

---

<!-- merged-from: design/capability-ledger/R3-vendor-youtube-data-api.md | last change 2026-11-28 -->

# R3b: YouTube Data API v3 (non-live resources), per-method diff

Checked 2026-11-28. Vendor: https://developers.google.com/youtube/v3/docs (fetched this turn). I counted 47 methods in groups by resource. Code: Grep of `YouTubeApiBase}/<resource>` and `HttpMethod` over `Music/YouTubeMusicProvider.cs` (every hit with its line), `Community/YouTubeClipUploadService.cs:42,220`, `Chat/YouTube/YouTubeLiveChatClient.cs:147`, `MediaShare/MediaSourceResolver.cs:129`. The live-streaming resources are in `R3-vendor-youtube-methods.md`.

## Implemented (16 of 47)
| method | where |
|---|---|
| playlists.list, insert, update, delete | `YouTubeMusicProvider.cs:611, 648, 716, 749` |
| playlistItems.list, insert, delete | `:816, 785, 896` |
| subscriptions.list, insert, delete | `:1141, 976, 1020` |
| videos.list | `:450` (and `MediaSourceResolver.cs:129`) |
| videos.rate, videos.getRating | `:1185, 1092` |
| videos.insert | `YouTubeClipUploadService.cs:42,220` (resumable upload) |
| channels.list | `YouTubeLiveChatClient.cs:147` |
| search.list | `YouTubeMusicProvider.cs:45` |

## Gaps (31 of 47)
activities.list; captions.list, insert, update, delete, download; channelBanners.insert; channelSections.list, insert, update, delete; channels.update; commentThreads.list, insert; comments.list, insert, update, delete, setModerationStatus; i18nLanguages.list; i18nRegions.list; members.list; membershipsLevels.list; playlistItems.update; thumbnails.set; videoAbuseReportReasons.list; videoCategories.list; videos.update, delete, reportAbuse; watermarks.set, unset.

## Why this matters for the plan
- Combined with the live set: 7 of 21 live methods plus 16 of 47 Data methods = 23 of 68 YouTube methods implemented (34%). 45 are gaps.
- Highest value gaps for the product: `comments.*` and `commentThreads.*` (community moderation), `members.list` and `membershipsLevels.list` (the YouTube counterpart of subscribers), `videos.update` (title and description of a stream VOD), `thumbnails.set`, `captions.*`. Value ordering is a view; the project rule adds all.
- Every implemented method here lives inside the music provider except 3. A capability catalogue must move the playlist and subscription methods out of the "music" owner into a platform owner, so a script can reach them without the music domain (R7 question).
- Quota: each method has a quota cost on the vendor page (search.list has its own 100-calls-a-day allocation, most reads cost 1; see `R3-vendor-youtube-quota.md`). R6 rate limits need the table. Not recorded here.

## Not done
Quota per method. Argument-level diff of the 16. Which gap methods need the extra `youtube.force-ssl` scope (OAuth scopes in code: not read).

---

<!-- merged-from: design/capability-ledger/R3-vendor-youtube-discord-confirm.md | last change 2026-11-28 -->

# R3b: YouTube and Discord candidates, confirmed against code

Checked 2026-11-28. Method: Grep tool over `server/src/**/*.cs` (YouTube) and `NomNomzBot.Infrastructure/Discord*` (Discord resource probes), each with a positive control that hit. Vendor method lists come from `R3-vendor-youtube-discord.md` (read from the vendor pages that day). Discord resource index read this turn: https://docs.discord.com/llms.txt.

## YouTube Live Streaming API
- Control: `liveChat/messages|liveBroadcasts` hit 10 times in 4 files (`IYouTubeLiveChatClient.cs`, `YouTubeChatPlatform.cs`, `YouTubeLiveChatClient.cs`, `YouTubePlatformApi.cs`).
- Probe `liveStreams|liveChat/moderators|superChatEvents|cuepoint|liveBroadcasts/bind|streamList`: 0 hits.
- Confirmed gaps: 6 resources or methods of the vendor's 22 (liveStreams x4 methods, liveChatModerators x3, superChatEvents.list, cuepoint, bind, streamList). The counting of the exact method total (13 methods inside those names) is `?` until the per-method diff runs.
- Not covered by the vendor list: Data API resources (channels, videos, playlists, subscriptions). Still to add in a later pass.

## Discord
- No client library: hand-written REST (R3 first pass). Owner interface `IDiscordBotGateway` has 14 methods (`IDiscordBotGateway.cs`): post message, open DM, post button message, add and remove member role, get guild, guild roles, search members, get member, guild channels, validate role assignable, assignable roles, postable channels, create channel invite.
- Vendor resource pages (23, index read): Application Identity Profile, Application Role Connection Metadata, Application, Audit Logs, Auto Moderation, Channels, Emoji, Entitlement, Guild, Guild Scheduled Event, Guild Template, Invite, Lobby, Message, Poll, SKU, Soundboard, Stage Instance, Sticker, Subscription, User, Voice, Webhook. Plus interactions and gateway pages (Gateway, Gateway Events).
- Channel endpoint probes with 0 hits: `/voice-status`, `/threads`, `thread-members`, `/typing`. Control for this probe: `/invites` and `/permissions/` hit in 7 files across `server/src`.
- Resource-path probes inside `NomNomzBot.Infrastructure/Discord*`, 0 hits each: `scheduled-events`, `auto-moderation`, `/polls`, `stage-instances`, `soundboard`, `/webhooks`, `/emojis`, `audit-logs`, `/stickers`, `/bans`, `/reactions`, `/pins`. Controls in the same folders: `/members/` and `guilds/` hit once each.
- Result: candidate gaps in at least 12 vendor resource areas plus 4 channel areas. Which gaps are possible for a bot (some are user-only) is `?`: each needs a vendor-page read before the reason `not possible` is set.
- Gateway events (Discord's push events) versus our domain events (4 Discord events in R1): not diffed. `?`.

## Not done
X (Spaces and Streams pages not yet read). The per-method YouTube diff. The per-endpoint Discord diff (it needs 23 pages).

---

<!-- merged-from: design/capability-ledger/R3-vendor-youtube-discord.md | last change 2026-11-28 -->

# R3 first pass: YouTube, Discord, Kick livestreams

Fetched 2026-11-28. Candidates only. R1 reflection and a per-method read must confirm each.

## Kick livestreams (addition to R3-vendor-kick.md)
Source: https://docs.kick.com/apis/livestreams.md
`GET /public/v2/livestreams`, `GET /public/v1/livestreams` (deprecated), `GET /public/v1/users/livestreams`, `GET /public/v1/livestreams/stats`.
Code: no livestream route string in `server/src`. Positive control from the Kick file: `moderation/bans` is found. Candidate gap: 4 endpoints.

## YouTube Live Streaming API
Source: https://developers.google.com/youtube/v3/live/docs. Base `https://www.googleapis.com/youtube/v3`.
Vendor: liveBroadcasts (bind, delete, insert, list, transition, update, cuepoint), liveChatBans (delete, insert),
liveChatMessages (delete, insert, list, streamList), liveChatModerators (delete, insert, list), liveStreams (delete, insert, list, update), superChatEvents (list).
That is 6 resources and 22 methods.
Code route strings found: `liveBroadcasts` (3 files), `liveChat/messages` (3), `liveChat/bans` (3), `/transition` (1).
Candidate gaps (0 hits): `liveStreams`, `liveChat/moderators`, `superChatEvents`, `cuepoint`, `/bind`, `streamList`.
Not covered by this list: the core Data API resources a channel dashboard may need (channels, videos, playlists, subscriptions). Add them in R3b from the Data API reference.

## Discord
Source: https://docs.discord.com/developers/resources/channel (26 channel endpoints read). Index for the full list: https://docs.discord.com/llms.txt (not yet read).
Code: no Discord client library in the csproj files (grep `Discord.Net`, `NetCord`, `DSharpPlus`: 0 hits), so calls are hand-written REST.
Channel endpoints with no route string in `server/src` (candidate gaps): `/voice-status`, `/threads` (all thread methods), `thread-members`, `/typing`.
Found: `/invites` (7 files), `/permissions/` (1 file).
The other resource pages (guild, user, message, interaction, scheduled events, webhooks, voice, Gateway events) are not yet listed. R3b reads the index and every page.
Graceful degradation applies. A bot cannot do some user-only actions: mark those `not possible` with a vendor-page reason.

---

<!-- merged-from: design/capability-ledger/R3-vendor-youtube-methods.md | last change 2026-11-28 -->

# R3b: YouTube Live Streaming API, per-method diff

Checked 2026-11-28. Vendor: https://developers.google.com/youtube/v3/live/docs (fetched this turn, 21 methods across 6 resources). Code: Grep `Task<|liveChat/|liveBroadcasts|HttpMethod` over `Chat/YouTube/YouTubeLiveChatClient.cs` and `Platform/ChannelOps/YouTubePlatformApi.cs` (read as hits with line numbers). Owner: `YouTubeLiveChatClient`.

| vendor method | in code | where |
|---|---|---|
| liveBroadcasts.list | yes | `GetActiveLiveChatsAsync` (line 56), also the title lookup (line 311) |
| liveBroadcasts.update | yes | `UpdateActiveBroadcastTitleAsync` (PUT, line 338): title only |
| liveBroadcasts.insert | **gap** | |
| liveBroadcasts.delete | **gap** | |
| liveBroadcasts.bind | **gap** | |
| liveBroadcasts.transition | **gap** | go live, end stream |
| liveBroadcasts.cuepoint | **gap** | ad break |
| liveChatMessages.list | yes | `ListMessagesAsync` (line 95), polling |
| liveChatMessages.insert | yes | `SendMessageAsync` (line 172) |
| liveChatMessages.delete | yes | `DeleteMessageAsync` (line 277) |
| liveChatMessages.streamList | **gap** | server-streaming read; the code polls `list` instead |
| liveChatBans.insert | yes | `BanUserAsync` (line 207) |
| liveChatBans.delete | yes | `UnbanUserAsync` (line 264) |
| liveChatModerators.list | **gap** | |
| liveChatModerators.insert | **gap** | |
| liveChatModerators.delete | **gap** | |
| liveStreams.list | **gap** | |
| liveStreams.insert | **gap** | |
| liveStreams.update | **gap** | |
| liveStreams.delete | **gap** | |
| superChatEvents.list | **gap** | super chat history |

Result: 7 of 21 methods exist, 14 are gaps (matches the earlier "6 resources" count, now per method). The code also uses `channels` (own channel, line 142), `videos` (clip upload) and `search` (music), which are Data API and outside this list.

Notes:
1. `liveBroadcasts.update` is title only. The vendor method also sets description, scheduled times and privacy. Partial: counts as a gap in arguments (R3 rule: every argument).
2. `liveChatMessages.streamList` is an alternative transport for a method already implemented. Per the project rule it is still added (graceful use: the poll stays as fallback).
3. Which of the 14 exist in the pipeline or REST layer: none by the R2 ledger (no YouTube-specific routes were found for these). Each needs a capability id under a `youtube.*` domain or the shared `stream.*` ids with a platform argument (R7 question: one id per capability across platforms, with `platform` as a field).
4. Quota cost per method is on the vendor page; not recorded here. R6 rate limits need it.

## Not done
Data API resources (channels, videos, playlists, subscriptions, search, comments). Argument-level diff of the 7 implemented methods beyond note 1.

---

<!-- merged-from: design/capability-ledger/R3-vendor-youtube-quota.md | last change 2026-11-28 -->

# R3b: YouTube Data API quota cost per method

Checked 2026-11-28. Source: https://developers.google.com/youtube/v3/determine_quota_cost, first through WebFetch (a model summary), then checked against the raw page text (curl, tags stripped). The two agree on every row.

## Costs by group (as the fetch reported them)
| cost | methods |
|---|---|
| 1 | every `list` read (activities, channels, channelSections, comments, commentThreads, playlists, playlistItems, subscriptions, videos, members, membershipsLevels, i18n*, videoCategories, videoAbuseReportReasons, superChatEvents, guideCategories, liveBroadcasts, liveStreams); `videos.getRating`; all `liveBroadcasts.*` and `liveStreams.*` writes |
| 5 | `liveChatMessages.list`, `liveChatMessages.streamList` |
| 20 | `liveChatMessages.insert`, `delete`, `transition` |
| 50 | most writes: playlists, playlistItems, subscriptions, comments, commentThreads, channelSections, channels.update, channelBanners.insert, thumbnails.set, videos.update, rate, delete, reportAbuse, watermarks, captions.list and delete; `liveChatModerators.list` |
| 200 | `liveChatBans.insert`, `delete`; `liveChatModerators.insert`, `delete` |
| 400, 450 | `captions.insert`, `captions.update` |

Default daily quota reported: 10,000 units, reset at midnight Pacific time.

## Settled against the raw page (curl of the same URL, this turn)
- The raw page says: a project has a default allocation of 100 `search.list` calls, 100 `videos.insert` calls, and 10,000 units a day combined for all other endpoints. So `search.list` and `videos.insert` are separate daily call buckets of 100, not unit costs. The summary was right.
- The line "search.list = 100 units" in `R3-vendor-youtube-data-api.md` is the old model and is wrong. Fix that file when next touched.
- I read the whole table out of the raw page text (page "Last updated 2026-11-12 UTC") and compared it row by row with the groups above. All rows match: reads 1, `liveChatMessages.list` and `streamList` 5, live chat writes 20, `liveChatModerators.list` 50, bans and moderator writes 200, captions 50/400/450/50, other writes 50. Raw wording for the two buckets: `search.list` "100 quota per day. Each call costs 1 quota", `videos.insert` the same.
- Not matched: the table groups in the first section list "most writes: ..." by group, so a single method I did not name could hide a different cost. The raw rows show none.
- Consequence: 100 searches a day for the whole project. A music search feature on YouTube (`YouTubeMusicProvider.cs:45` calls `search.list`) hits that cap quickly with many channels.

## Why it matters for the plan
- Our implemented set (R3b diff) includes `liveChatMessages.list` polling. At 5 units a call, a 10,000 unit day allows about 2,000 polls. `YouTubeLiveChatPollWorker.cs:39` polls at the vendor's `pollingIntervalMillis` with a 5-second floor. At the floor that is 720 polls an hour, so one channel streaming 3 hours would use about 10,800 units on polling alone. The vendor interval is often longer than 5 s, so this is the worst case, not a measurement. Not checked: the real interval values, and whether the quota is per project (it is, in Google's model) or per channel. This is the first thing R6 must size (project rule: rate limits sized to the provider).
- The 200-unit moderation writes (ban, moderator add) are the costly ones. A mass action on YouTube would drain the day quickly.
- Quota is per project. Every NomNomzBot channel shares it unless Google grants an extension. A multi-tenant deployment needs a per-channel budget in the capability catalogue (field: `quotaCost`), not only a rate limit.

## Not done
Real polling interval values. Per-method scopes.

---

<!-- merged-from: design/capability-ledger/R4-action-table.md | last change 2026-11-28 -->

# R4: pipeline action table (generated)

Generated by `gen-action-table.mjs` from the source. Do not edit by hand. A route twin is a name match, owner method not read.

Actions: 125. With a likely REST twin: 47. Flow control, no twin expected: 9. No twin by name: 69.

The last column is the IAM key the REST twin checks. The action itself checks no key (R6-script-reach-correction.md).

| action | area | REST twin | twin key |
|---|---|---|---|
| `require_tier` | Billing | n/a (flow control) | - |
| `announce` | Chat | `chat.announce` | rbac:chat:announce, chat:announce |
| `send_message` | Chat | `chat.send_message` | rbac:chat:send, chat:send |
| `send_reply` | Chat | none by name | - |
| `send_whisper` | Chat | none by name | - |
| `adjust_counter` | Commands | none by name | - |
| `schedule_pipeline` | Commands | n/a (flow control) | - |
| `set_counter` | Commands | none by name | - |
| `run_code` | CustomCode | `code_scripts.test_run` | rbac:code:script:author, code:script:author |
| `send_discord_notification` | Discord | none by name | - |
| `check_balance` | Economy | none by name | - |
| `deduct_currency` | Economy | none by name | - |
| `grant_currency` | Economy | none by name | - |
| `jar_contribute` | Economy | `savings_jars.contribute` | rbac:economy:jars:contribute, economy:jars:contribute |
| `play_game` | Economy | `games.play` | rbac:economy:games:play, economy:games:play |
| `cancel_live_game` | Games | none by name | - |
| `start_live_game` | Games | none by name | - |
| `draw_giveaway` | Giveaways | `giveaways.draw` | rbac:giveaways:write, giveaways:write |
| `enter_giveaway` | Giveaways | none by name | - |
| `open_giveaway` | Giveaways | `giveaways.open` | rbac:giveaways:write, giveaways:write |
| `permit` | Identity | `permits.grant_capability`, `permits.grant_role` | rbac:permit:issue, permit:issue |
| `set_pronoun` | Identity | none by name | - |
| `unpermit` | Identity | none by name | - |
| `unwhitelist` | Identity | none by name | - |
| `whitelist` | Identity | none by name | - |
| `media_playback` | MediaShare | none by name | - |
| `submit_media` | MediaShare | none by name | - |
| `ban` | Moderation | `moderation.ban_user` | rbac:moderation:ban, moderation:ban |
| `delete_message` | Moderation | `chat.delete_message` | rbac:moderation:delete_message, moderation:delete_message |
| `timeout` | Moderation | none by name | - |
| `music_add_to_playlist` | Music | none by name | - |
| `music_cycle_repeat` | Music | none by name | - |
| `music_follow_artist` | Music | none by name | - |
| `music_next` | Music | none by name | - |
| `music_pause` | Music | `music.pause` | rbac:music:queue:moderate, music:queue:moderate |
| `music_play` | Music | none by name | - |
| `music_play_pause` | Music | none by name | - |
| `music_previous` | Music | `music.previous` | rbac:music:queue:moderate, music:queue:moderate |
| `music_remove_from_playlist` | Music | none by name | - |
| `music_save_track` | Music | none by name | - |
| `music_seek` | Music | `music.seek` | rbac:music:remote:control, music:remote:control |
| `music_set_repeat` | Music | `music.set_repeat` | rbac:music:remote:control, music:remote:control |
| `music_set_shuffle` | Music | `music.set_shuffle` | rbac:music:remote:control, music:remote:control |
| `music_set_volume` | Music | `music.set_volume` | rbac:music:remote:control, music:remote:control |
| `music_toggle_saved` | Music | none by name | - |
| `music_toggle_shuffle` | Music | none by name | - |
| `music_transfer_device` | Music | none by name | - |
| `music_unfollow_artist` | Music | none by name | - |
| `music_unsave_track` | Music | none by name | - |
| `music_volume_down` | Music | none by name | - |
| `music_volume_mute` | Music | none by name | - |
| `music_volume_up` | Music | none by name | - |
| `play_track_once` | Music | none by name | - |
| `playlist_add` | Music | none by name | - |
| `song_ban` | Music | none by name | - |
| `song_clear_requester` | Music | none by name | - |
| `song_current` | Music | none by name | - |
| `song_pause` | Music | `music.pause` | rbac:music:queue:moderate, music:queue:moderate |
| `song_previous` | Music | `music.previous` | rbac:music:queue:moderate, music:queue:moderate |
| `song_queue` | Music | none by name | - |
| `song_queue_close` | Music | none by name | - |
| `song_queue_open` | Music | none by name | - |
| `song_request` | Music | none by name | - |
| `song_request_favorite` | Music | none by name | - |
| `song_resume` | Music | `music.resume` | rbac:music:queue:moderate, music:queue:moderate |
| `song_skip` | Music | `music.skip` | rbac:music:queue:moderate, music:queue:moderate |
| `song_volume` | Music | `music.set_volume` | rbac:music:remote:control, music:remote:control |
| `song_wrong` | Music | none by name | - |
| `obs_add_browser_source` | Obs | none by name | - |
| `obs_call_vendor` | Obs | `obs.call_vendor` | rbac:obs:control:broadcast, obs:control:broadcast |
| `obs_create_scene` | Obs | none by name | - |
| `obs_filter` | Obs | none by name | - |
| `obs_hotkey` | Obs | `obs.trigger_hotkey` | rbac:obs:control, obs:control |
| `obs_input_mute` | Obs | `obs.set_input_mute` | rbac:obs:control, obs:control |
| `obs_input_volume` | Obs | `obs.set_input_volume` | rbac:obs:control, obs:control |
| `obs_media` | Obs | none by name | - |
| `obs_recording` | Obs | `obs.set_recording` | rbac:obs:control:broadcast, obs:control:broadcast |
| `obs_refresh_browser` | Obs | `obs.refresh_browser_input` | rbac:obs:control, obs:control |
| `obs_replay_buffer` | Obs | `obs.set_replay_buffer` | rbac:obs:control, obs:control |
| `obs_request` | Obs | none by name | - |
| `obs_request_batch` | Obs | `obs.raw_request_batch` | rbac:obs:control:broadcast, obs:control:broadcast |
| `obs_save_replay` | Obs | `obs.save_replay_buffer` | rbac:obs:control, obs:control |
| `obs_screenshot` | Obs | `obs.capture_screenshot` | rbac:obs:control, obs:control |
| `obs_set_preview_scene` | Obs | `obs.set_preview_scene` | rbac:obs:control, obs:control |
| `obs_set_source` | Obs | none by name | - |
| `obs_streaming` | Obs | `obs.set_streaming` | rbac:obs:control:broadcast, obs:control:broadcast |
| `obs_switch_scene` | Obs | `obs.switch_scene` | rbac:obs:control, obs:control |
| `obs_transition` | Obs | `obs.set_current_transition` | rbac:obs:control, obs:control |
| `obs_virtual_cam` | Obs | `obs.set_virtual_cam` | rbac:obs:control, obs:control |
| `pick_from_list` | PickLists | none by name | - |
| `break` | Platform | n/a (flow control) | - |
| `continue` | Platform | n/a (flow control) | - |
| `return_value` | Platform | n/a (flow control) | - |
| `run_pipeline` | Platform | `pipelines.test_run_pipeline` | rbac:pipelines:write, pipelines:write |
| `set_variable` | Platform | n/a (flow control) | - |
| `stop` | Platform | n/a (flow control) | - |
| `wait` | Platform | n/a (flow control) | - |
| `wait_for_event` | Platform | n/a (flow control) | - |
| `post_quote` | Quotes | none by name | - |
| `redemption_fulfill` | Rewards | `rewards.fulfill_redemption` | rbac:reward:redemption:fulfill, reward:redemption:fulfill |
| `redemption_refund` | Rewards | `rewards.refund_redemption` | rbac:reward:redemption:refund, reward:redemption:refund |
| `play_sound` | Sound | none by name | - |
| `stop_sound` | Sound | `sound_clips.stop` | rbac:sounds:write, sounds:write |
| `stage_effect` | Stage | none by name | - |
| `set_stream_info` | Stream | `stream.update_stream_info` | rbac:channel:title:write, channel:title:write |
| `shoutout` | Stream | `moderation.shoutout` | rbac:moderation:shoutout, moderation:shoutout |
| `start_raid` | Stream | `live_ops.start_raid` | rbac:live-ops:raids:write, live-ops:raids:write |
| `wait_until_raid_fires` | Stream | none by name | - |
| `play_tts` | Tts | none by name | - |
| `scene_release` | Tts | none by name | - |
| `scene_reserve` | Tts | none by name | - |
| `tts_clear_voice` | Tts | `tts_config.clear_user_voice` | rbac:tts:uservoice:write, tts:uservoice:write |
| `tts_set_voice` | Tts | `tts_config.set_user_voice` | rbac:tts:uservoice:write, tts:uservoice:write |
| `tts_synthesize` | Tts | none by name | - |
| `adjust_viewer_data` | ViewerData | none by name | - |
| `clear_viewer_data` | ViewerData | none by name | - |
| `set_viewer_data` | ViewerData | `viewer_data.set` | rbac:viewerdata:write, viewerdata:write |
| `vts_color_tint` | Vts | none by name | - |
| `vts_load_model` | Vts | none by name | - |
| `vts_move_model` | Vts | none by name | - |
| `vts_request` | Vts | none by name | - |
| `vts_set_expression` | Vts | none by name | - |
| `vts_trigger_hotkey` | Vts | none by name | - |
| `send_webhook` | Webhooks | none by name | - |
| `widget_event` | Widgets | `widget_test_event.fire` | rbac:widget:write, widget:write |

---

<!-- merged-from: design/capability-ledger/R4-action-to-route-first-pass.md | last change 2026-11-28 -->

# R4: pipeline action to REST route, first pass (name match, not verified)

Built 2026-11-28. Method: a scratch script split each of the 125 action types into words and looked for REST route ids from `R2-rest-ledger.md` (996 ids) that contain all the words. I read the output and kept only pairs where the verb and the noun agree. This is a name match. I did not open any controller or service, so each pair is `?` until the owner method is read. States: pair = same capability by name; none = no route id matched by name.

## Pairs I accept as likely the same capability (47 actions, counted by script)
| action | REST route id | note |
|---|---|---|
| `announce` | `chat.announce` | |
| `send_message` | `chat.send_message` | `viewer_chat.send_message` is a third door (R5 chat trace) |
| `delete_message` | `chat.delete_message` | |
| `ban` | `moderation.ban_user` | `community.ban_user` also exists: two REST doors |
| `shoutout` | `moderation.shoutout` | |
| `permit` | `permits.grant_capability`, `permits.grant_role` | one action, two routes |
| `open_giveaway` | `giveaways.open` | |
| `draw_giveaway` | `giveaways.draw` | `giveaways.redraw` has no action |
| `jar_contribute` | `savings_jars.contribute` | |
| `play_game` | `games.play` | |
| `redemption_fulfill` | `rewards.fulfill_redemption` | |
| `redemption_refund` | `rewards.refund_redemption` | |
| `music_pause`, `song_pause` | `music.pause` | two actions, one route |
| `song_resume` | `music.resume` | |
| `music_previous`, `song_previous` | `music.previous` | two actions, one route |
| `song_skip` | `music.skip` | `music_next` has no route by name (probably the same) |
| `music_seek` | `music.seek` | |
| `music_set_repeat` | `music.set_repeat` | |
| `music_set_shuffle` | `music.set_shuffle` | |
| `music_set_volume`, `song_volume` | `music.set_volume` | volume up, down and mute: no route |
| `obs_call_vendor` | `obs.call_vendor` | |
| `obs_hotkey` | `obs.trigger_hotkey` | |
| `obs_input_mute` | `obs.set_input_mute` | |
| `obs_input_volume` | `obs.set_input_volume` | |
| `obs_recording` | `obs.set_recording` | |
| `obs_refresh_browser` | `obs.refresh_browser_input` | |
| `obs_replay_buffer` | `obs.set_replay_buffer` | |
| `obs_request_batch` | `obs.raw_request_batch` | |
| `obs_save_replay` | `obs.save_replay_buffer` | |
| `obs_screenshot` | `obs.capture_screenshot` | |
| `obs_set_preview_scene` | `obs.set_preview_scene` | |
| `obs_streaming` | `obs.set_streaming` | |
| `obs_switch_scene` | `obs.switch_scene` | |
| `obs_transition` | `obs.set_current_transition` | |
| `obs_virtual_cam` | `obs.set_virtual_cam` | |
| `set_stream_info` | `stream.update_stream_info` | |
| `start_raid` | `live_ops.start_raid` | |
| `set_viewer_data` | `viewer_data.set` | |
| `stop_sound` | `sound_clips.stop` | |
| `tts_set_voice`, `tts_clear_voice` | `tts_config.set_user_voice`, `tts_config.clear_user_voice` | |
| `widget_event` | `widget_test_event.fire` | test only, not the real emit (R5 open point) |
| `run_pipeline` | `pipelines.test_run_pipeline` | test run, likely not the same capability |
| `run_code` | `code_scripts.test_run` | test run, likely not the same |

## No route id matched by name (78 actions: 69 real actions plus 9 flow-control actions; exact rows in `R4-action-table.md`, generated, checked)
These actions have no REST twin by name. Each is either a real REST gap (a dashboard or token cannot do it) or a name mismatch I could not see. Not verified.

- **Music control (14):** `music_play`, `music_play_pause`, `music_next`, `music_volume_up`, `music_volume_down`, `music_volume_mute`, `music_toggle_shuffle`, `music_cycle_repeat`, `music_transfer_device`, `music_save_track`, `music_unsave_track`, `music_toggle_saved`, `music_add_to_playlist`, `music_remove_from_playlist`; plus `music_follow_artist`, `music_unfollow_artist`, `play_track_once`, `playlist_add`.
- **Song queue (9):** `song_ban`, `song_clear_requester`, `song_current`, `song_queue`, `song_queue_open`, `song_queue_close`, `song_request`, `song_request_favorite`, `song_wrong`.
- **OBS (7):** `obs_add_browser_source`, `obs_create_scene`, `obs_filter`, `obs_set_source`, `obs_media`, `obs_request`, and the scene build pair.
- **Chat and identity (8):** `send_reply`, `send_whisper`, `unpermit`, `whitelist`, `unwhitelist`, `set_pronoun` (REST has `pronouns.put_me`: probably a pair), `timeout`, `enter_giveaway`.
- **Economy and viewer data (7):** `grant_currency`, `deduct_currency`, `check_balance`, `adjust_viewer_data`, `clear_viewer_data`, `set_counter`, `adjust_counter` (REST has `currency.adjust`: likely the pair of grant and deduct).
- **Stream and games (6):** `start_live_game`, `cancel_live_game`, `wait_until_raid_fires`, `submit_media`, `media_playback`, `stage_effect`.
- **TTS and sound (6):** `play_tts`, `tts_synthesize`, `scene_reserve`, `scene_release`, `play_sound`, and `pick_from_list` / `post_quote` (no REST create-by-action twin by name).
- **Webhook, Discord, VTube Studio (8):** `send_webhook`, `send_discord_notification`, six `vts_*` actions.
- **Pure flow control (9, no REST twin expected):** `break`, `continue`, `stop`, `return_value`, `set_variable`, `wait`, `wait_for_event`, `schedule_pipeline`, `require_tier`.

(The counts in the bullets add up approximately; exact per-action table comes with the R7 names.)

## What this says
1. **Where an action and a route both exist, the keys differ** (`R6-join-actions.md`): the REST route is checked against its own key, the action is not.
2. **69 of 116 non-flow actions (59%) have no REST twin by name** (exact count from `gen-action-table.mjs`; the 9 flow-control actions need none). For the plan's "same on every surface" goal, a REST door is missing for them: music control beyond pause/skip, song queue management, OBS scene building, whisper, reply, whitelist, currency grant and deduct, VTube Studio, Discord notification. These are M in the REST column, not in the script column. Project rule: add, never remove.
3. **Several capabilities have two or three REST doors** (`ban_user` in two controllers, `send_message` in three). R7 merges them.

## Not done
Open each pair's controller and service to confirm. Fix the bullet totals into one exact per-action table (125 rows) with the R7 ids.

---

<!-- merged-from: design/capability-ledger/R4-matrix-by-domain.md | last change 2026-11-28 -->

# R4: first-pass matrix by domain (script-generated)

Generated 2026-11-28 by `scratch-r0/matrix.mjs` from the R1 dump. Domain = REST path segment, action namespace, event prefix. The match is by normalized name, so near-misses are listed as separate domains. Counts, not per-capability cells. `0` in a column next to a non-zero REST count is a candidate gap, not a proven one.

| domain | REST | actions | script grants | events | built-in cmds | note |
|---|---|---|---|---|---|---|
| moderation | 87 | 3 | 3 | 32 | 2 | routes >> actions |
| economy | 49 | 5 | 6 | 17 | 0 |  |
| ob | 44 | 21 | 21 | 7 | 0 |  |
| billing | 33 | 1 | 1 | 9 | 0 | routes >> actions |
| music | 33 | 38 | 40 | 13 | 0 |  |
| discord | 32 | 1 | 1 | 4 | 0 | routes >> actions |
| tt | 32 | 6 | 11 | 5 | 1 |  |
| auth | 28 | 0 | 0 | 0 | 0 | REST only (no action) |
| automation | 27 | 0 | 0 | 2 | 0 | REST only (no action) |
| webhook | 23 | 1 | 1 | 5 | 0 | routes >> actions |
| liveop | 23 | 0 | 0 | 0 | 0 | REST only (no action) |
| platform | 22 | 8 | 8 | 6 | 0 |  |
| widget | 21 | 2 | 3 | 9 | 0 | routes >> actions |
| reward | 20 | 2 | 4 | 17 | 0 |  |
| giveaway | 19 | 3 | 3 | 3 | 0 |  |
| overlay | 18 | 0 | 0 | 0 | 0 | REST only (no action) |
| system | 17 | 0 | 0 | 0 | 0 | REST only (no action) |
| chat | 17 | 4 | 6 | 16 | 0 |  |
| community | 16 | 0 | 0 | 19 | 0 | REST only (no action) |
| analytic | 14 | 0 | 0 | 0 | 0 | REST only (no action) |
| codescript | 14 | 0 | 0 | 0 | 0 | REST only (no action) |
| platformdefault | 13 | 0 | 0 | 0 | 0 | REST only (no action) |
| tenant | 13 | 0 | 0 | 0 | 0 | REST only (no action) |
| spamdefense | 12 | 0 | 0 | 0 | 0 | REST only (no action) |
| gueststar | 12 | 0 | 0 | 0 | 0 | REST only (no action) |
| integration | 12 | 0 | 0 | 6 | 0 | REST only (no action) |
| pipeline | 12 | 0 | 0 | 0 | 0 | REST only (no action) |
| channel | 10 | 0 | 0 | 0 | 0 | REST only (no action) |
| user | 10 | 0 | 2 | 0 | 0 | REST only (no action) |
| federation | 10 | 0 | 0 | 6 | 0 | REST only (no action) |
| customdatasource | 10 | 0 | 0 | 0 | 0 | REST only (no action) |
| mediashare | 10 | 2 | 2 | 4 | 2 |  |
| stream | 9 | 4 | 4 | 18 | 0 |  |
| eventstore | 9 | 0 | 0 | 2 | 0 | REST only (no action) |
| builtin | 9 | 0 | 0 | 0 | 0 | REST only (no action) |
| gdpr | 9 | 0 | 0 | 0 | 0 | REST only (no action) |
| soundclip | 9 | 0 | 0 | 0 | 0 | REST only (no action) |
| trustsafety | 8 | 0 | 0 | 0 | 0 | REST only (no action) |
| eventresponse | 8 | 0 | 0 | 0 | 0 | REST only (no action) |
| marketplace | 8 | 0 | 0 | 1 | 0 | REST only (no action) |
| timer | 8 | 0 | 0 | 0 | 0 | REST only (no action) |
| viewer | 7 | 0 | 0 | 0 | 0 | REST only (no action) |
| command | 7 | 3 | 3 | 4 | 27 |  |
| dashboard | 7 | 0 | 0 | 0 | 0 | REST only (no action) |
| picklist | 7 | 1 | 1 | 0 | 0 |  |
| featureflag | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| asset | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| vt | 6 | 6 | 6 | 2 | 0 |  |
| bundle | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| compliance | 6 | 0 | 0 | 0 | 0 | REST only (no action) |
| quote | 6 | 1 | 1 | 1 | 1 |  |
| eventsub | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| support | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| egressallowlist | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| game | 5 | 2 | 2 | 0 | 0 |  |
| role | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| voicetrigger | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| widgetgallery | 5 | 0 | 0 | 0 | 0 | REST only (no action) |
| platformbot | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| chatpoll | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| chattrigger | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| permit | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| platformtemplate | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| setting | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| sr | 4 | 0 | 0 | 0 | 0 | REST only (no action) |
| supporter | 4 | 0 | 0 | 1 | 0 | REST only (no action) |
| provider | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| actionpermission | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| bot | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| permission | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| trust | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| engagement | 3 | 0 | 0 | 3 | 0 | REST only (no action) |
| pronoun | 3 | 0 | 0 | 0 | 0 | REST only (no action) |
| twitch | 3 | 0 | 0 | 8 | 0 | REST only (no action) |
| readaloud | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| job | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| supportcontact | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| audiomix | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| clip | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| chatidentity | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| feature | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| notification | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| overlaytoken | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| pipelineexecution | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| overlaythemecolor | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| sdk | 2 | 0 | 0 | 0 | 0 | REST only (no action) |
| acces | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| audit | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| errorbudget | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| event | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| health | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| impersonation | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| security | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| stat | 1 | 0 | 2 | 0 | 0 | REST only (no action) |
| usage | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| twitchbroadcasterid | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| action | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| commandpreset | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| deletepreview | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| import | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| join | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| leave | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| rendermanifest | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| reset | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| resetpreview | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| restore | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| scope | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| me | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| template | 1 | 0 | 1 | 0 | 0 | REST only (no action) |
| oauthrelay | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| oauthrelayj | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| obsbridge | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| voicelistener | 1 | 0 | 0 | 0 | 0 | REST only (no action) |
| customcode | 0 | 1 | 1 | 2 | 0 |  |
| identity | 0 | 5 | 5 | 32 | 7 |  |
| sound | 0 | 2 | 2 | 0 | 0 |  |
| stage | 0 | 1 | 1 | 0 | 0 |  |
| viewerdata | 0 | 3 | 3 | 0 | 2 |  |
| customevent | 0 | 0 | 0 | 2 | 0 |  |
| platformcontent | 0 | 0 | 0 | 1 | 0 |  |
| var | 0 | 0 | 2 | 0 | 0 |  |
| arg | 0 | 0 | 1 | 0 | 0 |  |
| http | 0 | 0 | 1 | 0 | 0 |  |
| storage | 0 | 0 | 4 | 0 | 0 |  |
| schedule | 0 | 0 | 1 | 0 | 0 |  |
| **total** | 996 | 126 | 153 | 257 | 42 | |

Domains with REST routes and no pipeline action: 93 of 113. Routes in them: 514 of 996.

---

<!-- merged-from: design/capability-ledger/R5-trace-chat-send.md | last change 2026-11-28 -->

# R5 trace: chat.send (first full ten-point trace)

Built 2026-11-28 from source reads this turn. Four surfaces send a chat message. Every proof below is a file read; no test was run. A point with no read is `?`.

Entries traced:
- REST `POST channels/{channelId}/chat/messages`: `ChatController.cs:455-506` (`[RequireAction("chat:send")]`).
- Automation REST `POST automation/v1/chat`: `AutomationDataController.cs:167-178` into `AutomationCommandService.SendChatAsync` (`:335-375`).
- Pipeline action `send_message`: `Chat/PipelineActions/SendMessageAction.cs`.
- Script grants `chat.send` and `chat.reply`: `CustomCode/ScriptHostBridge.cs:208-209`, `:492-538`.

## Result: the four entries are NOT the same on 9 of 10 points

| # | Point | REST | Automation | Pipeline | Script |
|---|---|---|---|---|---|
| 1 | Service method that runs | `IChatProvider.SendMessageAsync` (bot) or `_operatorSender.SendAsUserAsync` (operator) | `_chat.SendMessageAsync`, `SendReplyAsync`, or `_whispers.SendWhisperAsync` | `IReplyDispatcher.DispatchAsync`, or `IChatProvider.SendMessageAsBroadcasterAsync` | `chatProvider.SendMessageAsync` / `SendReplyAsync` |
| 2 | Inputs | `Message`, `SenderIdentity` (`you` default, `bot`), `ReplyToMessageId` | `Text`, `ReplyToMessageId`, `WhisperToTwitchUserId` | `message`, `sender` (`bot` default, `broadcaster`), `reply_target`, `reply_html` | one string; `chat.reply` uses the triggering message |
| 3 | Validation | trim, non-empty, max 500 chars | non-blank only, no length check read | non-empty; cut by `PipelineChatLine.Cut` | non-empty only (`ValidateMessage`), no length check read |
| 4 | Templates | none | none | resolved (`ResolvesOwnTemplates`) | none |
| 5 | Permission | key `chat:send` | token scope `chat` | none read at action level | grant `chat.send` |
| 6 | Caller identity | default: the signed-in operator's own account; `bot` option | always the bot | default bot; `broadcaster` option | always the bot |
| 7 | Output | `{data:true}` | `Result` | `ActionResult` with the sent line | void; failure only in `last.error` |
| 8 | Errors | 400 for input, 503 for send failure, Helix mapping for operator | `FORBIDDEN`, validation, `SERVICE_UNAVAILABLE` | text "send_message could not be delivered" | `UpstreamFailed` in `last.error` |
| 9 | Side effects | none beyond send | none beyond send | sets `ctx.RepliedToChat` | none read |
| 10 | Limits | none read | per-minute limit `ChatPerMinute` | none read | none read here |

Point 1 is the severe one. The plan says a second implementation is a defect. Here:
- Three paths call `IChatProvider.SendMessageAsync` directly. The pipeline goes through `IReplyDispatcher`, which also handles overlay text and reply targets. A script or REST send never reaches the overlay target.
- There is no single `chat.send` owner method that all four call.

## Differences, with severity
1. **Permission keys differ in kind.** REST `chat:send` (IAM key), automation scope `chat`, script grant `chat.send`. No join exists. High. R6 join table covers this.
2. **Rate limit only on automation.** REST has none read; a script has none read. A token holder is limited to `ChatPerMinute`; the dashboard and scripts are not. Medium. `?` until each path is read for a limiter further down (`IChatProvider` may limit inside).
3. **Length rule only on REST** (500). Pipeline cuts by its own rule. Script and automation: no check read. Medium. Twitch enforces 500, so the failure shows late and differently.
4. **Sender identity differs.** REST defaults to the operator, every other surface to the bot. Pipeline alone can send as the broadcaster. High for "one action is the same": the same words give different speakers.
5. **Whisper and threaded reply sit only in automation and script.** REST takes `ReplyToMessageId` too (operator path). Pipeline has `reply_target` (overlay or chat), no thread reply. Low to medium.
6. **Result shapes differ on all 4.** Medium.
7. **Template handling exists only in the pipeline.** Expected, since a pipeline holds variables. Record as `not possible` on REST (no variable context), with a reason.

## Proof state
- "same" cells for chat.send: 0 of 10 points on 4 surfaces. Point 1 matches only partly (3 of 4 reach `IChatProvider.SendMessageAsync`).
- Not read: the `IChatProvider` implementation limits, `IOperatorChatSender`, `IReplyDispatcher` internals, the Stream Deck path, overlay and webhook surfaces, the chat command path.

## What this means for option C
A capability `chat.send` needs one owner method with one input record (message, sender, reply-to, target), one permission key, one limiter and one result shape. All four entries become thin adapters. This trace supports the design question for Stoney: today the surfaces are four separate implementations of one idea.

---

<!-- merged-from: design/capability-ledger/R5-trace-currency-adjust.md | last change 2026-11-28 -->

# R5 trace: `currency.adjust` (change a viewer's balance)

Built 2026-11-28 from reads of `CurrencyController.cs:197-218`, `CurrencyAccountService.cs:310-329`, `GrantCurrencyAction.cs` (whole file), `DeductCurrencyAction.cs:57-71` (Grep), and a Grep of `PostLedgerEntryAsync|AdminAdjustAsync` over `server/src`.

## One owner primitive
`ICurrencyAccountService.PostLedgerEntryAsync` is the single atomic write (interface comment, line 19). 19 call sites use it. Three of them are the user-facing doors for "change a balance":

| door | caller of the primitive | subject (whose balance) | entry type | source type | actor recorded | key checked |
|---|---|---|---|---|---|---|
| REST `POST .../accounts/{viewerUserId}/adjust` | `AdminAdjustAsync` | viewer id from the route | `AdminAdjust` | none | yes, the caller | `economy:account:adjust` |
| action `grant_currency` | direct | the triggering viewer (`ctx.TriggeredByUserId`) | `EarnPipeline` | `Pipeline` | no (`ActorUserId: null`) | none in the action; `pipelines:write` from script and overlay |
| action `deduct_currency` | direct | the triggering viewer | `SpendPipeline` | `Pipeline` | no | same as grant |

## Same or different (ten points, short form)
1. **Name:** three names for one verb (`adjust`, `grant`, `deduct`). D.
2. **Arguments:** REST takes viewer (route), amount, reason. Actions take `amount` (positive int) and `reason` only. **No target viewer on the actions.** D.
3. **Subject:** REST picks any viewer. The actions credit or debit the viewer who triggered the pipeline. From a script or overlay, `OwnerActionService` sets the triggering user to the channel owner (`OwnerActionService.cs:151-154`), so `actions.invoke:grant_currency` changes the **owner's** balance and can never target a viewer. M for "grant 100 to this viewer" from a script. High.
4. **Sign:** REST uses one signed `Amount` (sign convention not read: `?`). Actions use two verbs with a positive amount. D.
5. **Entry type and source:** `AdminAdjust` with no source vs `EarnPipeline` or `SpendPipeline` with source `Pipeline`. Reports and the ledger view see them as different kinds of events. D.
6. **Audit:** REST records who did it. Actions record nobody (`ActorUserId: null`). A script that moves money leaves no actor in the ledger. High for the R6 privacy and safety review.
7. **Idempotency:** `IdempotencyKey: null` on all three. A retried script or pipeline run posts twice. Medium.
8. **Permission:** REST key `economy:account:adjust`. Actions: none inside; script and overlay use `pipelines:write` (`R6-script-reach-correction.md`). D, and the weakest check guards the money write.
9. **Events:** `PublishMovementAsync` is called in the transfer path (line 305-306). Whether `PostLedgerEntryAsync` publishes a movement event for all three: not read (`?`).
10. **Dropdowns and arguments:** the amount is a `Number` field and the reason a `Text` field. A target-viewer picker does not exist because there is no target field. M.

## Verdict
Not the same capability today. One owner method, three adapters that differ in subject, entry type, actor and permission. Recommended under option C: one capability `currency.adjust` with fields `viewer` (default: the triggering viewer), a signed `amount`, `reason`, and an optional idempotency key. The two action names become aliases of it with a preset sign, or are folded in (Stoney gate: names, R7). The ledger always records the actor, which for a script is the script owner.

## Answers to open questions
- "Should `grant_currency` and `deduct_currency` take a target viewer?" The plan's default is expose, and this trace shows the current form cannot reach a viewer from a script at all. Recommended: yes, an optional `viewer` field, default the triggering viewer (keeps every saved pipeline working).
- "One `currency.adjust` with a signed amount, or two names?" Recommended: one capability, signed amount; keep `grant_currency` and `deduct_currency` as thin preset views so saved pipelines keep working. Stoney to confirm in R7.

## Not read
The sign handling in `PostLedgerEntryAsync` (lines 115 on), `AdminAdjustCommand` validation, whether a movement event is published, the other 16 call sites, the `deduct_currency` fields.

---

<!-- merged-from: design/capability-ledger/R5-trace-music-skip.md | last change 2026-11-28 -->

# R5 trace: music.skip (second ten-point trace)

Built 2026-11-28 from source reads this turn. Proof is file reads only; no test was run. A point with no read is `?`.

Owner method: `IMusicService.SkipAsync(broadcasterId, skippedByUserId, skippedByPlatform, ct)` (`Music/MusicService.cs:421`). It sends `OwnerSkip` to the playback director and returns the director's answer. Point 1 holds for every caller found below.

Callers found (Grep `SkipAsync`, control: `MusicService.cs:421` itself hit):
- REST `POST channels/{id}/music/skip`: `MusicController.cs:481-490`, `[RequireAction("music:queue:moderate")]`.
- Pipeline `song_skip`: `Music/PipelineActions/SongSkipAction.cs:46-66`.
- Pipeline `music_next`: `Music/PipelineActions/MusicControlActions.cs:241-253`.
- Chat built-in `!skip`: `Commands/Builtins/MusicBuiltins.cs:78-121`.
- Also internal callers: `BanSongBuiltin.cs:105`, `SongBanAction.cs:93`, `SongWrongAction.cs:407`, `MusicService.cs:2375`.
- Automation REST: no skip route. The only music hits in `AutomationApi/` are the Stream Deck prefix list and a pipeline scan (`AutomationCommandService.cs:734`, `:741`, `StreamDeckActions.cs:27`).
- Script: no `music` grant in `CustomCode/` (Grep, 0 hits for `music_next|song_skip|music.skip`). Whether `actions.invoke` reaches `song_skip` or `music_next`: yes, read 2026-11-28. `ScriptCapabilityBroker.ActionGate` (lines 87-93) grants `actions.invoke:<type>` for every registered action with no allowlist, and `OwnerActionService.RunAsync` runs it under the owner's `pipelines:write` key (`R6-script-reach-correction.md`).

## Result: point 1 is the same on all 4 present entries; the other points differ

| # | Point | REST | Pipeline `song_skip` | Pipeline `music_next` | Chat `!skip` |
|---|---|---|---|---|---|
| 1 | Service method | `SkipAsync` | `SkipAsync` | `SkipAsync` | `SkipAsync` |
| 2 | Inputs | none | none | none | none |
| 3 | Validation | none beyond route id | none | none | viewer may skip only their own request |
| 4 | Templates | n/a | hard-coded line | none | composed from translation slots |
| 5 | Permission | key `music:queue:moderate` | none at action level read | same | moderator, or owner of the song |
| 6 | Caller context | `NameIdentifier` claim, platform `null` | trigger user and platform | trigger user and platform | trigger user and platform |
| 7 | Output | `{message:"Skipped to next track."}` | `ActionResult` "skipped" | `ActionResult` "skipped" | chat reply |
| 8 | Errors | `ResultResponse(result)` | failure text from the result | failure text from the result | `SkipFailureReplyAsync`, translated |
| 9 | Side effects | none besides the skip | sends English chat line `"Skipped to the next track."` | none | moderator cooldown set; chat reply |
| 10 | Limits | none read | none | none | moderator cooldown window; viewer own-song rule |

## Differences, with severity
1. **Two pipeline actions do one job.** `song_skip` and `music_next` both call `SkipAsync` with the same arguments. Only `song_skip` posts to chat. Per the plan this is a duplicate: one id, one owner, one written reason or one removed. Medium.
2. **Hard-coded English chat line in `song_skip`** (`SongSkipAction.cs:62`). The chat built-in uses translation slots. The pipeline line cannot be translated or changed by the streamer. Medium. Candidate for the rule "translations never in code".
3. **Stream Deck reaches `music_next` but not `song_skip`.** The allowlist is the prefixes `music_` and `obs_` (`StreamDeckActions.cs:28`), so `song_skip` and every other `song_*` action are out of reach. This is the allowlist gap from R1b, now shown on a real capability. High for the "every surface" goal.
4. **No automation REST route for skip.** A token holder cannot skip except through the Stream Deck action path. Medium. (The `invoke` route exists; whether it runs `music_next`: the prefix list says yes for a Deck key.)
5. **The rule for who may skip differs by entry.** REST needs `music:queue:moderate`. Chat lets a viewer skip their own request. Pipeline checks nothing at action level, so the permission depends on who may trigger the pipeline. Two permission models for one capability. High; R6 join.
6. **Caller platform lost on REST.** REST passes `null` as the platform, the others pass the real one. Low `?`: effect on credit or logs not read.
7. **No event for a skip.** Not read: whether `SkipAsync` emits a domain event. `?`. Check before the event ledger says "missing".

## Proof state
- "same" cells: point 1 only, on 4 of 4 present entries (shared trace: the four call sites above).
- Open: the script path (`actions.invoke`), the webhook and overlay surfaces, `SongRequestQueueReconciler` side effects, events.

## What this adds to the chat.send trace
`music.skip` shows the better case: one owner method already exists and every caller uses it. The problems here are at the edges (duplicates, permission model, reach limits, untranslated text), not at the owner. Option C fixes the edges once; it does not need a new owner for this capability.

---

<!-- merged-from: design/capability-ledger/R5-trace-obs-switch-scene.md | last change 2026-11-28 -->

# R5 trace: `obs.switch_scene` (the clean case)

Built 2026-11-28 from reads of `ObsController.cs:205-213`, `ObsControlService.cs:36-46`, `ObsSceneActions.cs:18-49`, plus a Grep of `SwitchScene|switch_scene` over `server/src`.

## Path
- Owner: `IObsControlService.SwitchSceneAsync(broadcasterId, sceneName)`. It sends the OBS WebSocket request `SetCurrentProgramScene` through `IObsTransport`. One implementation.
- REST: `POST channels/{channelId}/obs/scene`, `[RequireAction("obs:control")]`, body `ObsSceneRequest { Scene }`. Calls the owner directly.
- Pipeline: action `obs_switch_scene`, field `scene` of kind `PipelineActionFieldKind.ObsScene` (a channel-data picker), required. Calls the owner directly (`ObsSceneActions.cs:45`).
- Script and overlay: `actions.invoke:obs_switch_scene` (no allowlist), under `pipelines:write`.
- Token and Stream Deck: `invoke` with the `obs_` prefix allowlist, so `obs_switch_scene` is reachable there too (`StreamDeckActions.cs:28`, read earlier). Token scope, not an IAM key.
- Seeded flows use it (`RaidStartFlowSeeder.cs:243,265`), so it is proven in real pipelines.

## Ten points
1. **One owner method:** S. Both doors call the same `SwitchSceneAsync`.
2. **Name:** D (`obs.switch_scene` route id, `obs_switch_scene` action, `SwitchScene` method). Spelling agrees; only the separator differs.
3. **Arguments:** S. One argument, the scene name, on both. The REST body names it `Scene`, the action field `scene`.
4. **Dropdown:** S where it matters: the action editor shows an `ObsScene` picker. The REST side has the list route (`obs.get_scenes`, in the ledger) as the same source. Whether the script and overlay SDK expose a scene picker: not read (`?`). That is the autocomplete gap for code files.
5. **Result shape:** `?`. REST returns `ResultResponse(Result)`. The action returns `Map(ctx, result, "switched to scene '<name>'")`. Same success or failure; the text differs.
6. **Permission:** D. REST `obs:control` (one key for all OBS control, coarse). Action: none inside; script and overlay `pipelines:write`; token a scope. The source comment in `ObsSceneActions.cs:18` says "Moderator floor": a floor tier on the action, separate from the key. Where that floor is enforced for a script call: not read (`?`).
7. **Rate limit:** `?`. The invoke path allows 60 a minute. REST: not read.
8. **Events:** `?`. Whether a scene change publishes an event when done through the owner (so overlays hear it): not read. OBS itself raises `CurrentProgramSceneChanged`, which the R3 vendor event list covers.
9. **Docs and help text:** the action has localized description and field help (`pipeline.obs_switch_scene.*`). REST has the OpenAPI summary "Switch the program scene." Two texts for one thing: D, low.
10. **Reachable on every surface:** REST yes, pipeline yes, script yes (invoke), overlay yes (invoke), token yes (prefix), Stream Deck yes, chat command no built-in (`?`), UI yes (OBS panel). This is the one capability studied so far that is close to done.

## Verdict
S on owner, arguments and reach. D on name, permission key and text. The fix is the option C catalogue: one id `obs.switch_scene`, one key, the action and the route generated from it. No behavior change needed.

## Pattern for the other 20 `obs_*` actions
`R4-action-table.md` maps 19 of them to routes the same way, and the OBS service has one method each. They probably follow this shape; each still needs its own read. The raw `obs_request`, `obs_request_batch` and `obs_call_vendor` actions give any script the whole OBS WebSocket vendor surface already (86 requests in `R3`), so OBS is the best candidate for the first pilot after `reward` (it shows the "same" state cleanly).

## Not read
`SendStatusAsync`, the transport, floor-tier enforcement, scene change event, rate limit on REST, the script and overlay SDK scene picker, chat built-ins.

---

<!-- merged-from: design/capability-ledger/R5-trace-tts-speak.md | last change 2026-11-28 -->

# R5 trace: `tts.speak` (say text aloud)

Built 2026-11-28 from Grep of `tts.speak|RequestSpeakAsync|TtsSpeakRequest` over `server/src`, reads of `TtsConfigController.cs:100-132`, Grep of `PlayTtsAction.cs` (ActionType, fields, request build at lines 461-473) and of `ScriptHostBridge.cs` (lines 627-725).

## One owner, four doors
Owner: `ITtsDispatchService.RequestSpeakAsync(TtsSpeakRequest)`. The request carries text, voice override, bits amount and `CommunityStanding`, which the owner uses for its cap, censor and voice choice (`TtsCharacterCap`, `TtsDispatchService`).

| door | text | standing sent | bits sent | speaker |
|---|---|---|---|---|
| pipeline action `play_tts` (`PlayTtsAction.cs:63`) | field | from variable `user.role` (line 473) | from `user.bits` (line 469) | variables |
| script `tts.speak` (`ScriptHostBridge.cs:635`) | argument | fixed `everyone` (line 676) | 0 | optional Twitch id, optional voice |
| script `tts.speakSequence` (line 699) | segment list | fixed `everyone` (717) | 0 | triggering user |
| chat handler (`ChatMessageHandler.cs:1015`) | viewer message | the viewer's | the message's | the viewer |
| REST `POST .../tts/overlay/test` | fixed sentence | fixed `broadcaster` (119) | 0 | none, key `tts:voice:test` |

## Ten points
1. **One owner:** S.
2. **REST:** **M** for the real capability. The only REST route that speaks is a test route with a hard-coded sentence. There is no `POST tts/speak` with text and voice. A webhook, Stream Deck button or external tool cannot say custom text through the API. (Stream Deck and token `invoke` can reach `play_tts` if it matches their prefix allowlist: `music_` and `obs_` only, so no.)
3. **Name:** D. `tts.speak` (script), `play_tts` (action), `RequestSpeakAsync` (owner), `overlay/test` (REST).
4. **Arguments:** D. The action has 9 fields (text, voice, speaker, an enum and more); the script `tts.speak` takes text plus optional speaker and voice; `speakSequence` takes parts. The script SDK has no field for bits or standing.
5. **Dropdowns:** the action has a `Voice` picker and a `TtsSpeaker` picker (from the options route, dashboard only). The script has none (`R1b-pickers-reach.md`).
6. **Standing differs by door:** the action sends the triggering user's role, the script bridge always sends `everyone`. The owner changes behavior by standing (caps and censor are read from it; exact rules not read). So the same text can be treated differently depending on the door. A script that wants broadcaster treatment can call `actions.invoke:play_tts` instead of `tts.speak`; **Read this turn:** `ScriptActionInvoker.cs:59-79` takes the script's own `variables` object and passes it unchanged to `IOwnerActionService.RunAsync`; `OwnerActionService.cs:160-163` copies every entry into `context.Variables`; `PlayTtsAction.cs:469,473` reads `user.bits` and `user.role` from there. So a script can call `actions.invoke:play_tts` with `{"user.role":"broadcaster","user.bits":"1000"}` and the owner sees broadcaster standing and 1000 bits. This is a confirmed code path, not run. It is the same class as the OBS finding: the caller supplies a value the owner should derive from the acting identity. Any other action that reads `user.*` variables has the same exposure (not counted; R6 follow-up).
7. **Permission:** REST `tts:voice:test` (test only). Script `tts.speak` is a fixed grant, tier `low` (`ScriptCapabilityBroker.cs:58,60`) with a feature gate. The action has no key; script reach uses `pipelines:write`. Three vocabularies, none equal to `tts:voice:*`.
8. **Idempotency and limits:** the owner has a character cap and a monthly allowance (`TtsCharacterCap.cs`, `TtsMonthlyAllowance.cs`) that apply to every door. REST rate limit policy `WriteExpensive` on the test route only.
9. **Events:** an overlay hears the speak through `TtsSpeakBroadcastHandler` -> `WidgetNotifier.TtsSpeakAsync`. Whether webhooks and scripts can hear "tts spoken": `?`.
10. **Preview:** `CaptureScriptHostBridge` makes the script test-run return the voice the channel would use without speaking. Good: a script preview mode exists for this one capability only.

## Verdict
Same owner, four adapters, three different standing rules, and no REST door for the real capability. Under option C: one `tts.speak` capability (text, voice, speaker, bits, standing as an owner-set value that a caller cannot raise above their own), generated into the REST route, the action and the SDK member. Standing is derived from the acting identity on every door, never fixed by the door.

## R6 follow-up: other actions that read `user.*` variables
Source: Grep of `"user.(id|role|bits|login|name|is_*|level)"` over `*Action*.cs`, this turn. The pattern is limited, so these counts are a floor.

Authority or target reads: `SongRequestAction.cs:87` (`user.role`, the requester's role for request rules), `PlayTtsAction.cs:469,473` (`user.bits`, `user.role`), `BanAction.cs:53` and `TimeoutAction.cs:59` (`user.id` as the fallback target when no target parameter is set).
Name only (a label, lower risk): `WhitelistActions.cs:50`, `SubmitMediaAction.cs:71`, `ViewerDataActions.cs:315` (`user.name`).

So 4 actions read an authority or target variable and 3 read a name. Through `actions.invoke` a script supplies all of them. For `ban` and `timeout` the script picks the target anyway. `song_request` and `play_tts` trust the supplied role. Fix shape for R8: the owner builds `user.*` from the acting identity and ignores caller values for those keys.

## Not read
The owner's use of standing (cap and censor rules), which other actions read `user.*` variables, event delivery to webhooks, the bridge's feature gate, `tts_synthesize` and the voice-assignment actions.

---

<!-- merged-from: design/capability-ledger/R6-join-action-checks.md | last change 2026-11-28 -->

# R6 join, all areas: which actions check anything themselves

Checked 2026-11-28. Reads: Grep over `NomNomzBot.Infrastructure/**/*Action*.cs` for `IPermissionService|IAuthorization|IPermissionChecker|HasPermission|CanAsync|RequireAction|IsAllowed|ActionAuthorizer` (1 hit, a comment) and for `IRoleResolver|ctx.UserRole|IsBroadcaster|IsModerator` (13 hits in 5 files: `PlayGameAction.cs`, `PermitAction.cs`, `UnpermitAction.cs`, `WhitelistActions.cs`, `ActionAuthorizationService.cs`), plus `WhitelistActions.cs:123-141`.

## Finding
- 0 of the 125 actions call an IAM key check. The one Grep hit for key-style checks is a comment (`WhitelistActions.cs:126`): "enforced in-action since a pipeline has no `[RequireAction]` floor of its own". That sentence is the code's own statement of the gap.
- 5 actions inject `IRoleResolver`: `permit`, `unpermit`, `whitelist`, `unwhitelist`, `play_game`. For `whitelist` the comment says Broadcaster-only is enforced in the action. For the other 4 I read only the constructor, not the check: `?`.
- That means 120 of 125 actions have no permission check of their own, and 5 have an ad hoc role check. The `ActionAuthorizationService` (3 hits) is a separate class; what it guards: not read.
- These in-action checks use the triggering user. From a script or overlay the triggering user is the channel owner (`OwnerActionService`), so the check passes as Broadcaster. The check protects chat-triggered pipelines, not the script path.

## Meaning
This generalizes `R6-join-obs-floors.md`: the OBS gap is the rule, not an exception. Every REST key with a tier (such as Critical) has no counterpart on the action path. Three styles of check exist today: REST keys (996 routes), an ad hoc role check in 5 actions, and `pipelines:write` plus a tier label on the invoke path. Under option C there must be one: the capability's key, checked on every surface with the acting identity (for a script, the script's grant, not the owner).

## Slice check (first failing test for S-CAP)
A test that runs `OwnerActionService.RunAsync` for a Mod-level user with `grant_currency`, `obs_request` and `run_code`, and expects a denial where the REST twin key is above Mod. It fails today. It becomes the guard that no action can be added without a key.

## Update: `ActionAuthorizationService` read (Grep, lines 25-42, 130-196)
- It is the IAM key authority, not an action guard. `AuthorizeActionAsync` allows a caller when their resolved level meets the key's level, or the broadcaster delegated that capability. Every key row carries `FloorLevel` and `FloorTier`; a channel override is clamped between the floor and Broadcaster (`SetActionOverrideAsync`, line 190-196), so a broadcaster cannot lower a key below its floor.
- So floors and tiers are real data on the key. The gap is only that the action path calls this service with one key (`pipelines:write` in `OwnerActionService`) and never with the key of the capability it runs. The fix is small in shape: the invoke path asks `AuthorizeActionAsync(<capability key>)` for the acting identity.
- This closes the question "do floor tiers fold into key tiers": yes, on the key row. They are not folded on the action path.

## Not done
Read the 4 role checks. The per-area key and tier table for every action (needs the R7 capability ids to be final; the by-name twin column in `R4-action-table.md` is the interim).

---

<!-- merged-from: design/capability-ledger/R6-join-actions.md | last change 2026-11-28 -->

# R6: join table, pipeline actions (`actions.invoke:<type>`) against REST keys, by area

Built 2026-11-28. Source: Grep `ActionType\s*=>\s*"..."` over `server/src` (125 real hits plus one false hit in `PipelineActionFieldDescriptor.cs:262`). The earlier "126" is not reproduced by this pattern: one action may be declared another way (not found, `?`). `check-actions.mjs` recounts per area and fails if this table is out of date.

Rule for every row: script and overlay run the action under `pipelines:write` only (`R6-script-reach-correction.md`). The "REST key" is what the same capability needs on REST. If they differ, a user without the REST key can still do it from a script.

<!-- areas:start -->
| area (folder) | actions | REST key family for the same capability | script/overlay check today | gap |
|---|---|---|---|---|
| Billing | 1 | `billing:*` (tier gate; the action only reads a tier) | `pipelines:write` | none (read-only gate) |
| Chat | 4 | `chat:send`, `chat:announce`? | `pipelines:write` | key bypass for send, announce, whisper |
| Commands | 3 | `commands:*`, `pipelines:write` (schedule) | `pipelines:write` | counters: REST key `commands:write`? not read |
| CustomCode | 1 | `scripts:*`? | `pipelines:write` | `run_code` nests a script: check not read |
| Discord | 1 | `discord:*` | `pipelines:write` | key bypass |
| Economy | 5 | `economy:account:adjust`, `economy:transfer:write`, `economy:account:read` | `pipelines:write` | money moves under a pipeline key, not the economy key |
| Games | 2 | `games:session:*` | `pipelines:write` | key bypass |
| Giveaways | 3 | `giveaway:*` | `pipelines:write` | key bypass |
| Identity | 5 | `permit`, `whitelist`, `pronoun` keys | `pipelines:write` | permit and whitelist are moderation grants: key bypass |
| MediaShare | 2 | `mediashare:*` | `pipelines:write` | key bypass |
| Moderation | 3 | `moderation:ban`, `moderation:timeout`, `moderation:delete` | `pipelines:write` | ban, timeout, delete run without the moderation key |
| Music | 38 | `music:*` (queue, request, control, playlists) | `pipelines:write` | key bypass; 37 in the music draft, recounted 38 here |
| Obs | 21 | `obs:*` | `pipelines:write` | key bypass |
| PickLists | 1 | `picklist:*` | `pipelines:write` | key bypass |
| Platform (core flow) | 8 | none (flow control) | `pipelines:write` | none |
| Quotes | 1 | `quote:*` | `pipelines:write` | key bypass |
| Rewards | 2 | `reward:manage` | `pipelines:write` | refund and fulfil under a weaker key |
| Sound | 2 | `sounds:*` | `pipelines:write` | key bypass |
| Stage | 1 | `stage:*`? | `pipelines:write` | not read |
| Stream | 4 | `live-ops:*` (raid, shoutout, stream info) | `pipelines:write` | raid and title change under a weaker key |
| Tts | 6 | `tts:*` | `pipelines:write` | key bypass |
| ViewerData | 3 | `viewerdata:*` | `pipelines:write` | key bypass |
| Vts | 6 | `vts:*`? | `pipelines:write` | not read |
| Webhooks | 1 | `webhooks:outbound:*` | `pipelines:write` | can trigger any endpoint |
| Widgets | 1 | `widget:write` | `pipelines:write` | key bypass |
<!-- areas:end -->

Total: 125.

## Result
- **Every area except flow control and the billing gate has a key bypass on script and overlay calls.** Fix in option C: the single catalogue check runs the capability's key for the caller, on every surface.
- **Highest risk, in order:** moderation (3), economy (5), identity permit and whitelist (5), stream raid and title (4), webhooks (1).
- Areas with `?` need the REST key read from the ledger by capability id (R7). This table is by area on purpose; the per-action join needs the R7 names.

## Not done
Per-action rows (125). Automation-scope column. The 126th action.

---

<!-- merged-from: design/capability-ledger/R6-join-fixed-script-grants.md | last change 2026-11-28 -->

# R6: join table, the 27 fixed script grants against REST keys (first slice)

Built 2026-11-28. Script side: `ScriptCapabilityBroker.cs:40-80` (read). REST side: keys from `R2-rest-ledger.md` (Grep this turn). Join is by hand, by what the grant does. `none` means I found no REST route for it. `?` means I could not decide without reading the owner service. Keys in the REST column are checked by `check-join.mjs` (they must exist in the ledger).

Tier column: the grant's tier in the broker (`low` or `tos`). SideEffect: the broker's flag.

| script grant | tier | side effect | REST route (id) | REST key | same key? | note |
|---|---|---|---|---|---|---|
| `chat.send` | tos | yes | `chat.send_message` | `chat:send` | D: two vocabularies | R5 chat trace: 4 implementations |
| `chat.reply` | tos | yes | `chat.send_message` (reply field?) | `chat:send` | ? | reply may be a field of the same route |
| `music.queue` | tos | yes | `music.add_to_queue` | `music:request:submit` | D | a request add, as the music draft says |
| `music.nowPlaying` | low | no | `music.get_now_playing` | `music:queue:read` | D | |
| `economy.read` | low | no | `currency.get_account` | `economy:account:read` | D | which of 3 account reads the grant uses: not read |
| `reward.get` | low | no | `rewards.get_reward` | `reward:read` | D | |
| `reward.update` | tos | yes | `rewards.patch_reward` | `reward:manage` | D | |
| `tts.speak` | low | yes | none | none | n/a | no plain speak route; only `tts_config.test_voice` (`tts:voice:test`) |
| `tts.speakSequence` | low | yes | none | none | n/a | same |
| `tts.voice.get` | low | no | `tts_config.get_user_voice` | `tts:voice:read` | D | |
| `tts.voice.set` | low | yes | `tts_config.set_user_voice` | `tts:uservoice:write` | D | |
| `tts.voice.list` | low | no | `tts_config.get_voices` | `tts:voice:read` | ? | |
| `widget.emit` | low | yes | `widget_test_event.fire` | `widget:write` | ? | test event is not the same as emit |
| `stats.viewer` | low | no | `viewer_profile.get_profile` | `chat:viewer:read` | ? | profile source "same as `{viewer.*}` stats" per broker comment |
| `stats.stream` | low | no | `dashboard.get_stream_stats` | `dashboard:read` | ? | the overlay copy is anonymous |
| `user.get` | low | no | `users.get_user` | none (no key) | D | open no-key route in `R6-no-key-routes.md` |
| `user.lookup` | low | no | none | none | n/a | Helix Get Users by login with the app token; no REST route |
| `template.render` | low | no | `templates.get_helpers` | `commands:read` | ? | helpers list is not the render |
| `schedule.pipeline` | low | yes | `pipelines.test_run_pipeline` | `pipelines:write` | ? | different thing: delayed run; no REST route for a delayed run found |
| `vars.read`, `vars.write`, `args.get` | low | read, write, read | none | none | n/a | script-local; no REST |
| `storage.get` | low | read | `overlay.get_script_storage_value` | anonymous | D | overlay-token read only |
| `storage.set` | low | write | none | none | n/a | no REST route |
| `storage.delete` | low | write | none | none | n/a | no REST route |
| `storage.list` | low | read | none | none | n/a | no REST route |
| `http.fetch` | tos | yes | none | none | n/a | outbound call; the `egress_allowlist` keys (`egress:allowlist:*`) govern it |

Count: 27 grants = 18 rows of one grant + vars/args 3 + storage 4 + 2 (the 3 `tts.voice.*` are counted in the 18). Check: 1 chat.send, 2 chat.reply, 3 music.queue, 4 music.nowPlaying, 5 economy.read, 6 reward.get, 7 reward.update, 8 tts.speak, 9 tts.speakSequence, 10-12 tts.voice x3, 13 widget.emit, 14 stats.viewer, 15 stats.stream, 16 user.get, 17 user.lookup, 18 template.render, 19 schedule.pipeline, 20-22 vars/args, 23-26 storage, 27 http.fetch = 27. ✓.

## Result
- **Same key on both sides: 0 of 27.** The two vocabularies never meet (REST `domain:noun:verb`, script `noun.verb`). This confirms R6's earlier "1 of 27 after normalizing" in a stricter form: even where I judged the route to be the same capability, the strings differ.
- **No REST counterpart for 10 grants:** `tts.speak`, `tts.speakSequence`, `user.lookup`, `vars.*`, `args.get`, `storage.set|delete|list`, `http.fetch`. For `tts.speak`, `user.lookup` and `storage.*` that is a gap in REST (a token or dashboard cannot do it). For `vars.*` and `args.get` it is correct (script-local).
- **Tier is a third vocabulary.** `low` and `tos` is a platform-safety tier, not a permission. The plan's permission model (R6) must say how it relates to the IAM key: proposal in `R7-R9-proposal.md` (unchanged).
- **Several grants guard a write under a read-style name** (`music.queue`, `economy.read` is honest). `widget.emit` has no true REST twin.

## Not done
Same join for the 126 `actions.invoke:<type>` grants against their REST keys (needs the capability ids from R7). Owner service reads for the rows marked `?`. The automation-scope column (token scopes) of the join.

---

<!-- merged-from: design/capability-ledger/R6-join-obs-floors.md | last change 2026-11-28 -->

# R6 join, OBS: key tier and floor versus what an action enforces

Checked 2026-11-28. Reads: `ActionDefinitionSeeder.cs:373-389` and `:184`, `ObsController.cs` (Grep of `RequireAction("obs:control:broadcast")`: lines 501, 511, 563, 574, 585), `Obs/PipelineActions/*.cs` (Grep of `ActionType`, `ctx.BroadcasterId` and floor comments). This answers two open R6 questions for OBS only. Other areas are not read.

## What the keys say (REST)
| key | default role | tier | grantable |
|---|---|---|---|
| `obs:config:read` | Broadcaster | - | yes |
| `obs:config:write` | Broadcaster | Critical | no |
| `obs:control` | Editor, floor lowerable to Mod (`MFloor`) | Critical | yes |
| `obs:scene:read` | Mod | - | yes |
| `obs:control:broadcast` | Broadcaster | Critical | yes |
`obs:control:broadcast` guards 5 REST routes (start and stop stream and recording, raw requests; seeder comment line 375 says "start/stop stream & recording, raw requests ... broadcaster-only").
`pipelines:write` is a Mod key (`:184`).

## What the actions enforce
- Source comments call the scene, audio and build actions "Moderator floor" and the output and raw actions "Broadcaster floor in the palette" (`ObsOutputAndRawActions.cs:21`). The Grep found no role or key check inside any OBS action body: each calls the owner with `ctx.BroadcasterId`. So the "floor" is a label for the action palette, not a runtime check. (Not proven for the palette code itself: `?`. I did not read the palette filter.)
- `obs_request`, `obs_request_batch` and `obs_call_vendor` pass any OBS WebSocket request to the owner (`ObsOutputAndRawActions.cs:167,239,318`).

## Mismatch (answers the open contradiction)
1. Floor tiers do not fold into key tiers. A key carries a tier and a floor on REST. A pipeline action carries neither.
2. A script or overlay reaches every action through `actions.invoke:<type>`, gated by `pipelines:write` (Mod). So a Mod-level writer can run `obs_request` with `StartStream` or `StopRecord`, which REST gives only to `obs:control:broadcast` (Broadcaster, Critical). The broker comment "no critical capability reaches `run_code`" is true for keys it mints by name, but `ActionGate` has no tier filter, so Critical OBS control is reachable.
3. Not proven by running it: I read the code path, I did not invoke `obs_request` from a script. A runtime proof needs a test that calls the invoke path with a Mod user and `obs_request`. That test is the first slice check (it must fail today).
4. This is the plan's default made concrete: "risk is handled by permission". The fix under option C is that the capability's key (with tier and floor) is checked on every surface, including the action and the invoke path, with no per-surface key.

## Count
OBS action types in the R4 table: 22 (21 named plus the raw group). Of these, 3 raw actions plus the output actions map to a broadcaster-only REST key and carry no runtime check: exact count of output actions needs the action table column; the table lists the route twin but not the key. Add a `key` and `floor` column to `gen-action-table.mjs` as the next step.

## Not done
The palette filter that applies the floor label. The same join for the other 24 action areas (music, tts, moderation, currency and so on). Whether `OwnerActionService` could carry the acting user so the key check can run.

---

<!-- merged-from: design/capability-ledger/R6-no-key-routes.md | last change 2026-11-28 -->

# R6: routes with no permission key and not anonymous (script-generated)

Generated 2026-11-28 from `rest.json`: 66 routes in 16 controllers. Each needs a written reason ("any signed-in user", "owner-scoped by route") or a key. The check reads `policies` and `actionKeys`; an inline check in the method body would not show here, so a route may still be guarded in code. Verify each before assigning a key.

## Read so far (2 of 16 controllers)
- `AutomationData` (16 routes): the controller carries `[Authorize(AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName)]` (`AutomationDataController.cs:32`). The guard is an API token, not a policy key. Scope checks inside the methods: not read. Proposed reason: "token-scoped, scope list in the token". Needs the scope-to-capability join (R6).
- `Gdpr` `POST gdpr/erasure` is the one destructive route with no key. It is a self-service request by the signed-in user: not read whether the method checks the caller. Must be verified before the reason "own data only" is written.
- Attribute read of the other 15 controllers (grep of `[Authorize]`, `[AllowAnonymous]`, `[RequireAction]`, one pass, positive control: `[RequireAction("analytics:read")]` found at `AnalyticsController.cs:46`):
  - Every one has class-level `[Authorize]` (signed in), except `Pronouns` and `WidgetGallery`, which mix `[AllowAnonymous]` and `[Authorize]` per method, and `Auth` (per method), and `ViewerSelf` (class-level `[Authorize]`, no route prefix).
  - The no-key routes in them are the methods that carry only `[Authorize]` next to siblings with `[RequireAction(...)]`. Examples: 4 routes in `Analytics`, 3 in `TtsConfig`, 2 in `PlatformTemplates`, 1 each in `Roles`, `Currency`, `Community`, `Channels` (4).
  - Extractor gap found: `AnalyticsController.cs:23-28` (doc comment) and `:269` show viewer routes authorize in the method body (`authorization.AuthorizeActionAsync(...)`), "self-or-Gate-2", not by attribute. `rest.json` reads attributes only, so in-body checks show as "no key". Fix for R1: extend the extractor to find `AuthorizeActionAsync` calls and their key argument, then re-run this list. Until then, the 66 are an upper bound.
  - Result of the follow-up read: 9 `AuthorizeActionAsync` calls sit in 6 controllers (`Analytics`, `Chat`, `Currency`, `EconomyLeaderboards`, `Games`, `Users`). They use the keys `analytics:viewer:read`, `moderation:read`, `community:read` and three constants (`MoveOthersMoneyAction`, `ManageOthersConsentAction`, `ReadOthersHistoryAction`). Of the 26 channel-scoped no-key route rows left after removing `AutomationData` and `Gdpr`, 20 are `me` routes (own data) and 4 are viewer routes guarded by that in-body helper. The write route `POST platform-templates/{id}/install` has no attribute, but its service authorizes: `PlatformTemplateUpdateService.cs:103` (and `:87`) call `AuthorizeActionAsync`. So guards sit in the controller body AND in services. No unguarded route is confirmed; the keys for these routes need a source read per service. The extractor must follow service calls too, or each capability row records its key by hand from the owner service.
  - Remaining open: `GET users/{userId}` (`Users`, in-body `community:read` at `UsersController.cs:72`, likely this one), `POST channels` (onboard, any signed-in user, by design), `GET channels/directory`, `GET channels/moderated`, `GET channels/{channelId}/render-manifest`: reason not yet written.
  - Old open check, kept for the record: for the other channel-scoped ones (`channels/{channelId}/...`) whether a channel-membership filter runs when no `[RequireAction]` is present. Not read. If none runs, any signed-in user could call them for any channel: a possible security gap, to verify first, before any reason is written.
  - Self-service routes (`users/me/...`, `ViewerSelf`, `Gdpr`, `FavoriteEmotes`, `Pronouns`) fit the reason "own data only, caller id from the token". The caller check inside each method is not read.

## Analytics (4)
- GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}` (GetViewer)
- GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/engagement` (GetViewerEngagement)
- POST `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/opt-out` (SetViewerOptOut)
- GET `channels/{channelId:guid}/analytics/viewers/{viewerUserId:guid}/streak` (GetViewerStreak)

## Auth (9)
- GET `auth/identities` (GetMyIdentities)
- DELETE `auth/identities/{identityId:guid}` (UnlinkIdentity)
- POST `auth/identities/{identityId:guid}/primary` (SetPrimaryIdentity)
- POST `auth/identities/{provider}/link` (StartIdentityLink)
- POST `auth/identities/{provider}/link/poll` (PollIdentityLink)
- POST `auth/impersonation/exit` (ExitImpersonation)
- POST `auth/logout` (Logout)
- POST `auth/logout/all` (LogoutAll)
- GET `auth/me` (GetCurrentUser)

## AutomationData (16)
- POST `automation/v1/chat` (SendChat)
- GET `automation/v1/commands` (ListCommands)
- GET `automation/v1/events/history` (GetEventHistory)
- GET `automation/v1/info` (GetInfo)
- POST `automation/v1/invoke` (Invoke)
- GET `automation/v1/music/devices` (GetMusicDevices)
- GET `automation/v1/music/now-playing` (GetNowPlaying)
- GET `automation/v1/music/playlists` (GetMusicPlaylists)
- GET `automation/v1/obs/inputs` (GetObsInputs)
- GET `automation/v1/obs/scene-items` (GetObsSceneItems)
- GET `automation/v1/obs/scene-transitions` (GetObsSceneTransitions)
- GET `automation/v1/obs/scenes` (GetObsScenes)
- GET `automation/v1/obs/source-filters` (GetObsSourceFilters)
- GET `automation/v1/obs/state` (GetObsState)
- GET `automation/v1/pipelines` (ListPipelines)
- POST `automation/v1/refresh` (Refresh)

## Channels (4)
- GET `channels` (ListChannels)
- POST `channels` (OnboardChannel)
- GET `channels/directory` (SearchDirectory)
- GET `channels/moderated` (GetModeratedChannels)

## Community (1)
- GET `channels/{channelId}/community/me/standing` (GetMyStanding)

## Currency (1)
- GET `channels/{channelId}/economy/accounts/me` (GetMyAccount)

## FavoriteEmotes (3)
- PUT `users/me/favorite-emotes` (Add)
- GET `users/me/favorite-emotes` (List)
- DELETE `users/me/favorite-emotes/{provider}/{emoteId}` (Remove)

## Gdpr (9)
- POST `gdpr/consents` (GrantConsent)
- GET `gdpr/consents` (ListConsents)
- DELETE `gdpr/consents/{consentType}` (WithdrawConsent)
- POST `gdpr/erasure` (RequestErasure) DESTRUCTIVE
- GET `gdpr/erasure/preview` (PreviewErasure)
- GET `gdpr/export` (ExportData)
- POST `gdpr/opt-out` (RequestOptOut)
- GET `gdpr/requests` (ListRequests)
- GET `gdpr/requests/{id:guid}` (GetRequest)

## PlatformTemplates (2)
- POST `channels/{channelId}/platform-templates/{definitionId:guid}/copies/{rowId:guid}/update` (ApplyUpdate)
- POST `channels/{channelId}/platform-templates/{definitionId:guid}/install` (Install)

## Pronouns (1)
- GET `pronouns/me` (GetMe)

## RenderManifest (1)
- GET `channels/{channelId}/render-manifest` (GetManifest)

## Roles (1)
- GET `channels/{channelId}/roles/effective/me` (EffectiveMe)

## TtsConfig (3)
- DELETE `channels/{channelId}/tts/me/voice` (ClearOwnVoice)
- GET `channels/{channelId}/tts/me/voice` (GetOwnVoice)
- PUT `channels/{channelId}/tts/me/voice` (SetOwnVoice)

## Users (5)
- GET `users/{userId}` (GetUser)
- GET `users/{userId}/channels` (GetUserChannels)
- GET `users/{userId}/profile` (GetUserProfile)
- PUT `users/{userId}/profile` (UpdateUserProfile)
- GET `users/{userId}/stats` (GetUserStats)

## ViewerSelf (5)
- GET `channels/{channelId:guid}/viewer/me` (GetMySummary)
- GET `channels/{channelId:guid}/viewer/me/commands` (GetMyCommands)
- GET `channels/{channelId:guid}/viewer/me/messages` (GetMyMessages)
- GET `channels/{channelId:guid}/viewer/me/queue` (GetMyQueue)
- GET `me/watched-channels` (GetWatchedChannels)

## WidgetGallery (1)
- POST `widget-gallery` (SubmitGalleryItem)

---

<!-- merged-from: design/capability-ledger/R6-permission-first-cut.md | last change 2026-11-28 -->

# R6 first cut: permission coverage by surface

Made 2026-11-28 by script over the R1 dump (`rest.json`, `script-grants.json`). Status: facts only. The rule choices wait for the R8 gate.

## REST (996 routes)
| Class | Routes | Reading |
|---|---|---|
| Anonymous | 72 | login, callbacks, public pages, overlay assets |
| IAM action key on the route | 719 | the normal channel permission path |
| Platform policy, no action key | 139 | admin: tenant, billing, iam, featureflag, trust-safety, compliance, content, gallery |
| Authorize only (no key, no policy) | 66 | self-service: identity link, logout, gdpr, own voice, own profile, favorite emotes, automation v1 (`chat`, `invoke`, `refresh`), channel create, widget gallery submit |
| Marked destructive | 46 | |

Note: 205 = 139 + 66 authed routes with no action key. Admin routes use platform policies (for example `iam:manage` 32, `platform:defaults:manage` 13), a second permission vocabulary beside channel IAM keys.

## Script SDK grants (153)
- Floor tier: `tos` 131, `low` 22. Side-effecting: 139.
- 126 grants are `actions.invoke:<type>`. They inherit the action's own check only through the grant key, not through the IAM action key of the matching REST route.
- 3 grants have no bridge handler (`vars.read`, `vars.write`, `args.get`).

## Open questions for R6 (not settled by this cut)
1. Is the IAM action key of a REST route the same string as the grant key a script needs for the same capability? Today the two vocabularies differ (`reward:manage` against `reward.update` and `actions.invoke:<type>`). Capability rows must carry one key.
2. The 66 authorize-only routes: each needs a reason (self-service by design) or a key.
3. Owner rule 2026-10-13 ("this is just a normal IAM permission or user role") says a critical capability uses the same IAM check as anywhere, with no extra prompt. The plan's critical-capability text must follow that rule.
4. Surfaces with no permission check at all (overlay `actions.invoke` runs as the channel owner) need the owner-scope rule written down.

## Next
- Join each REST action key to its pipeline action and script grant by capability id (R4).
- Check every grant of tier `tos` against the lowest role that holds the matching IAM key.

---

<!-- merged-from: design/capability-ledger/R6-permission-settlement.md | last change 2026-11-28 -->

# R6: permission settlement (DRAFT, follows the owner's 2026-10-13 rule)

Written 2026-11-28 from `R6-permission-first-cut.md` and a fresh count over the R1 dump (`rest.json`, `script-grants.json`, `actions.json`).

## Counts (script run this session)
- Distinct REST permission keys (policies plus action keys): 513.
- Script grants: 153. Of them 27 are fixed keys (`vars.read`, `chat.send`, `music.nowPlaying`, `economy.read`, `http.fetch`, ...) and 126 are `actions.invoke:<type>`, one for each of the 126 pipeline actions (0 actions without an invoke grant).
- Fixed grants whose key equals a REST key after normalizing `:` and `.`: 1 of 27. The two vocabularies are separate: REST uses `domain:verb` (`reward:manage`), scripts use `noun.verb` (`user.get`) and `actions.invoke:<type>`.
- Grant floor tiers: `low` 22, `tos` 131 (the `floorTier` field, values as extracted).
- Role gates on REST routes: the `roles` field is empty on every route, so role checks are done through policies, not a role list.

## Settlement of the open conflict
The first cut left one conflict: should a "critical" capability need an extra approval step beyond its permission key? The owner decided on 2026-10-13: "why are we asking? this is just a normal IAM permission or user role". So:
1. A capability has exactly one permission key. No separate approval flow. Danger shows as a tier on the key (used for the dashboard's role editor), not as an extra gate.
2. REST, script, pipeline, Automation API and Stream Deck all check that same key for the same capability. A script grant becomes the capability key, not a second vocabulary.
3. `actions.invoke:<type>` stays as a coarse switch only while an action has no capability id. When a capability exists, the grant is its key.

## Work this creates (R9 slices, not done)
- Join table `capability id -> REST key -> grant`, generated, with a failing check when one capability has two different keys.
- Rename plan for the 27 fixed grants onto the capability keys (part of the name migration, no aliases).
- A reason or a key for each of the 66 REST routes with no key and not anonymous (`R2-rest-ledger.md`, "no IAM key"). Candidates are authorize-only routes: each needs one of: add a key, or "any signed-in user" written as the reason.
- Privacy flag on secret-returning capabilities (for example `giveaway.winner.reveal_code`): the strictest key, never delivered to overlay or broadcast events.

## Not decided here
Whether the 22 `low` and 131 `tos` floors stay as extracted or fold into the key tiers. Needs the owner (it changes who may run scripts that call an action).

---

<!-- merged-from: design/capability-ledger/R6-script-reach-correction.md | last change 2026-11-29 -->

# R6: script and overlay reach is every pipeline action (correction)

> **Owner decision 2026-11-29: the reach below is intended.** Scripts, pipelines and overlays run as the streamer. No per-action check runs when the work is saved or when it runs. The control is who may edit: it starts at Editor, and the broadcaster may lower it to Moderator or grant it to one named user. See `spec/roles-permissions.md`.

Built 2026-11-28 from three source reads this turn: `CustomCode/ScriptCapabilityBroker.cs:38-93`, `CustomCode/ScriptActionInvoker.cs:20-105`, `Commands/OwnerActionService.cs:27-109`.

## What the code does
1. The fixed script catalogue has 27 entries (lines 40-80): `vars.read`, `vars.write`, `args.get`, `user.get`, `user.lookup`, `chat.send`, `chat.reply`, `music.queue`, `music.nowPlaying`, `economy.read`, `http.fetch`, `storage.get|set|delete|list`, `tts.speak`, `tts.speakSequence`, `widget.emit`, `reward.get`, `reward.update`, `stats.viewer`, `stats.stream`, `template.render`, `tts.voice.get|set|list`, `schedule.pipeline`. Tiers: `low` or `tos` only. (An earlier Grep showed 24 because its pattern missed the three `tts.voice.*` keys, which have two dots. 24 + 3 = 27, matching R1.)
2. Any registered `ICommandAction` is reachable from a script. `ActionGate` (lines 87-93) builds a grant `actions.invoke:<type>` (tier `tos`) for each action type that is registered. There is no allowlist and no prefix filter. So a script can run `song_skip`, `ban`, `obs_*`, `start_raid`, and every other action.
3. `OwnerActionService.RunAsync` executes it. It finds the action by type (lines 56-62), then checks one key, `pipelines:write`, for the channel owner (line 37, 75-85). It does not check the action's own IAM key. Then it rate-limits to 60 invocations a minute per partition (line 44, 87-97) and times out at 45 seconds (line 47). A failed run publishes `OwnerActionFailedEvent` to the inbox, tagged `script` or `widget` (lines 115-137). Widgets use the same service, so an overlay reaches every action the same way.
4. The token surface is narrower: automation `invoke` and the Stream Deck use a prefix allowlist (`music_`, `obs_`). Script and overlay are not limited that way.

## What this corrects
My domain drafts wrote the script cell as `M` for most capabilities that have a pipeline action, and several said "script has 0 of N". That was wrong where an action exists. Rule from now on: **if a capability has a pipeline action, its script cell is `S via actions.invoke:<type>` and its overlay cell is `S via widget invoke`.** The gap is only where no action exists (reads, setup, management). The headline "script reach is tiny" must read: script reaches every action (126), but only 27 direct typed members, and nothing that has no action (about 940 REST routes have no action at all, and no read has one in most domains).

Affected lines, corrected in this commit: `domains/obs.md` finding 1, `domains/music.md` finding 3, `domains/tts.md` finding 1, `domains/moderation.md` finding 2, `R5-trace-music-skip.md` open point. Other drafts that say "Script M" next to a pipeline `S` or `D` cell have the same error. Not yet swept: `reward.md`, `timer.md`, `quote.md`, `picklist.md`, `giveaway.md`, `economy.md` already show `actions.invoke` in their cells; `chat.md`, `discord.md`, `community-stream-viewers.md` do not, and still need the rule applied (`?` list below).

## New findings from the read
1. **Permission mismatch (R6, high).** Script and overlay actions run under the owner's single `pipelines:write` key, not under the action's own key. A channel owner who has `pipelines:write` but lacks, say, `moderation:ban` still lets a script ban. Whether the action bodies re-check their own key: not read (`ExecuteAsync`, line 139 on). This is the case where "one capability, one key" is false today. It decides R6's join table: the grant for a script call must be the capability's key.
2. **The gate is per action type, not per capability.** A script that names `actions.invoke:ban` gets all of `ban`. Fine-grained scoping (ban only with a duration under N) does not exist. Not a gap for the plan; a note for R6.
3. **One key vocabulary gap stays:** direct typed members (`chat.send`, `music.queue`, `reward.update`) are separate grants from the same capability reached through `actions.invoke:send_message`. `chat.send` direct and `actions.invoke:send_message` are two routes to one owner method (matches the R5 chat trace).
4. **Rate limit of 60 a minute** applies to the invoke path only. The typed members (`chat.send`) have their own limits, not compared.

## Follow-up read (2026-11-28): actions do not re-check their own key
`OwnerActionService.ExecuteAsync` (lines 139-204) builds a `PipelineExecutionContext` with `TriggeredByUserId` set to the channel owner and calls `action.ExecuteAsync` directly. A Grep for `AuthorizeActionAsync|IActionAuthorizationService` over every `PipelineActions` folder returned 0 matches. Positive control: the same pattern matches 21 other files (controllers, `ActionAuthorizationHandler`, `OwnerActionService`). So no pipeline action checks an IAM key inside its body. The finding stands: for script and overlay calls the only permission check is the owner's `pipelines:write`. For a pipeline run by a command or event, the check is who may save the pipeline (not read here), plus the action's own business rules. A mod-level user who can only run a command is not checked per action either: the command's own role gate is the control (`?` not read). R6 consequence: the capability's key is checked only on REST today. Every other surface needs the check added at the one place a capability runs. That is the strongest argument for option C (one catalogue, one check) in the whole research.

## Not read
`IOwnerActionService` callers, the widget invoke controller, the overlay SDK's `actions.invoke` binding, whether an action marked "critical" is excluded anywhere (the broker comment says no critical capability reaches `run_code`, line 37, but `ActionGate` adds no tier filter: contradiction to resolve).

## Sweep list still to correct
`chat.md`, `discord.md`, `community-stream-viewers.md`, `widgets-overlay-sound.md`, `automation-webhooks-integrations.md` (webhook action `send_webhook`), `identity-access.md` (no actions: fine), `billing.md` (no actions: fine).

---

<!-- merged-from: design/capability-ledger/R7-R9-proposal.md | last change 2026-11-28 -->

# R7 to R9: proposal for Stoney (DRAFT, needs his decisions)

Written 2026-11-28 from the R1 to R6 files. Nothing here is built. Each part ends with the decision that only Stoney can make.

## R7: names and tree

Rule proposed: one id per capability, `domain.noun.verb`, snake_case, lower case. The domain is the product area a streamer sees, not the controller or the namespace.

Evidence that names diverge today (R2 reverse map, `R2-reverse-map.md`):
- 28 of 126 actions sit in a namespace with no REST domain of the same name: Economy (5 actions), Identity (5), Platform (8, the flow-control steps), Tts (6), Sound (2), Stage (1), CustomCode (1).
- 74 of 257 events have a prefix with no REST domain of that name (`economy.*`, `identity.*`, `customcode.*`, `automation.*`, `customevents.*`).
- 8 of 42 built-in commands: `!permit`, `!unpermit`, `!whitelist`, `!unwhitelist`, `!gdpr`, `!mydata`, `!forgetme`, `!voice`.
- REST ids come from controller names (`R2-rest-ledger.md`: 137 controller domains for 996 routes). 137 is too many for a tree a streamer reads. Several controllers belong to one domain (for example `platform_default`, `action_defaults_admin`).

Proposed top-level tree (about 25 domains): chat, command, timer, reward, quote, picklist, giveaway, economy, music, obs, stream, tts, sound, widget, overlay, pipeline, script, webhook, discord, platform_connection, moderation, community, viewer, billing, admin. Flow-control steps (`wait`, `break`, `set_variable`, `run_pipeline`) stay pipeline-only with the reason "flow control, not a capability".

Decision for Stoney: approve the tree, or name the domains to merge or split. The old names then migrate (no legacy aliases, per his 2026-10-28 decision).

## R8: design

Recommendation stays option C: one capability catalogue. An action and an SDK member both come from it. A REST route is a binding of the same capability. Reasons from the research:
- Routes outnumber actions 10 to 1 in most domains (R4: 93 of 113 REST domains have no action).
- Script and overlay reach is limited to actions (R1 SDK).
- The editor offers choices only through generated typings (R1b), so the catalogue must carry typed literal unions for option lists.

Spike proposed (one domain, `timer`, chosen because it has 6 owner methods, 6 REST routes, 0 actions and 0 grants): declare the 6 capabilities once, generate the pipeline actions, the script members and the typings, and show the parity test pass. Stop after the spike and report.

Decision for Stoney: A, B or C. Whether a timer firing is an event.

## R9: parity test, migration, slices

Parity test (one script, runs in CI like the contract guards): for every capability in the catalogue, check the 8 surface cells are `same`, `not possible` with one of the 4 reasons, or `withheld` with a written reason. Fail on `missing` or `?`. Start in report mode (counts only), then switch to fail mode per domain as each domain finishes.

Migration: saved scripts and pipelines use old names. Because there are no legacy aliases, ship a one-time migration that rewrites saved scripts and pipeline steps by a name map generated from the catalogue, with a dry-run count (N of M rewritten) before the real run. Outside callers of old names (API tokens, webhooks, Stream Deck profiles, Automation API users) are the open risk: count them from the token and webhook tables first.

Proposed slices (each vertical, one commit train):
1. S-CAP-1 catalogue model plus the timer spike.
2. S-CAP-2 parity test in report mode.
3. S-CAP-3 generator for pipeline actions and script members from the catalogue.
4. S-CAP-4 typed option unions in the generated typings (fixes editor choices for the 6 provider-less field kinds).
5. S-CAP-5 to S-CAP-n one slice per domain, in the order of the R4 gap size (economy, obs, billing, music, discord, tts).
6. S-CAP-MIG name migration with dry run.
7. S-CAP-EV missing events (timer fired, quote edited and deleted, giveaway closed, and the 17 Helix and 5 EventSub gaps from R3).

Decision for Stoney: approve the slice order, and what to do about outside callers of old names.

---

<!-- merged-from: design/capability-ledger/R9-slice-list.md | last change 2026-11-28 -->

# R9: slice list with decisions taken on defaults

Written 2026-11-28. Basis: your rule that a decision with a recommendation is mine to take and report. Each decision below is reversible until its slice starts. Say "no" to any one and the slices that depend on it stop.

## Decisions taken (my recommendation each, reasons in the cited file)
| # | decision | taken as | reason |
|---|---|---|---|
| D1 | pilot rows | `reward` (R2 pilot) and `obs.switch_scene` (R5) | both traced end to end; the OBS one exposes the key mismatch |
| D2 | tree | the 25-domain tree in `R7-R9-proposal.md` | 137 controller domains is too many to read |
| D3 | design | option C, one catalogue | `R7-R9-proposal.md` R8 |
| D4 | currency | one `economy.currency.adjust`, signed amount, optional `viewer`, always records the actor; `grant_currency` and `deduct_currency` become presets | `R5-trace-currency-adjust.md` |
| D5 | X Live | stays a platform row, state `not possible: vendor does not offer it`, until X ships a live API | `R3-vendor-x-live-index.md`; the row keeps the slot, nothing is removed |
| D6 | outside callers | no new alias. Count tokens, webhooks and Stream Deck profiles first; migrate saved scripts and pipelines with a dry run | your 2026-10-28 no-alias rule |
| D7 | timer firing | is an event (`timer.fired`) | every other schedule-like trigger is one; the default is expose |
| D8 | Discord gateway | separate hosted service in the same process first, split later if load needs | smallest step; open question stays in R8 notes |

## Slices, in order
Security first, because the findings are bugs that exist today, not design.

1. **S-CAP-SEC-1: owner derives `user.*`.** `OwnerActionService` builds `user.id`, `user.role`, `user.bits` from the acting identity and ignores caller values for those keys. Failing test first: a script calls `actions.invoke:play_tts` with `{"user.role":"broadcaster"}` and the owner must see the script's real standing. Cause: `R5-trace-tts-speak.md`. Affects 4 actions (`play_tts`, `song_request`, `ban`, `timeout`).
2. **S-CAP-SEC-2: invoke path checks the action's key.** `actions.invoke:<type>` must also pass the IAM floor of the REST twin key (`R4-action-table.md` twin key column; `R6-join-obs-floors.md`). Failing test first: a Moderator-level script invoking `obs_request`, `grant_currency`, `run_code` is refused where the twin key is higher.
3. **S-CAP-1: catalogue model plus the `timer` spike.**
4. **S-CAP-2: parity test in report mode** (counts only).
5. **S-CAP-3: generator** for pipeline actions and script members from the catalogue.
6. **S-CAP-4: typed option unions** in the generated typings, plus the options route reachable from scripts and overlays (`R1b-pickers-reach.md`).
7. **S-CAP-5..n: one slice per domain** in R4 gap order: economy, obs, billing, music, discord, tts. The `tts` slice adds the missing `tts.speak` REST door.
8. **S-CAP-MIG: name migration** with a dry-run count.
9. **S-CAP-EV: missing events** (`timer.fired`, quote edited and deleted, giveaway closed, 17 Helix and 5 EventSub gaps from R3, 4 VTS events).
10. **S-CAP-VENDOR: vendor coverage slices**, one per vendor, each reading the vendor page for permission bits and quota: YouTube (45 gaps, quota budget per channel), Discord (237 REST gaps, 76 gateway events), Spotify, VTS.

## Why this file and not the execution plan
`SHORTCOMINGS-EXECUTION-PLAN.md` has uncommitted edits from other work in the tree. Committing it by pathspec would sweep those in. These slices go into the plan when that file is clean or its owner commits. Until then this file is the list.

## Not done
Counting outside callers (tokens, webhooks, Stream Deck profiles) from the database tables. That needs a read of the schema and a query against a real database. It is the first step of S-CAP-MIG.

---

<!-- merged-from: design/capability-ledger/domains/automation-content.md | last change 2026-11-28 -->

# Domains: commands, builtins, pipelines, pipeline_*, event_responses, event_store, event_sub, code_scripts, chat_triggers, voice_triggers, custom_data_sources, bundles, templates, channel_* (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (route names read this turn) and a Grep of `ScriptCapabilityBroker.cs`. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

REST route counts (ledger headings): `commands` 8, `builtins` 9, `pipelines` 11, `pipeline_executions` 2, `pipeline_options` 1, `event_responses` 8, `event_store` 6, `event_sub` 4, `code_scripts` 14, `chat_triggers` 4, `voice_triggers` 5, `custom_data_sources` 10, `bundles` 6, `templates` 1, `channel_action_run` 1, `channel_bot` 4, `channel_federation` 3 = 97 routes in 17 domains (sum checked: 8+9+11+2+1+8+6+4+14+4+5+10+6+1+1+4+3 = 97).

## Fact fix: the full fixed script grant list (Grep of `new("x.y"`, 25 hits)
`vars.read`, `vars.write`, `args.get`, `user.get`, `user.lookup`, `chat.send`, `chat.reply`, `music.queue`, `music.nowPlaying`, `economy.read`, `http.fetch`, `storage.get`, `storage.set`, `storage.delete`, `storage.list`, `tts.speak`, `tts.speakSequence`, `widget.emit`, `reward.get`, `reward.update`, `stats.viewer`, `stats.stream`, `template.render`, `schedule.pipeline`, plus the generic `actions.invoke` family counted before (R1: 27 fixed grants; my Grep pattern shows 25, two more may use another form: `?`).
Corrections to earlier drafts: the identity draft said no user read exists in script. `user.get` and `user.lookup` exist (a viewer read, so `users.get_user` is partly reached). The reward draft's script cells (`reward.get`, `reward.update`) match this list. The overlay draft's script cell for storage is right: `storage.*` exists, so the overlay's `get_script_storage_value` reads what scripts write. `schedule.pipeline` is a grant that starts a pipeline: script to pipeline reach exists in that one direction.

## Groups

| group | REST (routes) | Pipe | Script |
|---|---|---|---|
| commands: create, update, delete, get, list, presets, reset, blast radius | `commands` 8 | M | M |
| builtins (built-in commands and replies): list, get, enable, settings, reply set and reset, speak with TTS | `builtins` 9 | M | M |
| pipelines: CRUD, validate, test run, action catalogue, platform default | `pipelines` 11 | M (no action starts or edits a pipeline) | D `schedule.pipeline` (start later only) |
| pipeline runs: list, get, options | 3 | M | M |
| channel action run: run an action by name | `channel_action_run.run` 1 | n/a (this is the invoker) | D `actions.invoke` |
| event responses: list, get, upsert, reset, test, alert queue, overlay, catalog | `event_responses` 8 | M | M |
| event store: journal read, replay, rebuild, import, export | `event_store` 6 | M (operator-like) | M |
| EventSub subscriptions: list, create, delete, reconcile | `event_sub` 4 | M | M |
| code scripts: CRUD, versions, publish, test run, project | `code_scripts` 14 | M | M |
| chat triggers, voice triggers | 4 + 5 | M | M |
| custom data sources: CRUD, test, fetch test, search | 10 | M | D `http.fetch` (generic) |
| bundles (export, import, inspect, uninstall) | 6 | M | M |
| template helpers list | `templates.get_helpers` 1 | n/a | S `template.render` renders (list of helpers M) |
| channel bot: connect, disconnect, status, scopes | `channel_bot` 4 | M | M |
| channel federation | `channel_federation` 3 | M | M |

## Findings
1. **The pipeline editor is itself a capability set with no pipeline or script entry.** Create, update, delete, validate, run and list of pipelines (11 routes) and of commands, event responses, chat triggers, voice triggers, timers (earlier draft) and code scripts have no action. A script cannot create a command, a pipeline cannot enable a built-in, and nothing can run another pipeline now (only `schedule.pipeline` later). This is the plan's "every surface exposes every feature" at its widest gap. High. Default is expose under the IAM key.
2. **`actions.invoke` is the only generic bridge** from script to the 126 actions, and the Stream Deck/automation `invoke` has the prefix allowlist. Script `actions.invoke` has no allowlist: read 2026-11-28 (`R6-script-reach-correction.md`). The earlier "25 hits plus two" note on the grant list is resolved: 24 hits plus `tts.voice.get|set|list` (a pattern miss) = 27.
3. **Two test paths with different shapes**: `pipelines.test_run_pipeline`, `code_scripts.test_run`, `event_responses.test_event_response`, `custom_data_sources.test` and `test_fetch`, `widget_test_event.fire`: five "test run" routes, one idea (a dry run with sample data). One capability `*.test` with one result shape is the cleaner row. R7 question. Medium.
4. **Blast-radius reads recur** (`delete blast radius` in commands, bundles, code_scripts, custom_data_sources, pipelines): a get that previews a delete. A shared pattern: one capability family `*.delete.preview`. Rule of Three met. R7 item. Low.
5. **`event_store` import, replay, rebuild** are operator-grade. Candidate for the operator class from the platform draft; the keys of these 6 rows were not read (`?`).
6. **`event_sub.*` routes manage Twitch subscriptions** by hand: create, delete, reconcile. Per R3 the vendor surface (EventSub) is covered by the event ledger, not this one. Whether a user should create raw subscriptions: `?`, probably `not possible: wrong direction` for user surfaces, since the platform owns subscriptions. Needs a decision before closing.
7. **`code_scripts` has versions and publish** (14 routes), the richest lifecycle of any user object. The editor offers no dropdown values (R1b finding), so the argument and autocomplete directive hits this domain hardest. High for the arguments goal.

## Not read
Owner services (`ICommandService`, pipeline engine, script service), the argument names of the actions in this group, events (command created, pipeline failed, script published, event response fired), the keys on each row (not extracted per row in this turn), chat built-ins that manage commands (`!addcom`?), Stream Deck reach for `channel_action_run`.

---

<!-- merged-from: design/capability-ledger/domains/automation-webhooks-integrations.md | last change 2026-11-28 -->

# Domains: automation_data, automation_pairing, automation_tokens, webhooks, inbound_webhook, integrations, integration_oauth (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (`automation_data` 19 routes, `automation_pairing` 3, `automation_tokens` 5, `webhooks` 19, `inbound_webhook` 1, `integrations` 6, `integration_oauth` 4 = 57 routes) and one Grep this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline: Grep of `ActionType =>` for `webhook|http|api|integration|automation|spotify|youtube` found 1 action, `send_webhook` (`Webhooks/PipelineActions/SendWebhookAction.cs:35`). Script: no direct member; `send_webhook` is reachable through `actions.invoke:send_webhook` (`R6-script-reach-correction.md`, read 2026-11-28). It sends to a configured endpoint, so a script holding that grant can trigger any of the channel's outbound endpoints.

## Rule check (plan lines 196-203)
`withheld` is not allowed on a user surface. Below, token create and rotate, webhook secret rotation and the Spotify credential routes are credentials: they become `not possible`, reason 3 (would send a secret to untrusted code), for script and pipeline only. Every other "withheld" in this file is expose under the IAM key.

## automation_data (19 routes): the token API, a second front door
Routes with IAM `(none)` because they use an automation token scope (see `R6-permission-settlement.md`, not re-read): send chat, list commands, event history, info, `invoke`, 3 music reads (devices, now playing, playlists), 6 OBS reads, list pipelines, refresh, plus 3 anonymous pairing routes (`redeem_pairing`, `init_device_pairing`, `poll_device_pairing`).
Findings:
1. **It is a hand-picked subset of the full API**: 1 chat write, 1 generic `invoke`, 9 reads, 2 list routes. The plan wants the full API reachable by tokens. Everything else (about 940 of 996 routes) is M here. The reach comes only through `invoke` (action keys on the Stream Deck allowlist `music_`, `obs_`), so a token cannot call `song_skip` or any non-allowlisted action. High.
2. **The OBS and music reads exist here and as REST**, so the same getter has two routes and two result shapes (not compared: `?`). Medium: one owner method, two adapters. Matches R5 `chat.send`.
3. **Permission model differs on purpose**: token scope, not IAM key. R6 join table must map each scope to the REST key (join table not yet built).

## automation_pairing and automation_tokens (8 routes)
Pairing: mint code, approve device, approve page (anonymous). Tokens: create, list, revoke, rotate, event catalog (`automation:tokens:read|write`). Findings:
1. Token management is REST only; a pipeline or script minting tokens is a secret and privilege path. Proposed `withheld`, reason "creates a credential". Needs R6 sign-off.
2. `get_event_catalog` lists the events a token may subscribe to: a read that a pipeline or script editor could use for dropdowns. Autocomplete source. Not read.

## webhooks (19 routes) and inbound_webhook (1)
Inbound (7 routes, `webhooks:inbound:*`): create, list, get, update, delete, rotate token, delete blast radius. `inbound_webhook.receive` is anonymous plumbing (a vendor or user posts a payload).
Outbound (12 routes, `webhooks:outbound:*`): create, list, get, update, delete, event catalogue, blast radius, delivery list, retry delivery, re-enable, rotate secret, test.
Findings:
1. **Pipeline has one outbound action, `send_webhook`. Read 2026-11-28 (`Infrastructure/Webhooks/PipelineActions/SendWebhookAction.cs:29-95`): it does not take a URL.** It takes an `endpoint` id of a configured outbound endpoint and calls `IOutboundWebhookDispatcher.EnqueueForEndpointAsync`. The endpoint renders its own body, signs it (Standard Webhooks) and uses the SSRF-hardened egress client (class comment, lines 22-27). So the earlier worry (raw URL bypasses log and allowlist) is closed: no bypass. It sends `ctx.Variables` and an `event_type` (default `pipeline.send_webhook`). Gap that remains: it can only send, never create or edit the endpoint (19 routes, 0 actions). R5 open point closed.
   Useful for the arguments goal: the action declares typed fields, `PipelineActionFieldKind.WebhookEndpoint` and `WebhookEventType` (lines 42-57). A field kind that the editor can turn into a dropdown already exists for this action. The extractor read attributes only, so the count of actions that use such field kinds is not known (`?`); it is the next R1b check.
2. **Webhook management has no pipeline or script path** (19 routes, 0 actions). Setup is a human task; proposed class "setup", reads open, writes under IAM key. Secret rotate routes: `withheld` (a secret). Needs R6.
3. **Events:** outbound webhooks are one delivery surface for events. How many of the 257 events reach outbound webhooks: `get_outbound_event_catalogue` knows; not read here. Central to the plan's event ledger (R4 events side).

## integrations (6 routes) and integration_oauth (4)
List, disconnect, blast radius, Spotify credentials get, set, clear; OAuth status, connect, disconnect, callback (anonymous). Keys `integration:read|write`.
Findings:
1. **Only Spotify credentials have named routes.** Whether YouTube, Discord and others use `integration_oauth.connect` with a provider argument: `?`. Gap if Spotify is special-cased.
2. **BYOK-like credential routes** (`set_spotify_credentials`): secret handling. Proposed `withheld` for script and pipeline.
3. **Reads worth exposing**: `integrations.list` and `integration_oauth.get_status` (is Spotify connected). A pipeline condition "if music is connected" needs it. Medium.

## Not read
Owner services, `invoke` internals and which actions it accepts, DTO shapes, `send_webhook` arguments, events for token created, webhook failed, integration disconnected, chat built-ins, option sources.

---

<!-- merged-from: design/capability-ledger/domains/billing.md | last change 2026-11-28 -->

# Domain: billing (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## billing` lines 220-237 and `## billing_webhook` line 239) and Grep reads this turn. Status: DRAFT. States: S same, D differs, M missing, ? not checked, W withheld (proposal, needs R6 sign-off).

Owner services found (Grep `interface IBilling*|ISubscription*|IEntitlement*` in `Application`): `ISubscriptionService`, `IBillingTierService`, `IBillingTierAdminService`, `IEntitlementGrantService` (all in `Application/Contracts/Billing/`). Method lists not read.

REST: 14 routes in `billing` plus 1 webhook receiver (`billing_webhook.receive`, anonymous, Stripe). Admin side: `admin_billing` has 17 routes (separate draft). Pipeline: 0 actions (Grep `ActionType => "billing|plan|subscription|premium|checkout|invoice"`, 0 hits; no positive control for this exact pattern, but the music and obs greps used the same form and matched). Script: 0 grants. Automation: 0 routes. Deck: no prefix. Events: not read (`?`).

## Rule check (plan lines 196-203)
The plan forbids `withheld` on a user surface. Every `W` below must become **expose under `billing:manage`** (default expose, risk handled by permission, owner rule 2026-10-13), except routes that would hand a secret to untrusted code (invite codes, reason 3). The earlier question to Stoney ("should money-moving writes be withheld?") is therefore answered by the plan unless Stoney changes it: no.

## Rows

| id | kind | REST (key) | Pipe | Auto | Script | Proposal |
|---|---|---|---|---|---|---|
| billing.entitlement.get | get | S `GET billing/entitlement` (billing:read) | M | M | M | expose read-only everywhere: gating a pipeline by plan is a real use |
| billing.limits.get | get | S `GET billing/limits` (billing:read) | M | M | M | expose read-only |
| billing.usage.get | get | S `GET billing/usage` (billing:read) | M | M | M | expose read-only |
| billing.tiers.get | get | S `GET billing/tiers` (billing:read) | M | M | M | expose read-only |
| billing.subscription.get | get | S `GET billing/subscription` (billing:read) | M | M | M | expose read-only |
| billing.invoices.get | get | S `GET billing/invoices` (billing:read) | M | M | M | W: money records, REST only |
| billing.founders_badge.get | get | S `GET billing/founders-badge` (billing:read) | M | M | M | expose read-only |
| billing.invite.validate | do (read-only) | S `POST billing/invite/validate` (billing:read) | M | M | M | W: invite codes are secrets |
| billing.invite.redeem | do | S `POST billing/invite/redeem` (billing:manage) | M | M | M | W |
| billing.checkout | do | S `POST billing/checkout` (billing:manage) | M | M | M | W |
| billing.change_tier | do | S `POST billing/change-tier` (billing:manage) | M | M | M | W |
| billing.cancel / resume | do | S 2 routes (billing:manage) | M | M | M | W |
| billing.portal | do | S `POST billing/portal` (billing:manage) | M | M | M | W |
| billing.webhook.receive | do | S `POST billing/webhooks/stripe` (anonymous, signed by vendor) | n/a | n/a | n/a | plumbing: vendor callback, not a user capability |

## Findings
1. **No non-REST surface reaches billing at all**: 14 of 14 routes have M on pipeline, script and automation. For the 6 plain reads (entitlement, limits, usage, tiers, subscription, founders badge) the plan's "every feature on every surface" says add them. Severity: medium (a pipeline cannot branch on "is this channel on plan X" or "limit left").
2. **Money-moving writes** (checkout, change tier, cancel, resume, portal, invite redeem): proposed `withheld`, reason "spends or changes the owner's money; a script or pipeline run must not do it unattended". This is a proposal, not a decision. The standing rule says IAM role, not a special gate (2026-10-13), so the alternative is key `billing:manage` on every surface. Question for Stoney in R6.
3. **`validate_invite` is a POST that only reads** but uses the read key. A `get` by kind. Low.
4. **`saas` mode is restricted** (project rule): any surface that exposes these routes must keep the restriction marker. Not checked per route here.
5. Permission vocabulary is clean inside this domain: 2 keys (`billing:read`, `billing:manage`), each with an `rbac:` twin.

## Not read
Service method lists, DTO shapes, which events exist (subscription changed, limit reached), admin side (`admin_billing`, 17 routes), whether limit-reached is surfaced to a pipeline today, chat built-ins.

---

<!-- merged-from: design/capability-ledger/domains/chat.md | last change 2026-11-28 -->

# Domain: chat (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## chat` 340-355, `chat_filters`, `chat_identity`, `chat_polls`, `chat_triggers`), `R5-trace-chat-send.md` and Grep reads this turn. Status: DRAFT. States: S same, D differs, M missing, ? not checked.

REST: `chat` 12 routes, `chat_filters` 6, `chat_identity` 2, `chat_polls` 4, `chat_triggers` 4 (4 listed in the ledger) = 28 routes. Pipeline actions in `Chat/PipelineActions/`: `send_message`, `send_reply`, `send_whisper`, `announce` (4), plus `delete_message` (in `Moderation/PipelineActions/`). Script grants: `chat.send`, `chat.reply` (both tier `tos`, side effect; `ScriptCapabilityBroker.cs:46-47`). Automation REST: `POST automation/v1/chat` (send, reply, whisper) from R5. Deck: no prefix for these.

## Rows

| id | kind | REST (key) | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| chat.send | do | S `POST chat/messages` (chat:send) | D `send_message` | D `POST automation/v1/chat` | D `chat.send` | M |
| chat.reply | do | D (`ReplyToMessageId` on send) | D `send_reply` | D (same route) | D `chat.reply` | M |
| chat.whisper | do | M | S `send_whisper` | D (same route) | M | M |
| chat.announce | do | S `POST chat/announce` (chat:announce) | S `announce` | M | M | M |
| chat.message.delete | do | S `DELETE chat/messages/{id}` (moderation:delete_message) | S `delete_message` | M | M | M |
| chat.messages.list | get | S `GET chat/messages` (chat:read) | M | M | M | M |
| chat.messages.search | get | S `GET chat/search` | M | M | M | M |
| chat.message.thread | get | S `GET .../thread` | M | M | M | M |
| chat.user_messages.list | get | S `GET chat/users/{id}/messages` | M | M | M | M |
| chat.emotes.list | get | S `GET chat/emotes` | M | M | M | M |
| chat.safety_status.get | get | S `GET chat/safety-status` (moderation:read) | M | M | M | M |
| chat.settings.get | get | S `GET chat/settings` (moderation:chat:settings:read) | M | M | M | M |
| chat.settings.set | do | D `PATCH` and `PUT` (two routes, one key `...settings:write`) | M | M | M | M |
| chat.identity.get / set_color | get / do | S 2 routes (both key `chat:read`) | M | M | M | M |
| chat.poll.list / get / open / close | get / do | S 4 routes (chatpolls:read, write) | M | M | M | M |
| chat.filter.list / get / create / update / delete / test | get / do | S 6 routes (moderation:filter:read, write) | M | M | M | M |
| chat.trigger.list / create / (get, update, delete not read) | get / do | S routes (chattriggers:read, write) | M | M | M | M |

## Findings
1. **`chat.send` is four implementations** (R5): 9 of 10 points differ. Option C needs one owner method and thin adapters. Highest-value row of this domain.
2. **`chat.settings.set` has two REST routes**, `PATCH` and `PUT`, one key. Same capability twice. R7: pick one id (partial update), keep the other as an HTTP detail only if the contract guard allows.
3. **`chat.identity.set_color` is a write under the read key** `chat:read` (`chat_identity.set_color`). Key too weak for the verb. R6 item.
4. **Reads are REST only.** 9 chat reads (messages, search, thread, user messages, emotes, safety status, settings, identity) have M on pipeline, script and automation. A script that wants "the last 10 messages of this user" cannot get it. High for the plan's goal.
5. **Settings, polls, filters and triggers have no pipeline action**: a pipeline cannot open a chat poll, turn on slow mode or add a filter. Severity: high for "every feature on every surface". (Whether a `poll` or `slow` action exists under another name: Grep for `poll|prediction|slow_mode|emote_only|followers_only` in `ActionType` returned only `delete_message`, so not found.)
6. **Whisper**: pipeline and automation only; no REST. Script reaches it through `actions.invoke:send_whisper` (no direct member; `R6-script-reach-correction.md`). Low.

**Script column rule (applied 2026-11-28):** wherever this file shows a pipeline action (`send_message`, `send_reply`, `send_whisper`, `announce`, `delete_message`), read the script cell as `S via actions.invoke:<type>`, in addition to the direct `chat.send` and `chat.reply` members. Chat reads (finding 4) have no action, so their script cell stays `M`.
7. **Permission keys are spread over 4 prefixes** for one area: `chat:*`, `moderation:*` (delete, settings, safety, filter), `chatpolls:*`, `chattriggers:*`. R7 tree decision: which of these live under `chat.`.

## Not read
Owner service method lists (`IChatProvider`, `IChatSettingsService`?, filter and poll services), the remaining chat_triggers rows (lines 390-392), events (message received, deleted, poll opened or closed) and their delivery to script, overlay and webhook, chat built-ins, option sources for filter types and emote lists.

---

<!-- merged-from: design/capability-ledger/domains/community-stream-viewers.md | last change 2026-11-28 -->

# Domains: community, stream, live_ops, guest_star, game_sessions, viewer_*, supporters, clips, engagement, pronouns and 4 small ones (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` and Grep reads this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

REST route counts (ledger headings): `community` 14, `stream` 8, `stream_playlist` 1, `supporters` 4, `clips` 2, `engagement` 3, `guest_star` 12, `live_ops` 22, `game_sessions` 5, `viewer_data` 3, `viewer_profile` 1, `viewer_self` 5, `raid_assessments` 1, `poll_prediction_history` 1, `pronouns` 3 = 85 routes in 15 domains (sum checked: 14+8+1+4+2+3+12+22+5+3+1+5+1+1+3 = 85).

Pipeline actions found (Grep of `ActionType =>` in `Stream/` plus a name-pattern Grep over `src`): `set_stream_info`, `shoutout`, `start_raid`, `wait_until_raid_fires` (stream); `start_live_game`, `cancel_live_game` (games); `play_game` (economy); `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data` (viewer data). 10 actions. Script grants for these domains: none known (`?`).

## Groups

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| stream info, title, game, tags: update | `update_stream_info`, `update_title`, `update_game`, `update_tags` (channel:title:write, game:write, tags:write) | D `set_stream_info` (one action for 4 routes; field coverage not read) | M |
| stream reads: info, status, search categories, search channels | 4 (stream:read) | M | M |
| raids: start, cancel, scoring rules get and update; raid assessments | `start_raid`, `cancel_raid`, 2 rules, `list_assessments` (live-ops:raids:*, moderation:queue:read) | D `start_raid`, `wait_until_raid_fires`; cancel M | M |
| polls and predictions: create, end, list, history | 7 (live-ops:polls:*, predictions:*) | M | M |
| ads: start commercial, schedule get, snooze | 3 (live-ops:ads:*) | M | M |
| clips and markers: create clip, create marker, get clips, upload to YouTube | 4 (live-ops:clips:write, marker:create) | M | M |
| schedule: get, iCalendar, subscribe, segment create, update, delete, settings | 7 (live-ops:schedule:*, one anonymous) | M | M |
| community: members, bans, search, stats, profile, detail, person emotes, platform lookup | 9 reads (community:read) | M | M |
| community acts: ban, unban, trust level, add VIP, remove VIP | 5 (moderation:ban, unban, vip; community:trust:write) | M (ban is in `moderation`: `ban` action) | M |
| my standing, pronouns me, viewer self (5) | 7 routes, key (none) | M | M |
| pronouns catalog get, put me | 2 | M | M |
| viewer data (per-viewer key and value): list, set, delete | 3 (viewerdata:read, write) | S `set_viewer_data`, `adjust_viewer_data`, `clear_viewer_data`; list M | M |
| viewer profile | 1 (chat:viewer:read) | M | M |
| guest star: session, invites, slots, settings | 12 (guest-star:*) | M | M |
| game sessions (live games): list, start, active, catalog, cancel | 5 (games:session:*) | S `start_live_game`, `cancel_live_game`; list, active, catalog M | M |
| supporters: connections, events | 4 (supporters:*) | M | M |
| engagement config | 3 (engagement:read, write) | M | M |
| stream playlist | 1, anonymous plumbing | n/a | n/a |

## Findings
1. **Polls, predictions, ads, clips, markers and schedule: 21 `live_ops` routes with no pipeline action and no script grant.** These are the most natural "react to an event" actions on a stream ("on a raid, create a clip and a marker"; "every hour, start a poll"). High. The vendor (Twitch) methods exist, so per the project rule they must be exposed everywhere, not removed.
2. **`start_raid` exists but `cancel_raid` does not**, and `wait_until_raid_fires` has no REST counterpart (a pipeline-only helper). Medium.
3. **`set_stream_info` is one action for four routes** (title, game, tags, info). Same capability family, differing grain: REST has four, pipeline one. R7 decides one id per field or one with optional fields. The REST keys are separate (`channel:title:write`, `game:write`, `tags:write`) while the action's permission check was not read (`?`).
4. **Viewer data is the best-covered area**: 3 of 3 writes have pipeline actions, but the list read has none. A pipeline can set and adjust a per-viewer value but cannot read it back except through template variables (not read: `?`). Medium.
5. **Community acts duplicate moderation**: `community.ban_user`, `unban_user`, `add_vip`, `remove_vip` use `moderation:*` keys and look like second routes to the moderation owner. `moderation.ban_user` and `community.ban_user` for one capability: R2 reverse walk to confirm one owner method. High for the "one id" rule.
6. **VIP add and remove: only REST.** No pipeline action found by name (the pattern included `vip`). Twitch Helix has the methods. Gap to add.
7. **`live_ops.subscribe_schedule_icalendar` is anonymous** by design (calendar feed). Plumbing. The `get_schedule_icalendar` read is keyed.
8. **`clips.get_clips` and `clips.upload_to_you_tube` share the write key `live-ops:clips:write`**: a read under a write key. Low.
9. **Key families:** `live-ops:*` (about 14 keys), `guest-star:*`, `games:session:*`, `community:*`, `viewerdata:*`, `supporters:*`, `engagement:*`. Clear per area; the join to script grants and automation scopes is the R6 table (not built).
10. **Self routes** (`viewer_self` 5, `community.get_my_standing`, `pronouns.get_me`) have no key: viewer's own data. Need written reasons as a class "own data".

## Script column rule (applied 2026-11-28)
The 10 actions in this group are reachable from a script through `actions.invoke:<type>` (`R6-script-reach-correction.md`). Read every `S` or `D` in the Pipe column as `S via actions.invoke` in the Script column. The "no script grant" in finding 1 is true as written: those 21 routes have no action, so no script path.

## Not read
Owner services, `set_stream_info` arguments, `start_raid` arguments, events (raid, poll ended, prediction resolved, clip created, ad started, guest joined; many are Twitch EventSub and belong to the event ledger), chat built-ins (`!title`, `!game`, `!so`), `supporters` vendor (which service), YouTube clip upload through script, option sources (category search could feed a game dropdown through `stream.search_categories`: autocomplete gap `?`).

---

<!-- merged-from: design/capability-ledger/domains/discord.md | last change 2026-11-28 -->

# Domain: discord (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## discord` 31 routes, `discord_interactions` 1, `discord_oauth` 2), `R3-vendor-youtube-discord-confirm.md` and Grep reads this turn. Status: DRAFT, grouped rows. States: S same, D differs, M missing, ? not checked.

Owner: `IDiscordBotGateway` (`Application/Contracts/Discord/IDiscordBotGateway.cs`), 14 methods (Grep, lines 28-161): `PostMessageAsync`, `OpenDmChannelAsync`, `PostButtonMessageAsync`, `AddMemberRoleAsync`, `RemoveMemberRoleAsync`, `GetGuildAsync`, `GetGuildRolesAsync`, `SearchGuildMembersAsync`, `GetGuildMemberAsync`, `GetGuildChannelsAsync`, `ValidateRoleAssignableAsync`, `GetAssignableGuildRolesAsync`, `GetPostableGuildChannelsAsync`, `CreateChannelInviteAsync`. The config and connection routes use other services (not read).

Counts: REST 31 + 1 interactions callback (anonymous) + 2 OAuth routes (anonymous). Pipeline: 1 action, `send_discord_notification` (Grep of `ActionType =>` in `Infrastructure/Discord`, 1 hit). Script: 0 discord grants (not grepped by name in this turn: `?`, the earlier broker reads listed none). Automation, Deck: `?`/M by rule.

## Rows (grouped)

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| post message / button message / DM | none as a REST route (gateway only) | D `send_discord_notification` (message only) | M |
| connection: list, get, disconnect, blast radius, guild, channels, postable channels | 7 routes (discord:connection:read, write) | M | M |
| consent and enable: approve / revoke server consent, set streamer enabled | 3 routes (discord:connection:write) | M | M |
| config (notification rules): create, update, delete, list, preview, triggers | 6 routes (discord:config:read, write) | M | M |
| live role: create, update, delete, get | 4 routes (discord:config:write, read) | M | M |
| roles: list, assignable list, create, update, delete | 5 routes (discord:role:read, write) | M | M |
| member role add / remove | gateway only; REST via `opt_in`, `opt_out` (discord:optin:write) | M | M |
| opt-in button post | `post_opt_in_button` (discord:role:write) | M | M |
| dispatch log, refresh presence | `get_dispatch_log` (discord:dispatch:read), `refresh_presence` (key `discord:connection:read` on a write-like verb) | M | M |
| interactions callback, OAuth start and callback | anonymous plumbing | n/a | n/a |

## Findings
1. **The gateway has 14 methods and the pipeline uses at most 1** (`send_discord_notification`). Role add and remove, member search, channel invite, DM and button post are not actions. High for "react to a Twitch event by giving a Discord role".
2. **REST config and role routes are management of the integration, not Discord actions.** The two vocabularies are unlike: REST manages bot setup; the gateway does vendor calls. R7 needs `discord.*` for vendor calls and a separate `discord.setup.*`. Medium.
3. **Vendor gap (R3b):** 12 resource areas and 4 channel areas of the Discord API have 0 hits in code. Whether a bot can do each is `?`. Per project rule, each gets added or recorded with a reason.
4. **`refresh_presence` is a `do` under a read key**; `disconnect` and `approve_server_consent` are `connection:write`. Low.
5. **Two key families:** `discord:connection|config|role|dispatch|optin`. Clear and consistent inside the domain.
6. **Events:** not read (member joined, role changed, opt-in done). `?`.

## Script column rule (applied 2026-11-28)
`send_discord_notification` is reachable from a script through `actions.invoke:send_discord_notification` (`R6-script-reach-correction.md`). The other 30 routes have no action, so their script cell stays `M`. Question to settle in R6: does the action re-check the Discord key? Not read.

## Not read
Config, connection and role service method lists, event classes, what `send_discord_notification` takes (channel, embed, mention), option sources (guild, channel and role pickers could be dropdowns from the REST reads: the autocomplete gap, `?` per field), script grants for Discord, chat built-ins, the per-endpoint vendor diff.

---

<!-- merged-from: design/capability-ledger/domains/economy.md | last change 2026-11-28 -->

# Domain: economy (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` and source reads this turn. Status: DRAFT, row format of `reward.md`. States: S same, D differs, M missing, ? not checked. `?` is never `same`.

REST domains in this area (5 controllers, 49 routes: 12 + 9 + 8 + 8 + 12): `currency` (12), `catalog` (9), `economy_leaderboards` (8), `games` (8), `savings_jars` (12).

Owner services (6, `Application/Economy/Services/`): `ICurrencyAccountService`, `ICurrencyConfigService`, `ICurrencyEarningService`, `ICatalogService`, `IEconomyLeaderboardService`, `ISavingsJarService`. Games have `IGameService` (used by `PlayGameAction`; interface file not read here).

## The one primitive
`ICurrencyAccountService.PostLedgerEntryAsync` is the single atomic write for every balance change (doc comment `ICurrencyAccountService.cs:19`). Callers found (Grep): `AdminAdjustAsync`, `TransferAsync` path, catalog purchase and refund, games (5 sites), savings jars (2), earning rules, giveaways (2), media share (2), music refund, and the pipeline actions `grant_currency` and `deduct_currency`. Point 1 of R5 holds: there is no second implementation of a balance change.

## Rows (currency, the core)

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| currency.account.get | get | `GetBalanceAsync` / `GetOrCreateAccountAsync` | `economy:account:read` (own: none) | S `GET economy/accounts/{viewerUserId}`, `GET economy/accounts/me` | M | D `check_balance` (balance only) | D `economy.read` (balance only) | ? | M | ? |
| currency.account.list | get | `ListAccountsAsync` | `economy:accounts:read` | S `GET economy/accounts` | M | M | M | ? | M | ? |
| currency.ledger.list | get | `GetLedgerAsync` | `economy:ledger:read` | S `GET .../ledger` | M | M | M | ? | M | ? |
| currency.adjust | do | `AdminAdjustAsync` | `economy:account:adjust` | S `POST .../adjust` | M | D `grant_currency`, `deduct_currency` (trigger user only) | M | ? | M | ? |
| currency.transfer | do | `TransferAsync` | `economy:transfer:write` | S `POST economy/transfer` | M | M | M | ? | M | ? |
| currency.freeze | do | `SetFrozenAsync` | `economy:account:freeze` | S `POST .../freeze` | M | M | M | ? | M | ? |
| currency.config.get / upsert | get / do | `ICurrencyConfigService` | `economy:config:read` / `:write` | S | M | M | M | ? | M | ? |
| currency.earning_rule.list / upsert / delete | get / do / do | `ICurrencyEarningService` (rules) | `economy:earning-rules:*` | S | M | M | M | ? | M | ? |

Other REST domains and their cells (REST all `S`; all other surfaces `M` unless a row says otherwise):
- `catalog`: 9 routes (create, list, get, update, delete, blast-radius, purchase, list purchases, refund). Pipe: M. Script: M.
- `economy_leaderboards`: 8 routes. Pipe: M. Script: M.
- `games`: 8 routes. Pipe: D `play_game` (play only; list via the action's own call to `ListGamesAsync`). Config, consent, history, reset: M.
- `savings_jars`: 12 routes. Pipe: D `jar_contribute` (contribute only). The other 11: M.

Counts: 5 pipeline actions (`check_balance`, `grant_currency`, `deduct_currency`, `jar_contribute`, `play_game`) touch at most 5 of the 49 routes, so at least 44 routes have no action. Scripts add the balance read. The script has 1 economy grant (`economy.read`, tier `low`, `ScriptCapabilityBroker.cs:50`).

## Differences (R5 first pass)
1. **`grant_currency` and `deduct_currency` act only on the triggering viewer** (`GrantCurrencyAction.cs:53`, `DeductCurrencyAction.cs:54`): the viewer is read from `ctx.TriggeredByUserId`, and the action has fields `amount` and `reason` only (`GrantCurrencyAction.cs:33-46`). REST `adjust` takes any viewer. A pipeline cannot give currency to a chosen viewer, for example the winner of a poll or the user named in `!give @name`. Severity: high for "one action, same on every surface".
2. **Ledger entry type and actor differ.** The pipeline posts `EarnPipeline` or `SpendPipeline` with `SourceType=Pipeline`, `ActorUserId: null`, `IdempotencyKey: null` (`GrantCurrencyAction.cs:60-73`). `AdminAdjustAsync` goes through the same primitive but with an actor (`CurrencyAccountService.cs:310-315`, arguments not read). A re-run of a pipeline step posts twice: no idempotency key. Severity: medium. Needs a read of how the engine retries a step.
3. **Script reads only the balance.** `economy.read` is one of 27 fixed grants. Ledger, list, adjust, transfer and the rest are out of reach. Severity: high.
4. **Events exist, and 11 are domain events**: `CurrencyCredited`, `CurrencyDebited`, `CurrencyEarned`, `CatalogItemPurchased`, `CatalogPurchaseRefunded`, `GamePlayed`, `JarContributed`, `JarWithdrawn`, `JarGoalReached`, `SavingsJarInviteSent`, `SavingsJarMembershipChanged` (`Domain/Economy/Events/EconomyEvents.cs`), plus 3 live-game events (`LiveGameEvents.cs`). Which of them reach webhooks, the hub, script and overlay: `?` (not traced here). A missing event: none for catalog item create, update or delete, earning-rule changes or a config change (no class found by name). Severity: low to medium.
5. **Statistics shown above count `get` and `do` per REST route.** The grain is one row per owner method. `currency.adjust` has two pipeline actions for one method with different signs. That is a duplicate-by-direction question for R7 (one `currency.adjust` with a signed amount, or two names).
6. **`check_balance` returns the balance of the triggering user only** (read in `CheckBalanceAction.cs:56`, arguments not read here). Script `economy.read` accepts a viewer argument (`ScriptHostBridge.cs:457-461`). Two surfaces, one method, different inputs. Severity: medium.

## Not read in this draft
Chat built-ins for balance, give, gamble and shop (Grep for the key names found 0 matches in `Commands/Builtins`, so the names differ: `?`). Stream Deck: allowlist has no economy prefix, so `M` is by rule (`StreamDeckActions.cs:28`) and no action has an `economy_` prefix. `IGameService` and the games routes' input records. Which of the 11 events reach which delivery surface. Option sources for `reason`, `amount` limits and `game` pick-lists.

## Questions for Stoney
1. Should `grant_currency` and `deduct_currency` take a target viewer (default: the triggering viewer)? This is a change of an existing action. The default keeps old pipelines working.
2. One `currency.adjust` with a signed amount, or keep two names?

---

<!-- merged-from: design/capability-ledger/domains/giveaway.md | last change 2026-11-28 -->

# Domain: giveaway (R2, R4 draft)

Built 2026-11-28 from the R1 dump and the two owner interfaces. Status: DRAFT. `?` is never `same`.

Owners: `IGiveawayService` (13 methods) and `IGiveawayCodePoolService` (7 methods), both under `Application/Giveaways/Services/`. REST: 19 routes under `giveaways`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| giveaway.create | do | CreateAsync | giveaways:write | S `POST giveaways` | M | M | M | M | M | ? |
| giveaway.update | do | UpdateAsync | giveaways:write | S `PUT giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.delete | do | DeleteAsync | giveaways:write | S `DELETE giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.list | get | ListAsync | giveaways:read | S `GET giveaways` | M | M | M | M | M | ? |
| giveaway.get | get | GetAsync | giveaways:read | S `GET giveaways/{id}` | M | M | M | M | M | ? |
| giveaway.open | do | OpenAsync | giveaways:write | S `POST giveaways/{id}/open` | M | S `open_giveaway` | S `actions.invoke:open_giveaway` | M | M | ? |
| giveaway.close | do | CloseAsync | giveaways:write | S `POST giveaways/{id}/close` | M | M | M | M | M | ? |
| giveaway.enter | do | EnterAsync | none on REST | M | M | S `enter_giveaway` | S `actions.invoke:enter_giveaway` | M | M | ? |
| giveaway.entries | get | GetEntriesAsync | giveaways:read | S `GET giveaways/{id}/entries` | M | M | M | M | M | ? |
| giveaway.draw | do | DrawAsync | giveaways:write | S `POST giveaways/{id}/draw` | M | S `draw_giveaway` | S `actions.invoke:draw_giveaway` | M | M | ? |
| giveaway.redraw | do | RedrawAsync | giveaways:write | S `POST giveaways/{id}/winners/{winnerId}/redraw` | M | M | M | M | M | ? |
| giveaway.winners | get | GetWinnersAsync | giveaways:read | S `GET giveaways/{id}/winners` | M | M | M | M | M | ? |
| giveaway.delete_blast_radius | get | GetDeleteBlastRadiusAsync | giveaways:read | S `GET giveaways/{id}/blast-radius` | M | M | M | M | M | ? |
| giveaway.code_pool.create | do | CreatePoolAsync | giveaways:codes:write | S `POST giveaways/code-pools` | M | M | M | M | M | ? |
| giveaway.code_pool.add_codes | do | AddCodesAsync | giveaways:codes:write | S `POST .../code-pools/{poolId}/codes` | M | M | M | M | M | ? |
| giveaway.code_pool.list | get | ListPoolsAsync | giveaways:codes:write | S `GET giveaways/code-pools` | M | M | M | M | M | ? |
| giveaway.code_pool.get | get | GetPoolAsync | giveaways:codes:write | S `GET .../code-pools/{poolId}` | M | M | M | M | M | ? |
| giveaway.code_pool.delete | do | DeletePoolAsync | giveaways:codes:write | S `DELETE .../code-pools/{poolId}` | M | M | M | M | M | ? |
| giveaway.code_pool.delete_blast_radius | get | GetDeleteBlastRadiusAsync | giveaways:codes:write | S `GET .../code-pools/{poolId}/blast-radius` | M | M | M | M | M | ? |
| giveaway.winner.reveal_code | get | RevealAssignedCodeAsync | giveaways:codes:write | S `GET .../winners/{winnerId}/code` | M | M | M | M | M | ? |

Counts: 20 rows from 20 owner methods. REST routes: 19 listed in the R1 dump, all matched to a row; `giveaway.enter` has none. Pipe same: 3 of 20. Script same: 3 of 20.

Notes:
- Chat: 0 built-in commands matched `giveaway` in `builtin-commands.json`, so viewers cannot enter by a built-in command. They enter through the `enter_giveaway` action, which a user wires to a trigger. Control: the filter returned the 3 actions from `actions.json` in the same run.
- Auto and Deck: M. Grep tool, 0 hits for `giveaway|picklist|pick_from_list` in `AutomationApi/`. Control: `music_|obs_` hits at `AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`. Deck reach is that allowlist (`music_`, `obs_`).
- UI: `?`. Folder exists: `dashboard/src/views/dashboard/giveaways/`, route `dashboardGiveawaysRoute` (`router/dashboard.ts:56`).
- `giveaway.winner.reveal_code` returns a secret (a prize code). Data class: secret. R6 must give it the strictest key and the privacy flag; it must never reach an overlay or a broadcast event.

## Events
- Three domain events: `giveaways.giveaway.changed`, `.drawn`, `.opened`. Missing: `closed`, `entered`, `winner redrawn`, `code revealed`. `changed` may cover close: `?` (read the publisher). Delivery on webhook, hub, script, overlay: `?`.

## Differences (R5 first pass)
1. **Pipeline and script reach 3 of 20.** Missing for the user: close, redraw, create, list, entries, winners and every code pool row. Severity: high (a "close giveaway" step after a timer is the natural flow).
2. **Close has no action and no event of its own** unless `changed` carries it. Severity: high.
3. **Enter has no REST route,** by design (viewer action). It needs a reason code for REST: "viewer-only, not an owner API", or a row for an owner-entered entry. Decision needed.
4. **Code-pool routes use the key `giveaways:codes:write` for reads too** (list, get, blast radius). Reads need a read key or an explicit reason. Severity: medium (R6).
5. **Two owner interfaces in one domain.** One id prefix `giveaway.*` and `giveaway.code_pool.*` keeps them in one domain.

## Arguments
- All three actions take `giveaway_id` only. A giveaway picker provider exists: `?`. Draw count and winner rules are not action arguments: missing.

---

<!-- merged-from: design/capability-ledger/domains/identity-access.md | last change 2026-11-28 -->

# Domains: auth, users, roles, permissions, permits, platform_iam (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (`auth` 28 routes, `users` 6, `roles` 5, `permissions` 3, `permits` 4, `platform_iam` 8 = 54 routes) and one Grep this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline: Grep of `ActionType =>` for `user|role|permission|vip|mod|follow|...` found 0 hits. The pattern form matched in the music, chat and moderation greps, so the form works; a name outside my pattern list could still exist (`?`). Script: no grant (`ScriptCapabilityBroker.cs` greps in earlier turns showed `chat`, `music`, `economy`, `tts` only). Automation, Deck: M by rule.

## Rule check (plan lines 196-203)
The plan forbids `withheld` on a user surface and says risk is handled by permission. The "withheld" proposal for grant, assign and revoke below is therefore wrong as worded: grants are exposed on every surface under their IAM keys (`roles:manage`, `permit:issue`, `iam:manage`). Self-escalation is a permission-design question (a script holds only the grants its owner gave it), not a reason to hide the capability. Only credentials and tokens (reason 3, secret to untrusted code) are `not possible`.

## auth (28 routes): sign-in plumbing and identity links

| group | routes | key | proposal |
|---|---|---|---|
| login flows: Twitch OAuth start and callback, external authorize and callback, device login start and poll (user, bot, channel bot, Twitch), code exchange, web login code, refresh token, providers list | 14 | anonymous | plumbing: a browser or device handshake, not a user capability. Reason: "sign-in handshake". |
| session: `get_current_user`, `logout`, `logout_all`, `exit_impersonation` | 4 | none | session of the caller; not for script or pipeline (a script has no session). Reason: "acts on the caller's own session". |
| identity links: `get_my_identities`, `unlink_identity`, `set_primary_identity`, `start_identity_link`, `poll_identity_link` | 5 | none | own data, no key. A capability for the UI; script and pipeline `not possible`: needs the person's own browser. |
| bot account: `disconnect_bot`, `start_bot_oauth`, `get_bot_status` (iam:manage); `start/poll_channel_bot_device_login` (integration:write) | 5 | `iam:manage`, `integration:write` | `bot.status.get` could be a read capability on every surface; connect and disconnect are `withheld` (account credentials). |

Count check: the login flows are 14 routes, not 17 (counted by name from the ledger list: providers, refresh, 2 Twitch OAuth, exchange code, 2 bot device, 2 Twitch device, web login code, 2 external, 2 device login). 14 + 4 + 5 + 5 = 28, which matches the ledger.

## users (6 routes)
`users.get_user`, `get_user_channels`, `get_user_profile`, `update_user_profile`, `get_user_stats`: all key `(none)`. `search_users`: `community:read`. Pipeline M, script M. Findings:
1. Five routes have no key. Proposed class "own profile" for `update_user_profile` and `get_user_profile`, but `get_user` and `get_user_stats` take a user id: are they readable by anyone signed in? Not read: `?`. These are two of the 5 open no-key routes in `R6-no-key-routes.md` (`GET users/{userId}`).
2. A pipeline or script that needs "who is this viewer" has only the trigger fields. Reads for a viewer profile are a gap (see `community` and `viewer_*` drafts, pending).

## roles, permissions, permits, platform_iam (20 routes): who may do what
- `roles` (5): list, set role, remove role, `effective` (for a user), `effective_me` (no key, own).
- `permissions` (3): grant, list, revoke (`roles:manage`, `roles:read`).
- `permits` (4): list, grant capability, grant role, revoke (`permit:issue`, `roles:read`).
- `platform_iam` (8): assign role, revoke assignment, create, list, deactivate and reactivate principal, effective permissions, list roles (`iam:manage`, `iam:principal:create`).

Findings:
1. **Three overlapping grant models in one area:** per-channel roles (`roles.set_role`), per-channel permission grants (`permissions.grant`), time-limited permits (`permits.grant_*`), plus platform IAM roles. The owner decision (2026-10-13: "this is just a normal IAM permission or user role") supports one model; whether these four are one owner service with four front doors: `?`. R6 must read them. High.
2. **No non-REST reach, by design?** Granting roles from a pipeline or script is a privilege-escalation path. Proposed `withheld` for all grant, assign and revoke routes, reason "changes who may act; a script or pipeline could grant itself power". Reads (`list`, `effective`, `effective_me`) are open to expose. This is a proposal for Stoney, since the IAM rule says no special gates.
3. **Read capabilities worth exposing:** `roles.effective_me` and `roles.effective` let a script check "may this viewer do X" (the same question every pipeline condition asks). Medium.

## Not read
Owner services (`IRoleService`, `IPermitService`, IAM service), exact auth route split (see count note), events (role changed, permit granted or expired, identity linked), option sources (role and permission lists for dropdowns: `GET roles` and `platform_iam.list_roles` can feed them; autocomplete gap `?`), the other no-key routes, chat built-ins (`!permit`, `!mod`?).

---

<!-- merged-from: design/capability-ledger/domains/moderation.md | last change 2026-11-28 -->

# Domain: moderation (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## moderation`, 80 routes, lines 856-939) and Grep reads this turn. Status: DRAFT, coarse grain: rows are groups of REST routes, not one row per owner method. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Counts: 80 REST routes (about 45 `do`, 35 `get`). Pipeline actions found by Grep of `ActionType =>`: `ban`, `timeout`, `delete_message` (in `Moderation/PipelineActions/`) and `shoutout` (in `Stream/PipelineActions/`). That is 4. Script: 0 grants (Grep `moderation|shoutout|mod.` in `ScriptCapabilityBroker.cs`, 0 hits; the same file matched `chat.` and `music.` in other greps). Automation REST: `R6-no-key-routes.md` lists none for moderation (not rechecked here: `?`). Deck: no prefix.

Note: `ban` and `timeout` name only two of the many REST verbs. My action Grep for `unban|warn|clear_chat|shield|nuke|...` found only `shoutout`. Absence needs a positive control: the same pattern form matched `shoutout`, so the form works.

## Rule check (plan lines 196-203)
Finding 5 proposes "W" (withheld) for mass ban and nuke. The plan forbids `withheld` on a user surface. Correct reading: expose under the IAM keys (`moderation:ban`, `moderation:nuke`) on every surface, and keep the product rules that already guard them (mass ban opt-in only, live-only bans, dangerous caps per user). The R6 safety review checks those guards; it does not remove the capability.

## Rows (grouped)

| group | REST routes (key) | Pipe | Script | Auto |
|---|---|---|---|---|
| ban / unban / timeout / warn | `ban_user`, `perform_action`, `unban_user`, `unban_user_scoped`, `warn_user` (moderation:ban, unban, warn) | D `ban`, `timeout`; M `unban`, `warn` | M | ? |
| mass ban and its opt-ins | `mass_ban`, `preview_mass_ban`, `list_mass_ban_batches`, 3 opt-in routes, `get/set_mass_ban_opt_in` (9 routes) | M | M | ? |
| nuke | `nuke`, `revert_nuke`, `list_nuke_batches` (3) | M | M | ? |
| clear chat, delete message | `clear_chat` (moderation:delete_message), `chat.delete_message` | M `clear_chat`; S `delete_message` | M | ? |
| shield mode | `get_shield_mode`, `set_shield_mode` | M | M | ? |
| shoutout (7 routes: shoutout, auto-shoutout get/set, overrides get/set/delete, suggestions get/dismiss, template get/set) | key `moderation:shoutout` and `moderation:read` | D `shoutout` (the act only; config M) | M | ? |
| automod (own config and queue) | `get/save_automod_config`, `list_auto_mod_queue`, `resolve_auto_mod_queue_item` (4) | M | M | ? |
| Twitch AutoMod settings | `get/update_twitch_auto_mod_settings` (2) | M | M | ? |
| blocked terms | `add/remove_blocked_term`, `..._everywhere` (2), `get_blocked_terms` (5) | M | M | ? |
| rules (filters) | `create/list/update/delete_rule` (4) | M | M | ? |
| escalation policy | `get/upsert_escalation_policy`, `reset_escalation` (3) | M | M | ? |
| history, notes, user context | `get_history`, `get_history_for_user`, `add_history_note`, `add/update/delete/list_user_note`, `get_user_context` (8) | M | M | ? |
| standing and suspicious status | `set/clear_suspicious_status`, `set/clear_moderation_standing` (4, key `suspicioususer:write`) | M | M | ? |
| reports and unban requests | `file_report`, `list_reports`, `resolve_report`, `get_unban_requests`, `resolve_unban_request` (5) | M | M | ? |
| moderators | `add/remove_moderator`, `get_moderators` (3) | M | M | ? |
| shared bans and network block | `get/save_shared_ban_settings`, 2 trusted-channel routes, `get/set_network_block_opt_in` (6) | M | M | ? |
| stats, mod log, protection status, banned users, own-name spam | `get_stats`, `get_mod_log`, `get_protection_status`, `get_banned_users`, `get/set_own_name_spam_removal`, `list_actions` (7) | M | M | ? |

## Findings
1. **4 of about 80 routes have a pipeline action** (5%). A pipeline can ban, time out, delete a message and shout out. It cannot unban, warn, clear chat, turn on shield mode, nuke, add a blocked term, or add a note. High: moderation is where "react to an event" matters most (for example, "on raid, turn on shield mode").
2. **Script has 0 direct members, but reaches `ban`, `timeout`, `delete_message` and `shoutout` through `actions.invoke:<type>`** (`R6-script-reach-correction.md`). The other 76 routes have no action, so no script path. High. Note the permission mismatch there: the invoke checks the owner's `pipelines:write`, not `moderation:ban`.
3. **Permission vocabulary is the richest in the system**: about 35 distinct `moderation:*` keys (ban, unban, warn, nuke, shoutout, automod:read, automod:twitch:manage, blocklist:write, filter:*, escalation:*, history:*, note:write, queue:*, report:*, sharedban:*, shieldmode:*, suspicioususer:write, unbanrequest:*, usercontext:read, ...). The R6 join must carry each. `moderation:ban` also guards read-only own-name-spam routes (`get_own_name_spam_removal`): key too strong for the verb. Low.
4. **Duplicates by scope:** `unban_user` and `unban_user_scoped`; `add_blocked_term` and `add_blocked_term_everywhere`; `perform_action` against `ban_user`. Is `perform_action` a generic form of ban, timeout and unban? Not read: `?`. R7 decides one id each with a scope argument.
5. **Mass ban, nuke and network block are dangerous caps.** Memory rules apply: mass ban is opt-in only and bans happen live only. Any non-REST surface must keep the opt-in and the dangerous-cap-per-user rule. Proposal: ban-class capabilities on script and pipeline keep IAM keys, no special gate (2026-10-13 rule), but mass ban and nuke need the R6 safety review first. W until then.
6. **`clear_chat` is under key `moderation:delete_message`**, a weaker key than its blast radius suggests. R6 item.
7. **Twitch AutoMod settings vs own automod config**: two config surfaces for one idea. Not read: `?`.

## Not read
Owner services (`IModerationService` and siblings), what `perform_action` accepts, option sources (reason lists, duration presets, blocked-term lists), events (ban, timeout, unban, automod hold, shield mode toggled) and their delivery, chat built-ins (`BanSongBuiltin`, others), and automation reach.

---

<!-- merged-from: design/capability-ledger/domains/music.md | last change 2026-11-28 -->

# Domain: music (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`## music`, 31 routes), `R5-trace-music-skip.md` and Grep reads this turn. Status: DRAFT. States: S same, D differs, M missing, ? not checked. `?` is never `same`.

Owner: `IMusicService` (`Music/MusicService.cs`). Calls seen from actions: `PlayAsync`, `PauseAsync`, `SkipAsync`, `PreviousAsync`, `SetVolumeAsync`, `SeekAsync`, `SetShuffleAsync`, `SetRepeatAsync`, `TransferPlaybackAsync`, `GetDevicesAsync`, `GetNowPlayingAsync`, `GetQueueAsync`, `RequestTrackAsync`, `AddToQueueAsync`, `RetractRequestAsync`, `RemoveAllFromRequesterAsync`, `PlayTrackOnceAsync`.

Counts (Grep of `ActionType => "..."`): 22 `music_*` actions (all in `MusicControlActions.cs`), 15 `song_*` and `playlist_add` actions (one file each), 37 in total. One more call site (`PlayTrackOnceAsync`, `MusicControlActions.cs:348`) has an action whose name my pattern did not match: `?`. REST: 31 routes. Script: 2 grants, `music.queue` (tier `tos`, side effect) and `music.nowPlaying` (tier `low`) (`ScriptCapabilityBroker.cs:48-49`). Automation REST: 0 music routes. Stream Deck: `music_` prefix reachable (22 actions), `song_*` and `playlist_add` not (`StreamDeckActions.cs:28`).

## Rows: playback control (REST key in brackets)

| id | owner method | REST | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| music.pause | `PauseAsync` | S `POST music/pause` [queue:moderate] | D `music_pause`, `song_pause` (duplicate) | M | M | S `music_pause` only |
| music.resume | `PlayAsync` | S `POST music/resume` [queue:moderate] | D `music_play`, `song_resume` (duplicate) | M | M | S `music_play` only |
| music.play_pause (toggle) | `PauseAsync` / `PlayAsync` | M | S `music_play_pause` | M | M | S |
| music.skip | `SkipAsync` | S `POST music/skip` [queue:moderate] | D `music_next`, `song_skip` (duplicate, see R5) | M | M | S `music_next` only |
| music.previous | `PreviousAsync` | S `POST music/previous` [queue:moderate] | D `music_previous`, `song_previous` (duplicate) | M | M | S `music_previous` only |
| music.volume.set | `SetVolumeAsync` | S `PUT music/volume` [remote:control] | D `music_set_volume`, `song_volume` (duplicate) | M | M | S `music_set_volume` only |
| music.volume.step / mute | `SetVolumeAsync` | M | S `music_volume_up`, `music_volume_down`, `music_volume_mute` | M | M | S |
| music.seek | `SeekAsync` | S `POST music/seek` [remote:control] | S `music_seek` | M | M | S |
| music.shuffle.set | `SetShuffleAsync` | S `PATCH music/shuffle` | S `music_set_shuffle`, `music_toggle_shuffle` | M | M | S |
| music.repeat.set | `SetRepeatAsync` | S `PATCH music/repeat` | S `music_set_repeat`, `music_cycle_repeat` | M | M | S |
| music.device.transfer | `TransferPlaybackAsync` | S `POST music/transfer` | S `music_transfer_device` | M | M | S |
| music.device.list | `GetDevicesAsync` | S `GET music/devices` | M (read inside actions only) | M | M | M |
| music.play_context | (not read) | S `POST music/play-context` | M | M | M | M |

## Rows: queue and requests

| id | owner method | REST | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| music.request.add | `RequestTrackAsync` / `AddToQueueAsync` | S `POST music/queue` [request:submit] | S `song_request`, `song_request_favorite` | M | S `music.queue` (side effect, tier `tos`) | M |
| music.queue.get | `GetQueueAsync` | S `GET music/queue` [queue:read] | S `song_queue` | M | D `music.queue` also queues; read path `?` | M |
| music.now_playing.get | `GetNowPlayingAsync` | S `GET music/now-playing` | S `song_current` | M | S `music.nowPlaying` | M |
| music.queue.remove | (not read) | S `DELETE music/queue/{position}` | M | M | M | M |
| music.queue.move / promote | (not read) | S 2 routes | M | M | M | M |
| music.queue.ban_track | (not read) | S `POST .../ban` | D `song_ban` (current track, then skip) | M | M | M |
| music.queue.remove_by_requester | `RemoveAllFromRequesterAsync` | S `POST .../remove-by-requester` | S `song_clear_requester` | M | M | M |
| music.queue.retract_own (!wrong) | `RetractRequestAsync` | M | S `song_wrong` | M | M | M |
| music.requests_open.set | (not read) | S `PUT .../requests-open` | S `song_queue_open`, `song_queue_close` | M | M | M |
| music.blocked_track.list / add / remove | (not read) | S 3 routes | D `song_ban` covers add only | M | M | M |

## Rows: library, config, history

| id | REST | Pipe | Script |
|---|---|---|---|
| music.library.save / unsave / toggle | M | S `music_save_track`, `music_unsave_track`, `music_toggle_saved` | M |
| music.playlist.add / remove track | M | S `music_add_to_playlist`, `music_remove_from_playlist`, `playlist_add` (second add path: duplicate?) | M |
| music.playlist.list | S `GET music/playlists` (key `library:write` on a read: R6 oddity) | M | M |
| music.artist.follow / unfollow | M | S `music_follow_artist`, `music_unfollow_artist` | M |
| music.config.get / update / defaults | S 3 routes [config:read, write] | M | M |
| music.history.get, top_requesters.get | S 2 routes [config:read] | M | M |
| music.sr_page_token.get / rotate | S 2 routes [token:read, rotate] | M | M |

Chat built-ins (`MusicBuiltins.cs`, `BanSongBuiltin.cs`): `!skip` read in R5. Others `?`. Auto, Deck, UI cells for the library rows: `?` or M by rule.

## Events
Not read in this draft. Whether `SkipAsync`, request add or track change emit domain events, and which events reach script, overlay and webhook: `?`.

## Differences (R5 first pass)
1. **Eight duplicate action pairs** (`song_*` against `music_*`) for pause, resume, skip, previous, volume, plus the `playlist_add` against `music_add_to_playlist`. Same owner call, different names and behavior (`song_skip` posts English chat text). Per plan: one id, one owner. Severity: medium.
2. **Stream Deck reach splits the pairs by prefix**, not by meaning: the `music_` copy works, the `song_` copy does not. Also all request and queue management actions (`song_request`, `song_queue_open`, `song_ban`...) are out of reach. High.
3. **Script reaches 2 direct members, plus all 37 music actions through `actions.invoke:<type>` (no allowlist; `R6-script-reach-correction.md`).** So skip, pause and volume are reachable when they have an action; queue reads and management with no action are not. Original text follows: script reaches 2 of about 68 capabilities. `music.queue` is a request add under a read-sounding name (also a read of the queue? `?`). No skip, pause, volume or queue management. High.
4. **Automation REST has 0 music routes.** Reach only through Stream Deck action keys, and only for `music_*`. Medium.
5. **Permission key oddities (REST):** `GET music/playlists` needs `music:library:write`; `GET music/devices` needs `remote:control`; `GET music/history` needs `config:read`. Keys may be too strong for the verb. Severity: low; R6.
6. **REST misses what pipeline has:** library save, artist follow, playlist edit, play-pause toggle, queue retract. Pipeline misses what REST has: queue remove, move, promote, config, history, tokens, blocked-track list and remove. Both directions have gaps, so neither surface is the superset. High for the "same on every surface" goal.
7. **Volume has three action families** (set, step, mute) over one `SetVolumeAsync`. R7 question: one `music.volume.set` with absolute, relative and mute modes.

## Not read in this draft
IMusicService full method list and the REST controller bodies (owners for queue remove, move, promote, ban and config). Argument names and option sources per action (`device`, `playlist`, `provider` lists could be dropdowns from `GET music/devices` and `GET music/playlists`: autocomplete gap, `?` per action). Provider split (Spotify, YouTube): per-provider capability differences. The unmatched action behind `PlayTrackOnceAsync`. Events. Overlay and webhook surfaces.

---

<!-- merged-from: design/capability-ledger/domains/obs.md | last change 2026-11-28 -->

# Domain: obs (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (lines 991-1038), `R3-vendor-obs-probe.md` and source reads this turn. Status: DRAFT, row format of `reward.md`. States: S same, D differs, M missing, ? not checked. `?` is never `same`.

Owner: `IObsControlService` (`Application/Obs/Services/IObsControlService.cs`), 43 methods (Grep of `Task<...> *Async(`, 43 hits at lines 26-295). The service talks to OBS through the generic request pass-through (`RequestAsync`, `RequestBatchAsync`, `CallVendorAsync`).

REST: 44 routes in the `obs` domain plus 1 in `obs_bridge_host`. Pipeline: 21 `obs_*` actions in 4 files (`ObsAudioMediaActions.cs` 7, `ObsOutputAndRawActions.cs` 7, `ObsSceneActions.cs` 5, `ObsSceneBuildActions.cs` 2). Script: 0 OBS grants (Grep `obs` in `CustomCode/`, 1 hit, `CodeScriptTriggerResolver.cs`, a trigger, not a grant). Stream Deck: `obs_` is on the allowlist (`StreamDeckActions.cs:28`), so all 21 actions are reachable from a key. Automation REST: 6 read routes (`automation/v1/obs/state|scenes|inputs|scene-items|scene-transitions|source-filters`, `R6-no-key-routes.md`) and no control route.

## Rows: do capabilities (REST `S` when a route exists; the pipeline cell names the action)

| id | owner method | REST route | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| obs.scene.switch | `SwitchSceneAsync` | S `POST obs/scene` | S `obs_switch_scene` | M | ? | S via `obs_` |
| obs.scene.preview.set | `SetPreviewSceneAsync` | S `POST obs/scene/preview` | S `obs_set_preview_scene` | M | ? | S |
| obs.source.visibility.set | `SetSourceVisibleAsync` | S `POST obs/scene-items/visibility` | S `obs_set_source` | M | ? | S |
| obs.scene_item.enabled.set | `SetSceneItemEnabledAsync` | S `POST obs/scene-items/enabled` | ? (`obs_set_source` fields not read) | M | ? | ? |
| obs.scene_item.locked.set | `SetSceneItemLockedAsync` | S `POST obs/scene-items/locked` | M | M | ? | M |
| obs.input.mute.set | `SetInputMuteAsync` (and `ToggleInputMuteAsync`) | S `POST obs/inputs/mute` | S `obs_input_mute` | M | ? | S |
| obs.input.volume.set | `SetInputVolumeAsync` | S `POST obs/inputs/volume` | S `obs_input_volume` | M | ? | S |
| obs.filter.enabled.set | `SetFilterEnabledAsync` | S `POST obs/source-filters/enabled` | S `obs_filter` | M | ? | S |
| obs.recording.set | `SetRecordingAsync` | S `POST obs/recording` (`obs:control:broadcast`) | S `obs_recording` | M | ? | S |
| obs.streaming.set | `SetStreamingAsync` | S `POST obs/streaming` (`obs:control:broadcast`) | S `obs_streaming` | M | ? | S |
| obs.replay_buffer.set / save | `SetReplayBufferAsync`, `SaveReplayBufferAsync` | S (2 routes) | S `obs_replay_buffer`, `obs_save_replay` | M | ? | S |
| obs.virtual_cam.set | `SetVirtualCamAsync` | S `POST obs/virtual-cam` | S `obs_virtual_cam` | M | ? | S |
| obs.transition.current.set | `SetCurrentTransitionAsync` | S `POST obs/scene-transitions/current` | S `obs_transition` | M | ? | S |
| obs.studio_mode.set | `SetStudioModeEnabledAsync` | S `POST obs/studio-mode` | M | M | ? | M |
| obs.studio_mode.transition | `TriggerStudioTransitionAsync` | S `POST obs/studio-mode/transition` | S `obs_transition` (second branch) | M | ? | S |
| obs.media.trigger | `TriggerMediaAsync` | S `POST obs/inputs/media` | S `obs_media` | M | ? | S |
| obs.hotkey.trigger | `TriggerHotkeyAsync` | S `POST obs/hotkeys/trigger` | S `obs_hotkey` | M | ? | S |
| obs.browser.refresh | `RefreshBrowserAsync` | S `POST obs/inputs/refresh-browser` | S `obs_refresh_browser` | M | ? | S |
| obs.screenshot | `ScreenshotAsync` | S `POST obs/source-screenshot` | S `obs_screenshot` | M | ? | S |
| obs.request.raw / batch / vendor | `RequestAsync`, `RequestBatchAsync`, `CallVendorAsync` | S (3 routes, `obs:control:broadcast`) | S `obs_request`, `obs_request_batch`, `obs_call_vendor` | M | ? | S |
| obs.scene.create | `CreateSceneAsync` | M (no route seen in the 44) | S `obs_create_scene` | M | ? | S |
| obs.browser_source.add | `UpsertBrowserSourceAsync`, `AddSceneItemAsync` | S `POST obs/overlays/install` (a different, larger operation) | S `obs_add_browser_source` | M | ? | S |
| obs.scene_collection.set | `SetSceneCollectionAsync` | S `POST obs/scene-collections/current` | M | M | ? | M |
| obs.profile.set | `SetProfileAsync` | S `POST obs/profiles/current` | M | M | ? | M |

## Rows: get capabilities

| id | owner method | REST route | Pipe | Auto | Script | Deck |
|---|---|---|---|---|---|---|
| obs.state.get | `GetStateAsync` | S `GET obs/state` | M | S `GET automation/v1/obs/state` | ? | M |
| obs.scene.list | `GetScenesAsync` | S `GET obs/scenes` | M | S | ? | M |
| obs.input.list | `GetInputsAsync` | S `GET obs/inputs` | M | S | ? | M |
| obs.scene_item.list | `GetSceneItemListAsync` | S `GET obs/scene-items` | M | S | ? | M |
| obs.transition.list | `GetSceneTransitionListAsync` | S `GET obs/scene-transitions` | M | S | ? | M |
| obs.filter.list | `GetSourceFilterListAsync` | S `GET obs/source-filters` | M | S | ? | M |
| obs.stats.get | `GetStatsAsync` | S `GET obs/stats` | M | M | ? | M |
| obs.virtual_cam.status | `GetVirtualCamStatusAsync` | S `GET obs/virtual-cam/status` | M | M | ? | M |
| obs.hotkey.list | `GetHotkeyListAsync` | S `GET obs/hotkeys` | M | M | ? | M |
| obs.scene_collection.list / profile.list | `GetSceneCollectionsAsync`, `GetProfilesAsync` | S (2 routes) | M | M | ? | M |
| obs.studio_mode.get | `GetStudioModeEnabledAsync` | S `GET obs/studio-mode` | M | M | ? | M |
| obs.connection.get / probe / bridge status | connection service (not read) | S | M | M | ? | M |

Setup and connection routes (`obs.upsert_connection`, `obs.get_bridge_setup`, `obs.rotate_bridge_token`, `obs.get_bridge_status`, `obs.install_overlays`): setup of the connection itself, `obs:config:*` keys. Candidate reason `withheld`: connection secrets. Needs a decision in R6.

## Events
OBS events arrive generically: `ObsEventTriggerSource.cs:55` dispatches every event as a pipeline trigger `obs.<EventType>` with flat variables (read in the R3b probe). Delivery to script, overlay and webhook: `?` (not checked). The trigger has no typed field list per event (arguments gap). Events with no literal name in code: 36 of 60 (`R3-vendor-obs-probe.md`), not a delivery gap.

## Differences (R5 first pass)
1. **Script has 0 direct members, but reaches all 21 `obs_*` actions through `actions.invoke:<type>`** (`R6-script-reach-correction.md`, read 2026-11-28: no allowlist, one `pipelines:write` check). What a script cannot reach is everything with no action: the reads, and the 86 vendor requests with no wrapper. Severity: high for reads, closed for the 21 actions.
2. **Pipeline has no `get` actions.** Reads (state, scenes, inputs, items, filters, stats) exist in REST and 6 in the automation API, but no pipeline action returns them. A pipeline cannot branch on OBS state (for example, "is the stream live in OBS"). Pipeline conditions were not checked: `?`. Severity: high.
3. **Automation REST reads, but cannot control.** 6 read routes, 0 control routes. Control goes only through Stream Deck action keys. Severity: medium.
4. **Permission tiers inside one domain**: `obs:scene:read` (reads), `obs:control` (control), `obs:control:broadcast` (start or stop stream and record, and raw requests), `obs:config:*` (setup). The REST side is consistent. The pipeline action cells: permission check `?`.
5. **86 of 149 vendor requests have no named wrapper** (R3b). They are reachable only as raw `obs_request`. No typed arguments, dropdown or autocomplete for them. Pairs with the plan's "missing arguments" directive. Severity: high for the arguments goal, none for reach.
6. **A duplicate shape**: toggle methods (`ToggleInputMuteAsync`) and set methods exist beside each other. One capability `obs.input.mute.set` with a tri-state (on, off, toggle) is the cleaner row. R7 question.
7. **No REST route for scene create**, but a pipeline action exists. A `do` that exists only in pipeline. Severity: low.

## Not read in this draft
Argument names and option sources per action (scene, input, filter and hotkey names could be dropdowns filled from the REST reads: this is the autocomplete gap, `?` per action). The Deck manifests. The chat built-ins for OBS (`?`). Overlay and webhook surfaces. Whether `obs_set_source` covers scene-item enabled.

---

<!-- merged-from: design/capability-ledger/domains/picklist.md | last change 2026-11-28 -->

# Domain: picklist (R2, R4 draft)

Built 2026-11-28 from the R1 dump (`rest.json`, `actions.json`, `events.json`, `script-grants.json`, `builtin-commands.json`) and `IPickListService` (`Application/PickLists/Services/IPickListService.cs`, 8 methods). Status: DRAFT. `?` is never `same`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| picklist.list | get | ListAsync | picklists:read | S `GET picklists` | M | M | M | M | M | ? |
| picklist.get | get | GetAsync | picklists:read | S `GET picklists/{id}` | M | M | M | M | M | ? |
| picklist.get_by_name | get | GetByNameAsync | none | M | M | M | M | M | M | ? |
| picklist.create | do | CreateAsync | picklists:write | S `POST picklists` | M | M | M | M | M | ? |
| picklist.update | do | UpdateAsync | picklists:write | S `PUT picklists/{id}` | M | M | M | M | M | ? |
| picklist.delete | do | DeleteAsync | picklists:delete | S `DELETE picklists/{id}` | M | M | M | M | M | ? |
| picklist.pick | do | PickRandomAsync | picklists:read | S `GET picklists/{id}/pick` | M | D `pick_from_list[list,variable]` | D `actions.invoke:pick_from_list` | M | M | ? |
| picklist.delete_blast_radius | get | GetDeleteBlastRadiusAsync | picklists:read | S `GET picklists/{id}/blast-radius` | M | M | M | M | M | ? |

Notes:
- `pick` through REST is a GET with a side effect (a pick may advance state). Check `PickRandomAsync` for state change: `?`. A GET that changes state breaks the kind rule; flag for R5.
- `get_by_name` has no REST route. The pipeline action takes a name in `list`, so the action uses it internally.
- Events: 0 events with `pick` in the name (R1 `events.json`). Built-in chat commands: 0 (`builtin-commands.json`). Control for both filters: the same script returned giveaway entries from the same files.
- Auto and Deck: M. Grep tool, 0 hits for `giveaway|picklist|pick_from_list` in `AutomationApi/`. Control: `music_|obs_` hits at `AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`. Deck reach is that allowlist (`music_`, `obs_`).
- UI: `?`. Folder exists: `dashboard/src/views/dashboard/picklists/` and route `dashboardPickListsRoute` (`router/dashboard.ts:57`), so UI is at least partly present.

## Differences (R5 first pass)
1. **Pipeline has 1 of 8 and it returns a value only into a variable.** No create, edit or delete. Severity: high.
2. **Script has the same single grant.** Severity: high.
3. **No event** for create, change, delete or pick. Severity: medium.
4. **`pick` is a GET with a possible side effect.** Severity: needs check.
5. **Two folder spellings in the tree** (`Picklists/` and `PickLists/`). `git ls-files` lists only `PickLists/`. The other is a leftover on the Windows disk. Housekeeping, not a capability gap.

## Arguments
- `pick_from_list.list`: a list picker (`PickList` kind provider: `?`). `variable`: free text.

---

<!-- merged-from: design/capability-ledger/domains/platform-admin-compliance.md | last change 2026-11-28 -->

# Domains: platform and admin, compliance, setup and diagnostics (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (route lists read this turn). Status: DRAFT, coarse: one row per group, route names only. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

25 domains, 162 routes (sum checked: `action_defaults_admin` 3, `action_permissions` 3, `admin` 23, `admin_billing` 17, `admin_channel_diagnostics` 2, `admin_spam_defense` 2, `admin_support` 5, `admin_trust_safety` 8, `builtin_reply_defaults_admin` 3, `event_response_defaults_admin` 3, `compliance` 6, `egress_allowlist` 5, `feature_flag_admin` 6, `features` 2, `gdpr` 9, `platform_admin` 19, `platform_analytics` 1, `platform_content` 10, `platform_templates` 4, `system` 12, `trust_policy` 3, `twitch_diagnostics` 3, `dashboard` 7, `notifications` 2, `ipc_dev_mode` 4 = 162).

Pipeline and script: no action or grant by these names. I did not grep each action name for this group; the earlier greps over `ActionType =>` showed no platform or admin action (`?` for names outside my patterns).

IAM keys: the ledger's key column is blank for most `admin*`, `platform_*`, `system`, `gdpr`, `compliance`, `feature_flag_admin` and `ipc_dev_mode` rows. A blank means my extractor found no `RequireAction` attribute: these use a policy or role gate (`R6-no-key-routes.md` covers the no-key class; whether these 150 routes are in it: `?`). Keys that do exist: `roles:*`, `egress:allowlist:*`, `feature:*`, `trust:policy:*`, `twitch:diagnostics:read`, `dashboard:*`, `notifications:dismiss`.

## Rule check (plan lines 196-203)
The plan says: `withheld` is not allowed on a user surface; the default is expose; risk is handled by permission; the only fixed reasons for `not possible` are: wrong direction, needed context cannot exist there, would send a secret to untrusted code, vendor does not offer it. So every "W" or "withheld" proposal below is a draft word that must become either **expose under the IAM key** (the owner's 2026-10-13 rule) or **not possible with reason 3 (secret to untrusted code)**. Credential and secret-rotation routes get reason 3. Everything else: expose under its key. Operator-console routes are not user surfaces: they leave the user ledger, with a note, until Stoney says otherwise (section 1 of the plan was not re-read for the exact wording of this exclusion: `?`).

## Classes and proposals

| class | domains (routes) | proposal |
|---|---|---|
| **Platform-operator only** (about 99 routes): the host operator, not a channel owner | `admin` (23), `admin_billing` (17), `admin_channel_diagnostics` (2), `admin_spam_defense` (2), `admin_support` (5), `admin_trust_safety` (8), `platform_admin` (19), `platform_analytics` (1), `platform_content` (10), `platform_templates` (4, `dashboard:read` key on reads), `action_defaults_admin`, `builtin_reply_defaults_admin`, `event_response_defaults_admin` (9), `feature_flag_admin` (6) | Not a user capability. Reason class `not possible: operator console` (fixed reason 3 of the 4? to confirm against the plan's four reasons in R2 close). Reads of `platform_analytics` might still feed an operator-only script; out of scope. Decision for Stoney in R6 (impersonation, tenant erase and key rotation live here, so W). |
| **Own-channel settings** | `features` (2), `trust_policy` (3), `egress_allowlist` (5), `engagement` (in the stream group), `action_permissions` (3), `twitch_diagnostics` (3), `dashboard` (7), `notifications` (2) | Same as other channel config: reads open on every surface, writes under the IAM key. Keys already exist. Pipeline and script M for all 25. `egress_allowlist` governs script and webhook outbound calls: a script that edits its own allowlist is a W (privilege). |
| **Subject rights (GDPR, compliance)** | `gdpr` (9), `compliance` (6) | Consent, erasure and export. Proposed `withheld` for script and pipeline (legal workflow, and erasure is irreversible). Dashboard and REST keep them. Reason needs R6 sign-off. Note: `gdpr.request_erasure` and `compliance.request_erasure` look like two routes to one capability (`?`). |
| **Setup wizard** | `system` (12): credentials saves (Discord, Kick, Spotify, Twitch, YouTube), shared Twitch app, wizard, status, complete setup | Install-time plumbing. Credential saves are secrets: W. Reads (`get_status`, `get_wizard`) not a user feature. Count: 5 credential routes plus `use_shared_twitch_app` hold secrets. |
| **Dev tooling** | `ipc_dev_mode` (4: create, list, revoke key) | Key issue: W. |

## Findings
1. **About 99 of 162 routes are operator-only**, so the plan's "every user feature on every surface" does not apply to them. The risk is the opposite: they must be marked as such in the ledger with a reason, not left as `M` (a gap that is never closed). Proposal: add a fourth fixed reason alongside the plan's four if none fits; the plan's 4 fixed reasons were not re-read here: `?`.
2. **Permission gate differs by class**: operator routes use a policy or role (blank in the key column), channel routes use `RequireAction` keys. R6's join table needs the policy name for each operator route. High.
3. **Two erasure front doors**: `gdpr.request_erasure` (viewer-facing?) and `compliance.request_erasure` (channel-facing?), both with preview, list and export. Same capability twice or two different owners: R2 reverse walk (`?`).
4. **Impersonation lives here**: `platform_admin.impersonate`, `end_impersonation`, `begin_tenant_access`. Never reachable by script or pipeline. Matches the project's impersonation notes (not mode-gated, full identity swap).
5. **`twitch_diagnostics.start_scope_regrant` is a `do` under the read key** `twitch:diagnostics:read`. Key too weak for the verb. Low.
6. **`dashboard.replay_activity` and `build_stream_recap`** are `do` routes with their own keys (`dashboard:replay`, `dashboard:recap:build`). A recap build could be a pipeline action ("end of stream, build the recap"). Medium, not read.
7. **`notifications.get_action_required_items`** is the surface for "health goes to who can act" (memory rule). A script or pipeline cannot read it. Low.

## Not read
Owner services, the gate on each operator route (policy names), what the four fixed "not possible" reasons say (open the plan section again before closing), events (feature flag changed, tenant suspended, erasure completed), option sources, chat built-ins.

---

<!-- merged-from: design/capability-ledger/domains/quote.md | last change 2026-11-28 -->

# Domain: quote (R2, R4 draft)

Built 2026-11-28 from the R1 dump and file reads of the working checkout. Status: DRAFT, same row format as `reward.md`. `?` is never `same`.

Owner: `IQuoteService` (`Application/Quotes/Services/IQuoteService.cs`), 7 methods. REST: `QuotesController` (6 routes, one per controller call).

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| quote.add | do | AddAsync | quotes:write | S `POST quotes` | M | M | M | S `!quote add` | M | S dialog |
| quote.get | get | GetAsync | quotes:read | S `GET quotes/{number}` | M | M | M | ? | M | ? |
| quote.random | get | GetRandomAsync | quotes:read | S `GET quotes/random` | M | D `post_quote` (posts, does not return) | M | S `!quote` | M | ? |
| quote.list | get | ListAsync | quotes:read | S `GET quotes` | M | M | M | M | M | S list view |
| quote.list_by_user | get | ListByUserAsync | none (internal) | M | M | M | M | M | M | M |
| quote.edit | do | EditAsync | quotes:write | S `PUT quotes/{number}` | M | M | M | S `!quote edit` | M | S dialog |
| quote.delete | do | DeleteAsync | quotes:delete | S `DELETE quotes/{number}` | M | M | M | S `!quote del` | M | S row action |

Cell evidence:
- REST keys: R1 dump `rest.json`, routes under `quotes`. Controller calls: `QuotesController.cs:59,79,92,108,136,152`.
- Chat: `QuoteBuiltin.cs:92-94` (`add`, `edit|update`, `del|delete|remove`). The `!quote` default path posts a quote (line 187 builds the reply). `!quote <number>` and `!quote list` are `?` (not read this pass).
- Pipe: the one action is `post_quote` with a single field `number` (`PostQuoteAction.cs:33`, R1 dump `actions.json`: `post_quote[number]`). The field kind is `Quote` with an option provider (`QuoteOptionProvider.cs:37`), so the dropdown exists in the pipeline editor.
- Script: only grant `actions.invoke:post_quote` (R1 dump `script-grants.json`). That reaches the same one action.
- Auto (Automation API) and Deck: zero hits for `quote` in `AutomationApi/` and `DevPlatform/`. Positive control (Grep tool, redone after the first control was found invalid): `music_|obs_` hits in `AutomationApi/AutomationCommandService.cs:725,734,741` and `StreamDeckActions.cs:20`; `quote` has 0 hits in `AutomationApi/`. Deck reach is that allowlist (`music_`, `obs_` only), so `post_quote` is not on the deck. The `DevPlatform` zero for `quote` has no valid control yet.
- UI: `dashboard/src/views/dashboard/quotes/` (`QuotesView.vue`, `QuoteRow.vue`, `QuoteDialog.vue`, `quoteForm.ts`) and route `dashboardQuotesRoute` (`router/dashboard.ts:58,99`). Per-row `get` and `random` in the UI: `?`.

## Events
- One domain event: `quotes.quote.added` (R1 dump `events.json`). No edited or deleted event. Missing: `quote.edited`, `quote.deleted`. Severity: medium (plan: every state change is an event).
- Webhook, hub, script and overlay delivery of `quotes.quote.added`: `?`.

## Differences (R5 first pass)
1. **Pipeline has 1 of 7, and it only posts.** `post_quote` cannot list, add, edit, delete or return a quote to a later step. Severity: high.
2. **Script has 0 direct rows.** It can only invoke `post_quote`. A script cannot read or write the quote list. Severity: high.
3. **Automation API and Stream Deck: 0 of 7.** Severity: high for "every user surface".
4. **`ListByUserAsync` has no REST route.** It feeds the viewer profile (`ViewerProfileService.cs:126`) and the template helper (`ViewerData.cs:175`). It is a getter without a user surface. Needs a decision: expose as `GET quotes?user=` (extend `ListAsync` with a filter) or keep internal with reason "internal read model".
5. **Missing events** for edit and delete (see Events).
6. **IAM vocabulary split.** REST uses `quotes:read|write|delete`. Chat uses `WriteCapability` and `DeleteCapability` (`QuoteBuiltin.cs:277,337`). Script uses `actions.invoke:post_quote`. Joining them by capability id is R6.
7. **Template helpers.** `QuoteTemplateHelpers.cs` and `QuoteReader.cs` read quotes for message templates. They are a surface not in the 8 columns. Count and shape: `?`.

## Arguments (first pass)
- `post_quote.number`: has an option provider (dropdown), which is better than most. It is typed as `string` in the generated script typings (`ActionParamsTypeWriter`), so the editor offers no choices.
- Add and edit arguments (text, attribution, game): REST DTO is the list. Pipeline and script: missing. Per-argument rows: not done.

---

<!-- merged-from: design/capability-ledger/domains/remaining-small-domains.md | last change 2026-11-28 -->

# Domains: analytics, channels, spam_defense, media_share, vts, marketplace, giveaway_code_pools and 13 small ones (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` (route names and keys read this turn). Status: DRAFT, grouped. Owner services, pipeline and script reach not grepped for this group (`?`). Earlier greps found no action for these names, but I did not search each name. States: S same, D differs, M missing, ? not checked.

20 domains, 107 routes (sum checked: analytics 14, channels 20, favorite_emotes 3, federation 7, giveaway_code_pools 7, import 1, invites 1, kick_webhook 1, marketplace 8, media_share 10, oauth_relay 2, player_buttons 2, public_song_request 4, read_aloud 2, render_manifest 1, sdk 2, spam_defense 10, viewer_chat 4, vts 6, you_tube_members 2 = 107).

Rule (plan lines 196-203): default is expose under the IAM key. `not possible` only with one of the four fixed reasons.

## Groups

| domain (routes) | keys | class | proposal |
|---|---|---|---|
| analytics (14) | `analytics:read`, `analytics:viewer:read`; 3 viewer routes `(none)` incl. `set_viewer_opt_out` | channel reads | Expose all reads on every surface (pipeline and script M today). The 3 no-key routes are viewer self-service (own data class). |
| channels (20) | `setup:write`, `dashboard:read`, `widget:*`; 4 routes `(none)`: `list_channels`, `onboard_channel`, `search_directory`, `get_moderated_channels` | channel settings and lifecycle | Reads and settings expose under key. `delete_channel`, `reset_channel`, `join`, `leave`: expose under `setup:write` (rule), blast-radius preview exists. `get_overlay_token`, `rotate_overlay_token`: token, reason 3 for script. The 4 no-key routes are the open ones in `R6-no-key-routes.md`. |
| spam_defense (10) | `spam:detections:*`, `spam:lockdown:*`, `spam:policy:*` | moderation family | Clear key family. Lockdown engage and end are the strongest pipeline use ("on raid, engage lockdown"). Expose. |
| media_share (10) | `media:read`, `media:write`, `media:moderate` | queue | Approve, reject, skip, reorder, mark played have no action: pipeline M. Matches the music queue gap. Expose. |
| vts (6) | `vts:config:*`, `vts:control` | integration | `control` is a clean pipeline and script candidate (VTube Studio hotkeys). Bridge token rotate: reason 3. |
| marketplace (8) | `bundles:read`, `bundles:import`, `bundles:publish` | content | Publisher token routes (3): reason 3. Search, get, install, publish: expose. |
| giveaway_code_pools (7) | `giveaways:codes:write` | giveaway | `reveal_winner_code` is a read of a secret under a write key: reason 3 for script and pipeline. Others expose. Fits the giveaway draft. |
| federation (7) | `audit:read`, `iam:manage` | operator-grade | Peer trust and keys: same class as the platform draft (operator console), peer keys reason 3. |
| viewer_chat (4) | `chat:viewer:read`, `chat:viewer:send` | viewer chat (a viewer reading and sending via the dashboard) | `send_message` is a fifth chat send route. Add to the R5 `chat.send` trace (not yet traced: `?`). |
| you_tube_members (2) | `community:read` | platform read | Expose. Only YouTube reads. |
| sdk (2) | `sdk:read` | catalogue | `get_event_catalog` and `get_types` are the existing catalogue endpoints. Source for dropdowns and autocomplete (script editor). Expose. Directly relevant to the plan: this is what option C extends. |
| player_buttons (2) | `music:queue:read`, `music:config:write` | music config | Fits the music draft (Deck buttons). Expose. |
| favorite_emotes (3) | `(none)` | own data | Own-data class. |
| import (1) | `commands:write` | one-off migration | `import_stream_elements`: expose under key; one-shot tool. Low. |
| anonymous plumbing (8 routes) | `invites.get_invite`, `kick_webhook.receive`, `oauth_relay` 2, `public_song_request` 4 (get page and submit by channel and by id), `read_aloud` 2 (speak, speak cached), `render_manifest` 1 (`(none)`) | public or vendor entry | Not user capabilities (entry points). `public_song_request.submit` and `read_aloud.speak` still map to capabilities (`music.queue.add`, `tts.speak`): reverse walk must point them at the music and tts owners, not create new ids. |

Added by the coverage check: `voice_listener_page.get` (GET `voice-listener`, anonymous) and `voice_trigger_report.report` (POST `overlay/voice-trigger/report`, anonymous). Both are plumbing for voice triggers: the page hosts the listener, the report posts a heard phrase. Plumbing flag, no user capability. The phrase report is the entry of the `voice_triggers` capability (see `automation-content.md`). These 2 routes bring the file to 109 routes in 22 domains.

## Coverage check (2026-11-28)
Command: for each of the 137 headings of `R2-rest-ledger.md`, `grep -F` the domain name in `domains/`. Positive control: the heading list sums to 996 routes, equal to the ledger total. Result: 134 of 137 match. The 3 misses: `pick_lists` (7 routes; it is the `picklist.md` draft under another spelling, matched by hand), `voice_listener_page` and `voice_trigger_report` (added above). Domain-level mapping is now 137 of 137. Route-level mapping (each of 996 routes to one capability id) is still not done.

## Findings
1. **Anonymous routes that carry a capability.** `public_song_request.submit`, `submit_by_channel` and `read_aloud.speak` are open entry points for a capability that is keyed elsewhere (`music.queue.add`, `tts.speak`). Same capability, different gate. R6 must record that the gate differs by entry and why. High.
2. **Viewer chat send** is another route into chat send (R5 trace had 4 implementations, this is a fifth). High.
3. **`reveal_winner_code` under a write key** reads a secret. Key tier too weak for the verb. Medium.
4. **`analytics` is read-only and fully keyed**, yet no script or pipeline reaches it. An "after stream, post top commands" pipeline is impossible today. Medium.
5. **`sdk` endpoints are the seed of the catalogue.** The catalogue (option C) can start by generating from them rather than a new store: reuse first. High for design.
6. **Count correction for the whole group lists:** 8 anonymous or plumbing routes in this file, plus those in earlier drafts, shrink the "user capability" population. The ledger should carry a `plumbing` flag so they are not counted as `missing`. R4 item.

## Not read
Owner services, pipeline and script reach per domain, events (spam detection, lockdown, media request approved, VTS hotkey fired), option sources, chat built-ins, the remaining `voice_*` and any domain not named in R2 headings (a final check that all 125 headings have a draft is the unmapped=0 step, not yet run).

---

<!-- merged-from: design/capability-ledger/domains/reward.md | last change 2026-11-28 -->

# Pilot domain: reward (R2, R4, R5 draft)

Built 2026-11-28 from the R1 dump (`R1-csharp-extract.md`) and file reads. Status: DRAFT for Stoney's pilot gate.
Cells marked `?` are not yet checked. A `?` is never counted as `same`.

## Row format used
`id | kind | owner method | permission | surfaces (REST, Auto, SigR, Pipe, Script, Chat, Deck, UI)`
Surface states: S same, D differs, M missing, ? not checked.

## Owner methods (19)
`IRewardService` (12) and `IRedemptionTimerService` (7). Source: `Application/Rewards/Services/`.

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| reward.create | do | IRewardService.CreateAsync | reward:manage | S `POST rewards` | M | M | M | M | M | ? |
| reward.update | do | UpdateAsync | reward:manage | S `PATCH` and `PUT {rewardId}` | M | M | D `reward.update` (2 of 17 fields) | M | M | ? |
| reward.delete | do | DeleteAsync | reward:manage | S `DELETE {rewardId}` | M | M | M | M | M | ? |
| reward.delete.blast_radius | get | GetDeleteBlastRadiusAsync | reward:manage | S `GET {rewardId}/blast-radius` | M | M | M | M | M | ? |
| reward.availability | get | GetAvailabilityAsync | reward:read | S `GET availability` | M | M | M | M | M | ? |
| reward.list | get | ListAsync | reward:read | S `GET rewards` | M | M | M | M | M | ? |
| reward.get | get | GetAsync | reward:read | S `GET {rewardId}` | M | M | S `reward.get` | M | M | ? |
| reward.redemption.list | get | ListRedemptionsAsync | reward:read | S `GET redemptions` | M | M | M | M | M | ? |
| reward.redemption.fulfill | do | SetRedemptionStatusAsync | reward:redemption:fulfill | S `POST redemptions/{id}/fulfill` | M | S `redemption_fulfill` | S via `actions.invoke:redemption_fulfill` | M | M | ? |
| reward.redemption.refund | do | SetRedemptionStatusAsync | reward:redemption:refund | S `POST redemptions/{id}/refund` | M | S `redemption_refund` | S via `actions.invoke:redemption_refund` | M | M | ? |
| reward.sync | do | SyncWithTwitchAsync | reward:sync | S `POST sync` | M | M | M | M | M | ? |
| reward.import | do | ImportFromTwitchAsync | reward:sync | S `POST import` | M | M | M | M | M | ? |
| reward.recreate | do | RecreateUnderBotAsync | reward:sync | S `POST {rewardId}/recreate` | M | M | M | M | M | ? |
| reward.timer.start | do | IRedemptionTimerService.StartAsync | ? | M (no route) | M | M | M | M | M | ? |
| reward.timer.list | get | ListAsync | reward:read | S `GET redemption-timers` | M | M | M | M | M | ? |
| reward.timer.pause | do | PauseAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.resume | do | ResumeAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.complete | do | CompleteAsync | reward:manage | S | M | M | M | M | M | ? |
| reward.timer.cancel | do | CancelAsync | reward:manage | S | M | M | M | M | M | ? |

Extra REST route with no owner-method row yet: `GET rewards/leaderboard` (`reward:read`). It needs a row (viewer ranking, likely a `reward.leaderboard.get`).
`CompleteDueAsync` is a background worker call: plumbing, with reason.

## Events (R2 mapping)
17 domain events in `Domain/Rewards/Events` (reward lifecycle 6, redemption 3 incl. automatic and power-up, subscription and cheer group 8). Reward-named ones:
`reward.created`, `reward.updated`, `reward.removed`, `reward.redeemed`, `reward.redemption.updated`, `automatic.reward.redeemed`, `custom.power.up.redeemed`, `after.reward.processed`.
Delivery surfaces found:
- EventSub: 7 subscriptions (`channel.channel_points_custom_reward.add|update|remove`, `..._redemption.add|update`, `..._automatic_reward_redemption.add`, `channel.custom_power_up_redemption.add`).
- Outbound webhooks: 6 events (redeemed, redemption updated, automatic redeemed, created, updated, removed). Missing: `CustomPowerUpRedeemedEvent`, `AfterRewardProcessedEvent`.
- Dashboard hub: `RewardRedeemed`, `RedemptionActivity`, `RedemptionStatusChanged`, `RewardChanged`.
- Pipeline trigger: caller `RewardRedeemedHandler`. Redemption update, created, updated and removed as pipeline triggers: `?`.
- Script event subscription and overlay hub for reward events: `?` (R5 test needed).

## Differences found (R5 first pass, 10-point check done only where noted)
1. **Two update routes, one service method.** `PATCH` (`RewardsController.cs:257`) and `PUT` (`:279`) both call `IRewardService.UpdateAsync` (point 1 holds).
   They differ in meaning (point 2): PUT turns an absent limit into 0, PATCH keeps it. That is intended and commented in the code. Both are "same" for the owner method. Severity: none; keep the row to record the rule.
2. **Script `reward.update` takes 2 fields; the REST update request takes 17** (`UpdateRewardRequest`, `RewardDtos.cs:125-175`: title, cost, prompt, response, reply delivery, user input, auto accept, enabled, paused, color, 3 limits, timer duration, TTS, pipeline, target).
   The script patch type documents only visible and paused (`SdkRuntimeSurface.cs:156-170`). Point 2. Severity: high for the "full API from code files" goal.
3. **Pipeline has 2 of 19 reward capabilities.** Only fulfill and refund. No create, update, pause, enable, delete, list, get. Severity: high.
4. **Script has 2 direct plus 2 through `actions.invoke`.** No list, create, delete, redemption list, timers. Severity: high.
5. **Automation REST, Automation WebSocket, Stream Deck and chat commands expose none of the 19.** Search terms: `reward` in `AutomationApi/`, `StreamDeckActions.cs`, `streamDeckActions.ts` (0 hits). Positive control: `reward` in `RewardsController.cs`. Severity: high.
6. **Timer start has an owner method and no route.** Severity: medium.
7. **Outbound webhooks omit 2 reward events** that exist in the domain. Severity: low to medium.
8. **Dashboard client uses 7 reward route literals** of 20. Missing literals: import, sync, recreate, leaderboard, timers (5). They may be used through another file. Check in R4.

## Arguments (R6a first pass)
- Option provider exists for kind `Reward` (`Infrastructure/Rewards/Pipeline/RewardOptionProvider.cs`). `ActionParamsTypeWriter` types it as plain `string` (R0 claim, unchanged): the script editor gets no reward choices.
- Per-argument rows are not yet built for `redemption_fulfill` and `redemption_refund`. Next step of the pilot.

## Row format questions for Stoney
1. Is one row per owner method the right grain, or one row per user-visible action (fulfill and refund share `SetRedemptionStatusAsync`)?
2. Should "permission" show the IAM key only, or key plus lowest role plus danger tier (plan section 6)?
3. Confirm the 8 surface columns here may stand for the 21 in the plan (REST, Auto, Pipe, Script, Chat, Deck, UI are shown; SignalR and webhooks are in the events section).

---

<!-- merged-from: design/capability-ledger/domains/timer.md | last change 2026-11-28 -->

# Domain: timer (R2, R4 draft)

Built 2026-11-28 from the R1 dump and file reads. Status: DRAFT, same row format as `reward.md`. `?` is never `same`.

Owner: `ITimerManagementService` (`Application/Commands/Services/ITimerManagementService.cs`), 6 methods.
Not the same as `reward.timer.*` (redemption timers, in the reward domain).

| id | kind | owner method | IAM key | REST | Auto | Pipe | Script | Chat | Deck | UI |
|---|---|---|---|---|---|---|---|---|---|---|
| timer.list | get | ListAsync | timers:read | S `GET timers` | M | M | M | ? | M | ? |
| timer.get | get | GetAsync | timers:read | S `GET timers/{id}` | M | M | M | ? | M | ? |
| timer.create | do | CreateAsync | timers:write | S `POST timers` | M | M | M | ? | M | ? |
| timer.update | do | UpdateAsync | timers:write | S `PUT timers/{id}` | M | M | M | ? | M | ? |
| timer.delete | do | DeleteAsync | timers:write | S `DELETE timers/{id}` | M | M | M | ? | M | ? |
| timer.toggle | do | ToggleAsync | timers:write | S `POST timers/{id}/toggle` | M | M | M | ? | M | ? |

Extra REST routes with no owner row yet (platform-default templates): `GET timers/{id}/platform-default` (`timers:read`), `POST timers/{id}/platform-default/restore` (`timers:write`). They need rows (`timer.platform_default.get`, `timer.platform_default.restore`) and an owner-method check: the controller may call another service.

## Events
- Domain events named `*timer*`: 0 (R1 dump `events.json`). A timer firing has no domain event, so no webhook, hub, script or overlay event carries it.
- Pipeline trigger for a timer: `?` (the trigger kind is a free string; check `PipelineTrigger` use for `timer`).

## Differences (R5 first pass)
1. **Pipeline has 0 of 6.** No action lists, creates or toggles a timer. Severity: high for the "every user surface" goal.
2. **Script has 0 of 6.** No grant and no `actions.invoke` route to it. Severity: high.
3. **Automation REST and Stream Deck: 0 hits** for `timer` in `AutomationApi/` and `SdkRuntimeSurface.cs`. Severity: high.
4. **No event when a timer fires.** A streamer cannot react to a timer in code or a pipeline through the event system. Severity: medium. Needs a decision: is firing an event (plan "every event on every surface"), or an internal worker step?
5. **REST has 8 routes and the service 6 methods.** The 2 platform-default routes call `IPlatformDefaultRestoreService.PreviewAsync` and `.RestoreAsync` with `PlatformContentKinds.Timer` (`TimersController.cs:60`, `:80`). That is a shared owner for all platform-default content (commands, timers, and others), so those two rows belong to a cross-domain capability `platform_default.preview|restore` with the content kind as an argument. Timer then has 6 rows plus 2 references. Point 1 of R5 holds. Row grain question: one shared capability, not one per content kind.

## Arguments (first pass)
- Option sources for a timer's interval, message list, minimum chat lines and online-only flag: `?` (no per-argument rows yet).
- The REST request DTO is the argument list; the script and pipeline have none, so every argument cell is `missing` there.

---

<!-- merged-from: design/capability-ledger/domains/tts.md | last change 2026-11-28 -->

# Domain: tts (R2, R4 draft)

Built 2026-11-28 from `R2-rest-ledger.md` (`tts_config` 26 routes, `tts_history` 1, `tts_name_pronunciation` 2, `tts_queue` 3, `tts_voice_defaults_admin` 4 = 36 routes) and Grep reads this turn. Status: DRAFT, grouped rows. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

Pipeline actions (Grep `ActionType =>` with tts, speak, voice, read_aloud): `play_tts`, `tts_synthesize`, `tts_set_voice`, `tts_clear_voice` (4). Script grants: `tts.speak`, `tts.speakSequence` (`ScriptCapabilityBroker.cs:58,60`, tier not captured). Deck: no prefix. Automation: `?`. Plus `read_aloud` (2 REST routes, own domain, separate draft).

## Rule check (plan lines 196-203)
The BYOK key rows marked "W" become `not possible`, reason 3 (secret to untrusted code), for script and pipeline. All other cells stay expose-under-key.

## Rows (grouped)

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| speak (queue a line to be spoken) | none for plain speak; `test_voice`, `test_overlay` are tests (tts:voice:test) | S `play_tts`, D `tts_synthesize` (synthesize only, role vs speak: not read) | S `tts.speak`, `tts.speakSequence` |
| playback control: pause, resume, skip, clear | 4 routes (tts:playback:control) | M | M |
| queue review: list, approve, reject | 3 routes (tts:queue:review) | M | M |
| channel config: get, update, reset, defaults, options | 5 routes (tts:config:read, write) | M | M |
| BYOK key: set, clear | 2 routes (tts:config:write) | M (W: secret) | M (W: secret) |
| lexicon: list, create, update, delete | 4 routes (tts:config:read, write) | M | M |
| voices: list, import assignments | 2 routes (tts:voice:read, tts:config:write) | M | M |
| per-viewer voice (mod-set): get, set, clear | 3 routes (tts:voice:read, tts:uservoice:write) | S `tts_set_voice`, `tts_clear_voice` (set and clear; get M) | M |
| own voice (viewer sets own): get, set, clear | 3 routes, key (none) | D (same actions act on `target`? not read) | M |
| overlay config get | `get_overlay` | M | M |
| history list | `tts_history.list` (tts:config:read) | M | M |
| name pronunciation get, set | 2 routes (tts:config:read, write) | M | M |
| platform voice defaults (admin): get, set, preview, candidates | 4 routes (platform:defaults:manage) | n/a | n/a |

## Findings
1. **Correction (2026-11-28, `R6-script-reach-correction.md`): script also has `tts.voice.get|set|list` direct (3 more fixed grants) and reaches all 4 TTS actions via `actions.invoke:<type>`.** What it cannot reach: playback control, queue review, config, lexicon, history (no action). Original text follows: speak is the only capability script reaches (2 grants of about 36 routes). Pipeline reaches speak plus voice assignment (4 actions). High: a script cannot pause, skip or clear the TTS queue, approve a held line, or look up a voice.
2. **Playback control is not an action.** Pause, skip and clear TTS exist in REST (4 routes) but a pipeline cannot call them (for example "skip TTS when the streamer says a word"). High.
3. **Own-voice routes carry no key** (`get_own_voice`, `set_own_voice`, `clear_own_voice`: IAM `(none)`). These are viewer self-service; a candidate for the "own data, no key" class from R6. Needs the reason written in `R6-no-key-routes.md` style. Medium.
4. **Plain speak has no REST route**: only tests (`test_voice`, `test_overlay`). A token holder or the dashboard cannot make the bot say text by TTS except the test path. Medium, `?` whether another controller exposes it (read_aloud, 2 routes).
5. **BYOK key set and clear** are secret handling. Proposed `withheld` for script and pipeline: a key must never pass through a pipeline variable or a script log. Needs R6 sign-off.
6. **One key family `tts:*`** plus the admin key `platform:defaults:manage`: clean. `tts:config:read` also guards history and pronunciation reads.
7. **Edge TTS: one voice per request** (memory note): `speakSequence` exists for multiple voices. Same capability, two shapes; check against the speak row in R7.

## Not read
Owner services (`ITtsService`, queue, lexicon), argument names of the four actions, event classes (line queued, spoken, held, rejected), option sources (voice list could feed a dropdown from `GET tts voices`: autocomplete gap, `?`), chat built-ins (`!tts`), `read_aloud` domain, automation reach.

---

<!-- merged-from: design/capability-ledger/domains/widgets-overlay-sound.md | last change 2026-11-28 -->

# Domains: widgets, widget_*, overlay*, sound_clips, assets, audio_mix, platform_audio_assets (R2, R4 draft, grouped)

Built 2026-11-28 from `R2-rest-ledger.md` and one Grep per surface this turn. Status: DRAFT, grouped. Owner services not read (`?`). States: S same, D differs, M missing, ? not checked.

REST route counts (from the ledger headings): `widgets` 19, `widget_gallery` 5, `widget_preview_action` 1, `widget_test_event` 2, `overlay` 8, `overlay_drop_pack` 1, `overlay_host` 1, `overlay_images` 1, `overlay_sdk` 1, `overlay_theme` 2, `overlay_theme_color` 2, `overlay_ticket` 1, `overlay_vue_runtime` 1, `sound_clips` 9, `assets` 6, `audio_mix` 2, `platform_audio_assets` 3 = 65 routes.

Pipeline actions found (Grep of `ActionType =>` for widget, overlay, sound, audio, scene...): `widget_event` (`Widgets/PipelineActions/WidgetEventAction.cs:36`), `play_sound`, `stop_sound` (`Sound/PipelineActions/`). Also hits `scene_reserve`, `scene_release` (in `Tts/PipelineActions/`: TTS scene claim, not a widget) and 3 `obs_*` scene actions already in the obs draft. Script: 1 grant, `widget.emit` (`ScriptCapabilityBroker.cs:62`). No sound grant.

## Groups

| group | REST routes (key) | Pipe | Script |
|---|---|---|---|
| widget CRUD, project, versions, rollback, compile, settings schema, templates, required overlays | `widgets` 19 (widget:read, write, install, compile, rollback, version:read) | M | M |
| widget emit event to a live widget | `widget_test_event.fire` (widget:write, test only), `widget_preview_action.run` (widget:write) | S `widget_event` | S `widget.emit` |
| widget gallery: list, get, submit, review, pin | 5 (anonymous reads, `gallery:review`, submit `(none)`) | M | M |
| overlay token and host plumbing: bundle, manifest, theme stylesheet and font, SDK, Vue runtime, images, drop pack, host, ticket | 12 routes, all anonymous | n/a | n/a |
| overlay data snapshots: now playing, queue, stream stats, script storage value, Spotify playback token, render template | 6 routes, anonymous (overlay token auth) | M | M |
| overlay theme colour get, update | 2 (widget:read, write) | M | M |
| sound clips: list, get, upload, update, delete, preview, stop, stream, blast radius | 9 (sounds:read, write) | D `play_sound`, `stop_sound` (play and stop only) | M |
| assets and audio mix | `assets` 6, `audio_mix` 2 (sounds:read, write) | M | M |
| platform audio assets (admin) | 3 (content:read, content:author) | n/a | n/a |

## Findings
1. **The overlay is the one surface that hears events and shows output, and no user surface reaches its data.** The 6 snapshot routes are anonymous overlay-token reads (now playing, queue, stats, script storage). `overlay.get_script_storage_value` is a read of script storage: so script storage exists and an overlay can read it, but a script grant for it was not found (`?`). The user wants overlays to reach the full API ("i want to be able to reach the full api from code files and overlays"): this draft shows the overlay's own read set is 6 routes, fixed, with no generic call path. Not read: how the overlay SDK (`overlay_sdk.get`, `NnzWidget`) calls the API beyond these (`?`; see R1-sdk-surfaces).
**Script column rule (applied 2026-11-28):** `widget_event`, `play_sound` and `stop_sound` are reachable from a script through `actions.invoke:<type>` (`R6-script-reach-correction.md`), so "No sound grant" in the header means no direct member only. An overlay reaches the same actions through the widget invoke path (same `OwnerActionService`).

2. **Widget management has 0 pipeline and 0 script entries** (19 routes). Creating or compiling a widget from a script is arguably out of scope (setup). Reads (list, get, settings schema) could feed dropdowns: autocomplete source. Not read.
3. **Sound is reachable as play and stop only.** A pipeline cannot upload or list clips to pick one by name; `play_sound` takes a name or id (arguments not read: `?`). The clip list is the dropdown source (`GET sound_clips` exists: autocomplete gap `?`). Medium.
4. **`sound_clips.get_delete_blast_radius` uses the write key** and `assets.get_delete_blast_radius` too (read-only check under `sounds:write`). Key stronger than the verb. Low, R6 item. The same shape appears in `widgets.get_widget_delete_blast_radius` (widget:write).
5. **Two sound stores:** `assets` (6 routes) and `sound_clips` (9 routes) share the key `sounds:*` and both upload, list and delete. Are they one capability with two front doors? Not read: `?`. R7 candidate for merge; R2 reverse walk will tell.
6. **`widget_test_event.fire` and `widget_preview_action.run`** are test and preview tools, while `widget_event` and `widget.emit` are the real emits. R5 should trace whether they share one emit owner (`?`).
7. **`widget_gallery.submit_gallery_item` has IAM `(none)`**: any signed-in user can submit. One of the no-key routes needing a written reason (R6).

## Not read
Owner services (`IWidgetService`, sound and asset services), the arguments of `widget_event`, `play_sound`, `stop_sound`, `widget.emit` (grant tier not captured), events (widget saved, clip played, overlay connected) and their delivery, per-widget settings schemas as option sources, chat built-ins (`!sound`), Stream Deck reach (no prefix, so M by rule).

---
