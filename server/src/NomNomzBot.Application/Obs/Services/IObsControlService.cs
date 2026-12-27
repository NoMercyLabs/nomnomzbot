// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Application.Obs.Services;

/// <summary>
/// Typed OBS control (obs-control.md §3.1). Each op builds the exact OBS-WS request (D7 nuances —
/// e.g. source visibility resolves the scene-item id first; volume is dB XOR multiplier) and
/// dispatches through <see cref="IObsTransport"/> with a fresh command id. Everything fallible is a
/// <see cref="Result"/> with a stable code — no connection, no leader, or an OBS error never throws.
/// </summary>
public interface IObsControlService
{
    // ── Scenes / items ──
    Task<Result> SwitchSceneAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    );
    Task<Result> SetPreviewSceneAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    );
    Task<Result> SetSourceVisibleAsync(
        Guid broadcasterId,
        string sceneName,
        string sourceName,
        bool visible,
        CancellationToken ct = default
    );

    /// <summary>Show or hide one scene item by its numeric id — no name lookup, so it also works when two
    /// items in the scene share a source.</summary>
    Task<Result> SetSceneItemEnabledAsync(
        Guid broadcasterId,
        string sceneName,
        int sceneItemId,
        bool enabled,
        CancellationToken ct = default
    );

    /// <summary>Lock or unlock one scene item in the OBS preview.</summary>
    Task<Result> SetSceneItemLockedAsync(
        Guid broadcasterId,
        string sceneName,
        int sceneItemId,
        bool locked,
        CancellationToken ct = default
    );

    // ── Audio / inputs ──
    Task<Result> SetInputMuteAsync(
        Guid broadcasterId,
        string inputName,
        bool muted,
        CancellationToken ct = default
    );
    Task<Result> ToggleInputMuteAsync(
        Guid broadcasterId,
        string inputName,
        CancellationToken ct = default
    );
    Task<Result> SetInputVolumeAsync(
        Guid broadcasterId,
        string inputName,
        double? volumeDb,
        double? volumeMul,
        CancellationToken ct = default
    );

    /// <summary>Sets the sound delay of one input; outside <see cref="ObsSyncOffsetLimits"/> it is refused.</summary>
    Task<Result> SetInputSyncOffsetAsync(
        Guid broadcasterId,
        string inputName,
        int syncOffsetMs,
        CancellationToken ct = default
    );

    /// <summary>Moves the sound delay of one input by <paramref name="changeMs"/>, stops at the limits, and
    /// returns the delay it now has.</summary>
    Task<Result<int>> ShiftInputSyncOffsetAsync(
        Guid broadcasterId,
        string inputName,
        int changeMs,
        CancellationToken ct = default
    );

    // ── Filters ──
    Task<Result> SetFilterEnabledAsync(
        Guid broadcasterId,
        string sourceName,
        string filterName,
        bool enabled,
        CancellationToken ct = default
    );

    // ── Outputs ──
    Task<Result> SetRecordingAsync(
        Guid broadcasterId,
        RecordAction action,
        CancellationToken ct = default
    );
    Task<Result> SetStreamingAsync(
        Guid broadcasterId,
        ObsToggle action,
        CancellationToken ct = default
    );
    Task<Result> SetReplayBufferAsync(
        Guid broadcasterId,
        ObsToggle action,
        CancellationToken ct = default
    );
    Task<Result> SaveReplayBufferAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result> SetVirtualCamAsync(
        Guid broadcasterId,
        ObsToggle action,
        CancellationToken ct = default
    );

    // ── Transitions / media / hotkeys ──
    Task<Result> SetCurrentTransitionAsync(
        Guid broadcasterId,
        string transitionName,
        CancellationToken ct = default
    );
    Task<Result> TriggerStudioTransitionAsync(
        Guid broadcasterId,
        int? durationMs,
        CancellationToken ct = default
    );

    /// <summary>Turn studio mode on or off. <see cref="TriggerStudioTransitionAsync"/> only works
    /// once studio mode is already on — this is what turns it on in the first place.</summary>
    Task<Result> SetStudioModeEnabledAsync(
        Guid broadcasterId,
        bool enabled,
        CancellationToken ct = default
    );
    Task<Result> TriggerMediaAsync(
        Guid broadcasterId,
        string inputName,
        MediaAction action,
        CancellationToken ct = default
    );
    Task<Result> TriggerHotkeyAsync(
        Guid broadcasterId,
        string hotkeyName,
        CancellationToken ct = default
    );

    /// <summary>The hotkey names OBS knows about — <see cref="TriggerHotkeyAsync"/> has no picker
    /// without this enumeration.</summary>
    Task<Result<IReadOnlyList<string>>> GetHotkeyListAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
    Task<Result> RefreshBrowserAsync(
        Guid broadcasterId,
        string inputName,
        CancellationToken ct = default
    );
    Task<Result<string>> ScreenshotAsync(
        Guid broadcasterId,
        ObsScreenshotRequest request,
        CancellationToken ct = default
    );

    // ── Generic pass-through (full surface) ──
    Task<Result<ObsResponse>> RequestAsync(
        Guid broadcasterId,
        ObsRequest request,
        CancellationToken ct = default
    );
    Task<Result<IReadOnlyList<ObsResponse>>> RequestBatchAsync(
        Guid broadcasterId,
        ObsRequestBatch batch,
        CancellationToken ct = default
    );
    Task<Result<ObsResponse>> CallVendorAsync(
        Guid broadcasterId,
        string vendorName,
        string requestType,
        IReadOnlyDictionary<string, object?>? data,
        CancellationToken ct = default
    );

    // ── State (dashboard + {{obs.*}} vars) ──
    Task<Result<ObsStateDto>> GetStateAsync(Guid broadcasterId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ObsSceneDto>>> GetScenesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
    Task<Result<IReadOnlyList<ObsInputKindDto>>> GetInputKindsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
    Task<Result<IReadOnlyList<ObsInputDto>>> GetInputsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Every browser source in OBS with the address it loads and whether OBS keeps its page running. Lets the bot
    /// match a source to the widget it shows (the address carries the widget id).
    /// </summary>
    Task<Result<IReadOnlyList<ObsBrowserSourceDto>>> GetBrowserSourcesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>The items placed in one scene (per-scene source visibility) — distinct from
    /// <see cref="GetInputsAsync"/>, which only sees global audio/video inputs, not per-scene placement.</summary>
    Task<Result<IReadOnlyList<ObsSceneItemDto>>> GetSceneItemListAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    );

    /// <summary>One scene with its items, each group carrying its children one level deep. Reads only that scene and
    /// its groups, so a scene item can be written by id from what this read.</summary>
    Task<Result<ObsLayoutSceneDto>> GetSceneItemTreeAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    );

    /// <summary>Every scene with its items placed (transforms, groups with their children) and the canvas size —
    /// everything a canvas editor needs to draw the scenes as OBS does. Changes nothing in OBS.</summary>
    Task<Result<ObsSceneLayoutDto>> GetSceneLayoutAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Whether the virtual camera output is currently running.</summary>
    Task<Result<ObsVirtualCamStatusDto>> GetVirtualCamStatusAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>OBS performance stats — CPU/memory load and render/output frame counters.</summary>
    Task<Result<ObsStatsDto>> GetStatsAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>The scene transitions OBS knows about, with the currently active one flagged.</summary>
    Task<Result<IReadOnlyList<ObsTransitionDto>>> GetSceneTransitionListAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>The scene collections OBS knows about, with the loaded one flagged.</summary>
    Task<Result<IReadOnlyList<ObsSceneCollectionDto>>> GetSceneCollectionsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Load one scene collection in OBS. OBS swaps every scene and source.</summary>
    Task<Result> SetSceneCollectionAsync(
        Guid broadcasterId,
        string sceneCollectionName,
        CancellationToken ct = default
    );

    /// <summary>The OBS profiles, with the active one flagged.</summary>
    Task<Result<IReadOnlyList<ObsProfileDto>>> GetProfilesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Make one OBS profile the active one (output and stream settings).</summary>
    Task<Result> SetProfileAsync(
        Guid broadcasterId,
        string profileName,
        CancellationToken ct = default
    );

    /// <summary>The filters attached to one source (scene or input).</summary>
    Task<Result<IReadOnlyList<ObsFilterDto>>> GetSourceFilterListAsync(
        Guid broadcasterId,
        string sourceName,
        CancellationToken ct = default
    );

    /// <summary>Create an empty scene (OBS-WS <c>CreateScene</c>).</summary>
    Task<Result> CreateSceneAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    );

    /// <summary>
    /// Create the browser source described by <paramref name="spec"/> in its scene, or rewrite its settings when OBS
    /// already has an input of that name (<c>GetInputList</c>, then <c>CreateInput</c> or <c>SetInputSettings</c>).
    /// </summary>
    Task<Result<ObsBrowserSourceOutcome>> UpsertBrowserSourceAsync(
        Guid broadcasterId,
        ObsBrowserSourceSpec spec,
        CancellationToken ct = default
    );

    /// <summary>Place an existing source or scene into a scene (OBS-WS <c>CreateSceneItem</c>).</summary>
    Task<Result> AddSceneItemAsync(
        Guid broadcasterId,
        string sceneName,
        string sourceName,
        CancellationToken ct = default
    );

    /// <summary>
    /// Whether the source is on stream right now: active in the program output (<c>GetSourceActive</c>), or — with
    /// Studio Mode on — only showing in the preview (transition not committed), or in a scene that is not live.
    /// </summary>
    Task<Result<ObsSourceStreamState>> IsSourceOnStreamAsync(
        Guid broadcasterId,
        string sourceName,
        CancellationToken ct = default
    );

    /// <summary>The name of the scene loaded in the Studio Mode preview. Fails when Studio Mode is off.</summary>
    Task<Result<string>> GetPreviewSceneAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>Whether studio mode (preview/program) is currently on.</summary>
    Task<Result<ObsStudioModeStatusDto>> GetStudioModeEnabledAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
}
