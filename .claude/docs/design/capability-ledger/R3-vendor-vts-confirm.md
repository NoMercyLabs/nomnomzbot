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
