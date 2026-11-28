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
