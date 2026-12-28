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

using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.AutomationApi.Services;

/// <summary>
/// The data-plane command surface (automation-api.md §3/§4.1). Every method enforces the principal's
/// scopes (and the invoke allowlist) plus the per-token rate limit BEFORE acting — a denied call has
/// no side effect.
/// </summary>
public interface IAutomationCommandService
{
    /// <summary>
    /// Starts one run in the background, attributed to the token (scope <c>invoke</c> + allowlist). The answer
    /// comes at once, or with <see cref="AutomationInvokeRequest.WaitForOutcome"/> when the run or the wait ends.
    /// </summary>
    Task<Result<AutomationInvokeResult>> InvokePipelineAsync(
        AutomationPrincipal principal,
        AutomationInvokeRequest request,
        CancellationToken ct = default
    );

    /// <summary>The pipelines the token may see (scope <c>read</c>) — enabled ones, honoring the allowlist.</summary>
    Task<Result<IReadOnlyList<AutomationPipelineRef>>> ListPipelinesAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The steps this key can run right now, with their fields (scope <c>read</c>). Empty without <c>invoke</c>.</summary>
    Task<Result<IReadOnlyList<PipelineActionDescriptorDto>>> ListStepsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The channel's enabled chat commands (scope <c>read</c>).</summary>
    Task<Result<IReadOnlyList<AutomationCommandRef>>> ListCommandsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>Broadcaster + instance summary (scope <c>read</c>).</summary>
    Task<Result<AutomationInfo>> GetInfoAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>Send a message / reply / whisper as the bot (scope <c>chat</c>).</summary>
    Task<Result> SendChatAsync(
        AutomationPrincipal principal,
        AutomationChatRequest request,
        CancellationToken ct = default
    );

    /// <summary>Current playback state (scope <c>read</c>) — music-automation-controls.md §3.2. Shares
    /// its projection with <c>song.changed</c> so the REST read and the event payload never drift.</summary>
    Task<Result<AutomationNowPlayingDto>> GetNowPlayingAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The broadcaster's playback devices on the active music provider (scope <c>read</c>).</summary>
    Task<Result<IReadOnlyList<AutomationDeviceDto>>> GetDevicesAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The broadcaster's playlists on the active music provider (scope <c>read</c>), paged.</summary>
    Task<Result<IReadOnlyList<AutomationPlaylistDto>>> GetPlaylistsAsync(
        AutomationPrincipal principal,
        int limit = 20,
        int offset = 0,
        CancellationToken ct = default
    );

    /// <summary>The channel's OBS scenes (scope <c>read</c>), for a Stream Deck property-inspector
    /// picker (S-STREAMDECK-OBS-REMAINDER) — fails with the same <c>OBS_*</c> codes as the dashboard's
    /// own <c>GET .../obs/scenes</c> when OBS isn't connected.</summary>
    Task<Result<IReadOnlyList<AutomationObsSceneDto>>> GetObsScenesAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The channel's OBS inputs (scope <c>read</c>), for a Stream Deck property-inspector
    /// picker (S-STREAMDECK-OBS-REMAINDER).</summary>
    Task<Result<IReadOnlyList<AutomationObsInputDto>>> GetObsInputsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The items placed in one OBS scene (scope <c>read</c>), for the <c>obs_set_source</c>
    /// Stream Deck picker (S-STREAMDECK-OBS-REMAINDER) — mirrors <c>GET .../obs/scene-items</c>.</summary>
    Task<Result<IReadOnlyList<AutomationObsSceneItemDto>>> GetObsSceneItemsAsync(
        AutomationPrincipal principal,
        string sceneName,
        CancellationToken ct = default
    );

    /// <summary>The OBS scene transitions (scope <c>read</c>), for the <c>obs_transition</c> Stream
    /// Deck picker (S-STREAMDECK-OBS-REMAINDER) — mirrors <c>GET .../obs/scene-transitions</c>.</summary>
    Task<Result<IReadOnlyList<AutomationObsTransitionDto>>> GetObsSceneTransitionsAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );

    /// <summary>The filters attached to one OBS source (scope <c>read</c>), for the <c>obs_filter</c>
    /// Stream Deck picker (S-STREAMDECK-OBS-REMAINDER) — mirrors <c>GET .../obs/source-filters</c>.</summary>
    Task<Result<IReadOnlyList<AutomationObsFilterDto>>> GetObsSourceFiltersAsync(
        AutomationPrincipal principal,
        string sourceName,
        CancellationToken ct = default
    );

    /// <summary>Live streaming/recording state (scope <c>read</c>) — the seed read a Stream Deck key
    /// makes right after connecting, before the first <c>obs.streaming.changed</c>/
    /// <c>obs.recording.changed</c> push arrives (S-STREAMDECK-OBS-REMAINDER). Mirrors
    /// <see cref="GetNowPlayingAsync"/>'s seed-read role for the music tiles.</summary>
    Task<Result<AutomationObsStateDto>> GetObsStateAsync(
        AutomationPrincipal principal,
        CancellationToken ct = default
    );
}
