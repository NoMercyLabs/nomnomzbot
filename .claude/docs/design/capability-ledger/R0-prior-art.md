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
