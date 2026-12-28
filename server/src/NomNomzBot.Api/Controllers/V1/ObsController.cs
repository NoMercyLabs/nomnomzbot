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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// OBS control — configuration surface (obs-control.md §7, channel-routed as built like every other
/// management controller). The OBS-WS password is write-only (sealed at rest, never echoed); the
/// bridge credential is only ever surfaced inside the setup URL. Live state/control routes arrive
/// with the transport slice.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId:guid}/obs")]
[Authorize]
[StreamerSettings]
[Tags("OBS")]
public class ObsController(
    IObsConnectionService connections,
    IObsControlService control,
    IObsBridgeRegistry bridges,
    IConfiguration configuration
) : BaseController
{
    /// <summary>Live bridge fleet status (instances online, whether a leader executes).</summary>
    [HttpGet("bridge/status")]
    [RequireAction("obs:config:read")]
    [ProducesResponseType<StatusResponseDto<ObsBridgeStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBridgeStatus(Guid channelId, CancellationToken ct) =>
        Ok(
            new StatusResponseDto<ObsBridgeStatusDto>
            {
                Data = await bridges.GetStatusAsync(channelId, ct),
            }
        );

    /// <summary>Live OBS state (current scene, stream/record/replay status).</summary>
    [HttpGet("state")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsStateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetState(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(
            await control.GetStateAsync(channelId, ct),
            new(null, false, false, false, false, null)
        );

    /// <summary>The scene list (current one flagged).</summary>
    [HttpGet("scenes")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsSceneDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetScenes(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetScenesAsync(channelId, ct), []);

    /// <summary>The input list.</summary>
    [HttpGet("inputs")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsInputDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInputs(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetInputsAsync(channelId, ct), []);

    /// <summary>The input kinds OBS offers, each with the settings a new input of that kind starts with.
    /// Part of the visual editor: FEATURE_DISABLED (403) unless its flag is on for the channel.</summary>
    [HttpGet("input-kinds")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsInputKindDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetInputKinds(
        Guid channelId,
        [FromServices] IObsLayoutEditorService editor,
        CancellationToken ct
    ) => ObsReadResponse(await editor.GetInputKindsAsync(channelId, ct), []);

    /// <summary>The items placed in one scene, with their per-scene visibility — distinct from
    /// <c>GET inputs</c>, which only sees global audio/video inputs, never per-scene placement.</summary>
    [HttpGet("scene-items")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsSceneItemDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetSceneItems(
        Guid channelId,
        [FromQuery] string sceneName,
        CancellationToken ct
    ) => ObsReadResponse(await control.GetSceneItemListAsync(channelId, sceneName, ct), []);

    /// <summary>Every scene with its items placed (full transform, groups with their children), the canvas size
    /// and the live scene — what a canvas editor needs to draw the scenes as OBS does. Changes nothing in OBS.
    /// Part of the visual editor: FEATURE_DISABLED (403) unless its flag is on for the channel.</summary>
    [HttpGet("scene-layout")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsSceneLayoutDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSceneLayout(
        Guid channelId,
        [FromServices] IObsLayoutEditorService editor,
        CancellationToken ct
    )
    {
        Result<ObsSceneLayoutDto> layout = await editor.GetSceneLayoutAsync(channelId, ct);
        ObsLayoutUnavailableReason reason = layout.ErrorCode switch
        {
            "OBS_BRIDGE_OFFLINE" => ObsLayoutUnavailableReason.BridgeOffline,
            "OBS_TIMEOUT" => ObsLayoutUnavailableReason.Timeout,
            _ => ObsLayoutUnavailableReason.NotConnected,
        };
        ObsSceneLayoutDto noLayout = ObsSceneLayoutDto.NoLayout(reason);

        // A timeout answers with its own reason here; the other OBS reads still fail with 503 on one.
        if (layout.ErrorCode == "OBS_TIMEOUT")
            return Ok(new StatusResponseDto<ObsSceneLayoutDto> { Data = noLayout });
        return ObsReadResponse(layout, noLayout);
    }

    /// <summary>
    /// The visual editor's typed layout edits, run in order as one OBS batch that stops at the first failure. Each
    /// result names the scenes the edit reaches and whether it is live in Program or Preview; with <c>dryRun</c>
    /// nothing is written. It never switches scenes. FEATURE_DISABLED (403) unless the editor's flag is on.
    /// </summary>
    [HttpPost("scene-layout/edits")]
    [RequireAction("obs:control")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteCheap)]
    [ProducesResponseType<StatusResponseDto<ObsLayoutEditsResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApplySceneLayoutEdits(
        Guid channelId,
        [FromBody] ObsLayoutEditsRequest request,
        [FromServices] IObsLayoutEditorService editor,
        CancellationToken ct
    ) =>
        ResultResponse(
            await editor.ApplyEditsAsync(channelId, request, ResolveOverlayOrigin(), ct)
        );

    /// <summary>Whether the virtual camera output is currently running.</summary>
    [HttpGet("virtual-cam/status")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsVirtualCamStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVirtualCamStatus(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetVirtualCamStatusAsync(channelId, ct), new(false));

    /// <summary>OBS performance stats — CPU/memory load and render/output frame counters.</summary>
    [HttpGet("stats")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetStatsAsync(channelId, ct), new(0, 0, 0, 0, 0, 0, 0));

    /// <summary>The scene transitions OBS knows about, with the currently active one flagged.</summary>
    [HttpGet("scene-transitions")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsTransitionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetSceneTransitions(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetSceneTransitionListAsync(channelId, ct), []);

    /// <summary>The scene collections OBS knows about, with the loaded one flagged.</summary>
    [HttpGet("scene-collections")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsSceneCollectionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetSceneCollections(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetSceneCollectionsAsync(channelId, ct), []);

    /// <summary>The OBS profiles, with the active one flagged.</summary>
    [HttpGet("profiles")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsProfileDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfiles(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetProfilesAsync(channelId, ct), []);

    /// <summary>The filters attached to one source (scene or input).</summary>
    [HttpGet("source-filters")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsFilterDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSourceFilters(
        Guid channelId,
        [FromQuery] string sourceName,
        CancellationToken ct
    ) => ObsReadResponse(await control.GetSourceFilterListAsync(channelId, sourceName, ct), []);

    /// <summary>Whether studio mode (preview/program) is currently on.</summary>
    [HttpGet("studio-mode")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsStudioModeStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStudioMode(Guid channelId, CancellationToken ct) =>
        ObsReadResponse(await control.GetStudioModeEnabledAsync(channelId, ct), new(false));

    // The hotkeys that start, stop or pause the stream or the recording are listed only for a person who may press them.
    /// <summary>The hotkey names OBS knows about — the enumeration a hotkey-trigger picker needs.</summary>
    [HttpGet("hotkeys")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<string>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHotkeys(
        Guid channelId,
        [FromServices] IAuthorizationService authorization,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<string>> hotkeys = await control.GetHotkeyListAsync(channelId, ct);
        if (hotkeys.IsFailure || !hotkeys.Value.Any(ObsBroadcastRequests.IsBroadcastHotkey))
            return ObsReadResponse(hotkeys, []);

        AuthorizationResult verdict = await authorization.AuthorizeAsync(
            User,
            ActionAuthorizationPolicy.For(ObsBroadcastRequests.ActionKey)
        );
        if (verdict.Succeeded)
            return ObsReadResponse(hotkeys, []);

        IReadOnlyList<string> allowed =
        [
            .. hotkeys.Value.Where(name => !ObsBroadcastRequests.IsBroadcastHotkey(name)),
        ];
        return ObsReadResponse(Result.Success(allowed), []);
    }

    /// <summary>
    /// Actively probe whether OBS is reachable RIGHT NOW. Unlike the passive state/scenes/inputs reads — which
    /// mask a "not connected yet" as an empty 200 so the page shows its connect prompt, not a 500 (so a 200 there
    /// is not proof of connectivity) — this ATTEMPTS the transport with a harmless <c>GetVersion</c> and reports
    /// the TRUTH: connected, or the real failing code, for the direct socket and the bridge leader alike. Gated at
    /// the Moderator control floor (not the Broadcaster config floor) so a control-only moderator can still tell
    /// whether OBS is live.
    /// </summary>
    [HttpGet("probe")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsProbeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Probe(Guid channelId, CancellationToken ct)
    {
        Result<ObsResponse> result = await control.RequestAsync(
            channelId,
            new("GetVersion", null),
            ct
        );
        ObsProbeDto probe = result.IsSuccess switch
        {
            true => new(Connected: true, ErrorCode: null, Error: null),
            false => new ObsProbeDto(
                Connected: false,
                ErrorCode: result.ErrorCode,
                Error: result.ErrorMessage
            ),
        };
        return Ok(new StatusResponseDto<ObsProbeDto> { Data = probe });
    }

    // A read of OBS state when OBS simply is not reachable (disabled, no socket, no bridge leader) is not a
    // server error — it is the normal "not connected yet" state. Return an empty/disconnected payload at 200 so
    // the dashboard renders its connect prompt cleanly instead of a scary "Internal Server Error"; the
    // connection + bridge-status endpoints already tell the UI it is disconnected. Genuine failures still surface.
    private static readonly string[] ObsUnavailableCodes =
    [
        "OBS_DISABLED",
        "OBS_NOT_CONNECTED",
        "OBS_BRIDGE_OFFLINE",
        "OBS_WRONG_MODE",
        "OBS_ADDRESS_NOT_PUBLIC",
    ];

    private IActionResult ObsReadResponse<T>(Result<T> result, T disconnectedFallback)
    {
        if (
            result is { IsFailure: true, ErrorCode: not null }
            && ObsUnavailableCodes.Contains(result.ErrorCode)
        )
            return Ok(new StatusResponseDto<T> { Data = disconnectedFallback });
        return ResultResponse(result);
    }

    /// <summary>Switch the program scene.</summary>
    [HttpPost("scene")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SwitchScene(
        Guid channelId,
        [FromBody] ObsSceneRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SwitchSceneAsync(channelId, request.Scene, ct));

    /// <summary>
    /// Put the picked overlays into OBS in one call. With placements, each overlay becomes a browser source in the
    /// scene and under the name the person chose. Without them, the older shape makes one nested scene. The overlay
    /// addresses (they carry the secret token) go to OBS only; the response lists each overlay's outcome.
    /// </summary>
    [HttpPost("overlays/install")]
    [RequireAction("obs:control")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<ObsOverlayInstallResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> InstallOverlays(
        Guid channelId,
        [FromBody] ObsOverlayInstallRequest request,
        [FromServices] IObsOverlayInstallService installer,
        CancellationToken ct
    ) =>
        ResultResponse(
            request.Placements switch
            {
                { Count: > 0 } placements => await installer.PlaceAsync(
                    channelId,
                    placements,
                    ResolveOverlayOrigin(),
                    ct
                ),
                _ => await installer.InstallAsync(
                    channelId,
                    request.SceneName,
                    request.OverlayKeys,
                    ResolveOverlayOrigin(),
                    ct
                ),
            }
        );

    /// <summary>
    /// The dashboard's <b>Send to stream</b> button: runs the Studio Mode transition on the person's explicit request
    /// (the bot never does it on its own), then reports whether the source is on stream now.
    /// </summary>
    [HttpPost("overlays/send-to-stream")]
    [RequireAction("obs:control")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<ObsSourceStreamState>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendOverlayToStream(
        Guid channelId,
        [FromBody] ObsSendToStreamRequest request,
        CancellationToken ct
    )
    {
        Result transition = await control.TriggerStudioTransitionAsync(channelId, null, ct);
        if (transition.IsFailure)
            return ResultResponse(transition);
        return ResultResponse(
            await control.IsSourceOnStreamAsync(channelId, request.SourceName, ct)
        );
    }

    /// <summary>
    /// Whether an overlay source is on stream right now, so the dashboard can keep its "not on stream" warning
    /// for as long as it is true.
    /// </summary>
    [HttpGet("overlays/stream-state")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsSourceStreamState>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOverlayStreamState(
        Guid channelId,
        [FromQuery] string sourceName,
        CancellationToken ct
    ) => ResultResponse(await control.IsSourceOnStreamAsync(channelId, sourceName, ct));

    private string ResolveOverlayOrigin()
    {
        string? explicitBase = configuration["OverlayBaseUrl"];
        return string.IsNullOrWhiteSpace(explicitBase) switch
        {
            true => Request.ResolvePublicOrigin(configuration),
            false => explicitBase.TrimEnd('/'),
        };
    }

    /// <summary>Audio mixer — set an input's mute state (obs-control.md §3.1).</summary>
    [HttpPost("inputs/mute")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetInputMute(
        Guid channelId,
        [FromBody] ObsInputMuteRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetInputMuteAsync(channelId, request.InputName, request.Muted, ct)
        );

    /// <summary>Audio mixer — set an input's volume in decibels (obs-control.md §3.1).</summary>
    [HttpPost("inputs/volume")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetInputVolume(
        Guid channelId,
        [FromBody] ObsInputVolumeRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetInputVolumeAsync(
                channelId,
                request.InputName,
                volumeDb: request.VolumeDb,
                volumeMul: null,
                ct
            )
        );

    /// <summary>Audio mixer — set an input's sound delay in milliseconds (obs-control.md §3.1).</summary>
    [HttpPost("inputs/sync-offset")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetInputAudioDelay(
        Guid channelId,
        [FromBody] ObsInputSyncOffsetRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetInputSyncOffsetAsync(
                channelId,
                request.InputName,
                request.SyncOffsetMs,
                ct
            )
        );

    /// <summary>The sound delays saved per scene; a scene that goes live puts its own back.</summary>
    [HttpGet("scene-sound-delays")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsSceneSoundDelayDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetSceneSoundDelays(
        Guid channelId,
        [FromServices] IObsSceneSoundDelayStore delays,
        CancellationToken ct
    ) =>
        Ok(
            new StatusResponseDto<IReadOnlyList<ObsSceneSoundDelayDto>>
            {
                Data = await delays.GetAsync(channelId, ct),
            }
        );

    /// <summary>Saves the sound delay of one source for one scene, in place of an older one.</summary>
    [HttpPut("scene-sound-delays")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveSceneSoundDelay(
        Guid channelId,
        [FromBody] ObsSceneSoundDelayDto delay,
        [FromServices] IObsSceneSoundDelayStore delays,
        CancellationToken ct
    ) => ResultResponse(await delays.SaveAsync(channelId, delay, ct));

    /// <summary>Forgets the sound delay of one source for one scene. OBS itself does not change.</summary>
    [NotDestructive(
        "Takes one source out of one saved JSON list; nothing refers to it, OBS keeps its own delay, and the same button saves it again."
    )]
    [HttpDelete("scene-sound-delays")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgetSceneSoundDelay(
        Guid channelId,
        [FromQuery] string sceneName,
        [FromQuery] string inputName,
        [FromServices] IObsSceneSoundDelayStore delays,
        CancellationToken ct
    ) => ResultResponse(await delays.ForgetAsync(channelId, sceneName, inputName, ct));

    /// <summary>Per-source visibility — hide/show one item within one scene, without touching the
    /// underlying input's mute state or its placement in any other scene.</summary>
    [HttpPost("scene-items/visibility")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetSourceVisibility(
        Guid channelId,
        [FromBody] ObsSourceVisibilityRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetSourceVisibleAsync(
                channelId,
                request.SceneName,
                request.SourceName,
                request.Visible,
                ct
            )
        );

    /// <summary>Show or hide one scene item by its numeric id.</summary>
    [HttpPost("scene-items/enabled")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetSceneItemEnabled(
        Guid channelId,
        [FromBody] ObsSceneItemEnabledRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetSceneItemEnabledAsync(
                channelId,
                request.SceneName,
                request.SceneItemId,
                request.Enabled,
                ct
            )
        );

    /// <summary>Lock or unlock one scene item in the OBS preview.</summary>
    [HttpPost("scene-items/locked")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetSceneItemLocked(
        Guid channelId,
        [FromBody] ObsSceneItemLockedRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetSceneItemLockedAsync(
                channelId,
                request.SceneName,
                request.SceneItemId,
                request.Locked,
                ct
            )
        );

    /// <summary>Set the studio-mode preview scene (distinct from the program scene <c>POST scene</c>
    /// switches) — the scene queued up to become program on the next studio transition.</summary>
    [HttpPost("scene/preview")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetPreviewScene(
        Guid channelId,
        [FromBody] ObsSceneRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetPreviewSceneAsync(channelId, request.Scene, ct));

    /// <summary>Cut the current preview scene to program — requires studio mode to already be on
    /// (<c>POST studio-mode</c>).</summary>
    [HttpPost("studio-mode/transition")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TriggerStudioTransition(
        Guid channelId,
        [FromBody] ObsStudioTransitionRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.TriggerStudioTransitionAsync(channelId, request.DurationMs, ct)
        );

    /// <summary>Make one scene transition the active one.</summary>
    [HttpPost("scene-transitions/current")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCurrentTransition(
        Guid channelId,
        [FromBody] ObsCurrentTransitionRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetCurrentTransitionAsync(channelId, request.TransitionName, ct)
        );

    /// <summary>Load one scene collection in OBS. OBS swaps every scene and source.</summary>
    [HttpPost("scene-collections/current")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCurrentSceneCollection(
        Guid channelId,
        [FromBody] ObsCurrentSceneCollectionRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetSceneCollectionAsync(channelId, request.Name, ct));

    /// <summary>Make one OBS profile the active one (output and stream settings).</summary>
    [HttpPost("profiles/current")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCurrentProfile(
        Guid channelId,
        [FromBody] ObsCurrentProfileRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetProfileAsync(channelId, request.Name, ct));

    /// <summary>Enable/disable one filter on one source (scene or input).</summary>
    [HttpPost("source-filters/enabled")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetFilterEnabled(
        Guid channelId,
        [FromBody] ObsFilterEnabledRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.SetFilterEnabledAsync(
                channelId,
                request.SourceName,
                request.FilterName,
                request.Enabled,
                ct
            )
        );

    /// <summary>Control a media-source input: play/pause/restart/stop/next/previous.</summary>
    [HttpPost("inputs/media")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TriggerMediaAction(
        Guid channelId,
        [FromBody] ObsMediaActionRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.TriggerMediaAsync(channelId, request.InputName, request.Action, ct)
        );

    /// <summary>Reload a browser-source input's page.</summary>
    [HttpPost("inputs/refresh-browser")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshBrowserInput(
        Guid channelId,
        [FromBody] ObsRefreshBrowserRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.RefreshBrowserAsync(channelId, request.InputName, ct));

    /// <summary>Fire a hotkey by name (see <c>GET hotkeys</c> for the enumeration).</summary>
    [HttpPost("hotkeys/trigger")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TriggerHotkey(
        Guid channelId,
        [FromBody] ObsHotkeyTriggerRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.TriggerHotkeyAsync(channelId, request.HotkeyName, ct));

    /// <summary>Capture a still image of one source — the response data URI (e.g.
    /// <c>data:image/png;base64,...</c>) is ready to decode and display, never persisted server-side. Width and
    /// height (8 to 4096) and compression quality (-1 to 100) are optional, for small thumbnails.</summary>
    [HttpPost("source-screenshot")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CaptureScreenshot(
        Guid channelId,
        [FromBody] ObsScreenshotRequest request,
        CancellationToken ct
    ) =>
        IsWithinObsScreenshotRanges(request) switch
        {
            true => ResultResponse(await control.ScreenshotAsync(channelId, request, ct)),
            false => ResultResponse(
                Errors.ValidationFailed(
                    "Width and height must be 8 to 4096, compression quality -1 to 100."
                )
            ),
        };

    // obs-websocket's own limits for GetSourceScreenshot; an unset value passes.
    private static bool IsWithinObsScreenshotRanges(ObsScreenshotRequest request) =>
        request.Width is null or (>= 8 and <= 4096)
        && request.Height is null or (>= 8 and <= 4096)
        && request.CompressionQuality is null or (>= -1 and <= 100);

    /// <summary>Streaming start/stop/toggle (broadcast-impacting).</summary>
    [HttpPost("streaming")]
    [RequireAction("obs:control:broadcast")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStreaming(
        Guid channelId,
        [FromBody] ObsToggleRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetStreamingAsync(channelId, request.Action, ct));

    /// <summary>Recording control (broadcast-impacting).</summary>
    [HttpPost("recording")]
    [RequireAction("obs:control:broadcast")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetRecording(
        Guid channelId,
        [FromBody] ObsRecordRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetRecordingAsync(channelId, request.Action, ct));

    /// <summary>Replay buffer start/stop/toggle — cheap to invoke, but the action name matches this
    /// project's "expensive work" naming convention (S118), so it carries its own write-expensive tier
    /// rather than inheriting the controller default.</summary>
    [HttpPost("replay-buffer")]
    [RequireAction("obs:control")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetReplayBuffer(
        Guid channelId,
        [FromBody] ObsToggleRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetReplayBufferAsync(channelId, request.Action, ct));

    /// <summary>Save the last replay-buffer clip to disk.</summary>
    [HttpPost("replay-buffer/save")]
    [RequireAction("obs:control")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveReplayBuffer(Guid channelId, CancellationToken ct) =>
        ResultResponse(await control.SaveReplayBufferAsync(channelId, ct));

    /// <summary>Virtual camera start/stop/toggle — a local output, not broadcast-impacting.</summary>
    [HttpPost("virtual-cam")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetVirtualCam(
        Guid channelId,
        [FromBody] ObsToggleRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetVirtualCamAsync(channelId, request.Action, ct));

    /// <summary>Turn studio mode (preview/program) on or off — a prerequisite for the studio
    /// transition (<c>TriggerStudioModeTransition</c>) to work at all.</summary>
    [HttpPost("studio-mode")]
    [RequireAction("obs:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStudioMode(
        Guid channelId,
        [FromBody] ObsStudioModeRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.SetStudioModeEnabledAsync(channelId, request.Enabled, ct));

    /// <summary>Raw OBS-WS pass-through (the full surface; broadcast-tier).</summary>
    [HttpPost("request")]
    [RequireAction("obs:control:broadcast")]
    [ProducesResponseType<StatusResponseDto<ObsResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RawRequest(
        Guid channelId,
        [FromBody] ObsRequest request,
        CancellationToken ct
    ) => ResultResponse(await control.RequestAsync(channelId, request, ct));

    /// <summary>Raw OBS-WS request batch (the full surface; broadcast-tier) — a power-user/dev surface,
    /// same gate as the single-request pass-through above.</summary>
    [HttpPost("request/batch")]
    [RequireAction("obs:control:broadcast")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ObsResponse>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RawRequestBatch(
        Guid channelId,
        [FromBody] ObsRequestBatch request,
        CancellationToken ct
    ) => ResultResponse(await control.RequestBatchAsync(channelId, request, ct));

    /// <summary>Third-party OBS plugin vendor request pass-through (broadcast-tier) — the escape hatch
    /// for plugin-defined requests <see cref="RawRequest"/> alone cannot address.</summary>
    [HttpPost("request/vendor")]
    [RequireAction("obs:control:broadcast")]
    [ProducesResponseType<StatusResponseDto<ObsResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CallVendor(
        Guid channelId,
        [FromBody] ObsVendorRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await control.CallVendorAsync(
                channelId,
                request.VendorName,
                request.RequestType,
                request.RequestData,
                ct
            )
        );

    /// <summary>
    /// The channel's OBS connection. <c>view=full</c> (default) is the configuration (defaults when none is
    /// stored yet) and needs <c>obs:config:read</c>; <c>view=status</c> is only the connection state and
    /// needs <c>obs:scene:read</c>, so a moderator's panels can tell whether OBS is on.
    /// </summary>
    [HttpGet("connection")]
    [RequireAction("obs:scene:read")]
    [ProducesResponseType<StatusResponseDto<ObsConnectionDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<StatusResponseDto<ObsConnectionStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConnection(
        Guid channelId,
        [FromServices] IAuthorizationService authorization,
        CancellationToken ct,
        [FromQuery] ObsConnectionView view = ObsConnectionView.Full
    )
    {
        if (view == ObsConnectionView.Full)
        {
            AuthorizationResult verdict = await authorization.AuthorizeAsync(
                User,
                ActionAuthorizationPolicy.For("obs:config:read")
            );
            if (!verdict.Succeeded)
                return Forbid();
        }

        Result<ObsConnectionDto> connection = await connections.GetAsync(channelId, ct);
        if (view == ObsConnectionView.Full || connection.IsFailure)
            return ResultResponse(connection);

        ObsConnectionDto stored = connection.Value;
        return Ok(
            new StatusResponseDto<ObsConnectionStatusDto>
            {
                Data = new(stored.Mode, stored.IsEnabled, stored.LastConnectedAt),
            }
        );
    }

    /// <summary>Create-or-update the OBS connection; the password field is write-only.</summary>
    [HttpPut("connection")]
    [RequireAction("obs:config:write")]
    [ProducesResponseType<StatusResponseDto<ObsConnectionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertConnection(
        Guid channelId,
        [FromBody] UpsertObsConnectionRequest request,
        CancellationToken ct
    ) => ResultResponse(await connections.UpsertAsync(channelId, request, ct));

    /// <summary>The bridge install address: shown in full only when this ask mints it, masked after that.</summary>
    [HttpGet("bridge/setup")]
    [RequireAction("obs:config:write")]
    [ProducesResponseType<StatusResponseDto<ObsBridgeSetupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBridgeSetup(Guid channelId, CancellationToken ct) =>
        ResultResponse(
            await connections.GetBridgeSetupAsync(
                channelId,
                Request.ResolvePublicOrigin(configuration),
                ct
            )
        );

    /// <summary>Rotate the bridge credential and show the new address once; the previous one works for 15 minutes.</summary>
    [HttpPost("bridge/rotate-token")]
    [RequireAction("obs:config:write")]
    [ProducesResponseType<StatusResponseDto<ObsBridgeSetupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RotateBridgeToken(Guid channelId, CancellationToken ct) =>
        ResultResponse(
            await connections.RotateBridgeTokenAsync(
                channelId,
                Request.ResolvePublicOrigin(configuration),
                ct
            )
        );
}
