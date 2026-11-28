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
