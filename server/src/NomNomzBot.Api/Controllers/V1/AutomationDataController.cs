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
using NomNomzBot.Api.Authentication;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The automation data plane (automation-api.md §4.1) — the surface third-party tools call with a
/// channel's API token (<c>Authorization: Bearer nnzb_ak_…</c>), NOT a dashboard JWT. Scopes and the
/// per-token rate limits are enforced in the command service; a limited call answers 429 with
/// <c>Retry-After</c>. No Gate-2 here by design — the token's own scopes are the authorization.
/// </summary>
[ApiVersionNeutral]
[Route("automation/v1")]
[Authorize(AuthenticationSchemes = ApiTokenAuthenticationHandler.SchemeName)]
[Tags("Automation data plane")]
public class AutomationDataController(
    IAutomationCommandService commands,
    IAutomationStepOptionService stepOptions,
    IAutomationPairingService pairing,
    IAutomationApiTokenService tokens,
    IAutomationHistoryService history,
    IConfiguration configuration
) : BaseController
{
    /// <summary>
    /// Redeem a device pairing code (stream-deck.md §4). The DEVICE has no credential yet — the code
    /// IS the credential — so this is the one anonymous data-plane action; it is single-use and
    /// brute-force guarded per caller AND globally, and a successful redeem returns the one-time
    /// automation token secret plus the backend URL the device should connect back to.
    /// </summary>
    [HttpPost("pair")]
    [AllowAnonymous]
    [ProducesResponseType<StatusResponseDto<PairingRedemptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RedeemPairing(
        [FromBody] RedeemPairingCodeRequest request,
        CancellationToken ct
    )
    {
        string clientKey = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        Result<PairingRedemptionDto> result = await pairing.RedeemCodeAsync(
            request.Code,
            clientKey,
            Request.ResolvePublicOrigin(configuration),
            ct
        );
        SetRetryAfter(result.ErrorCode, result.ErrorDetail);
        return ResultResponse(result);
    }

    /// <summary>
    /// Device-initiated pairing, step 1 (stream-deck.md D9): the DEVICE calls this itself, no dashboard
    /// interaction required — mirrors the Twitch device-code login this project already uses for bot
    /// auth. Returns an opaque device code to poll plus a short user code + verification URL an
    /// operator opens in any logged-in browser to approve.
    /// </summary>
    [HttpPost("pair/device/init")]
    [AllowAnonymous]
    [ProducesResponseType<StatusResponseDto<DeviceInitDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> InitDevicePairing(
        [FromBody] DeviceInitRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(
            await pairing.InitDeviceAsync(
                request.Device,
                Request.ResolvePublicOrigin(configuration),
                request.Scopes,
                ct
            )
        );

    /// <summary>
    /// Device-initiated pairing, step 3: the device polls by its own device code until an operator
    /// approves it (step 2, <see cref="AutomationPairingController.ApproveDevice"/>). <c>deviceCode</c>
    /// is 256 bits of entropy — no brute-force guard needed the way the short human user code has one.
    /// </summary>
    [HttpPost("pair/device/poll")]
    [AllowAnonymous]
    [ProducesResponseType<StatusResponseDto<DevicePollDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PollDevicePairing(
        [FromBody] AutomationDevicePollRequest request,
        CancellationToken ct
    ) => ResultResponse(await pairing.PollDeviceAsync(request.DeviceCode, ct));

    /// <summary>Broadcaster + instance summary (scope <c>read</c>).</summary>
    [HttpGet("info")]
    [ProducesResponseType<StatusResponseDto<AutomationInfo>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInfo(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetInfoAsync(principal, ct));
    }

    /// <summary>Invocable pipelines (scope <c>read</c>; honors the token's allowlist).</summary>
    [HttpGet("pipelines")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationPipelineRef>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListPipelines(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.ListPipelinesAsync(principal, ct));
    }

    /// <summary>The steps this key can run right now, by group, with their fields (scope <c>read</c>).</summary>
    [HttpGet("steps")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<PipelineActionDescriptorDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListSteps(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.ListStepsAsync(principal, ct));
    }

    /// <summary>
    /// The choices of a step field (scope <c>read</c>): <c>kind</c> is the field's <c>optionsFrom</c>. Only for a
    /// step this key can run right now, and always from the streamer's main channel. Search, paging,
    /// <c>value</c> and <c>context</c> work as in <see cref="PipelineOptionsController.GetOptions"/>.
    /// </summary>
    [HttpGet("steps/options/{kind}")]
    [ProducesResponseType<StatusResponseDto<PipelineOptionListResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListStepOptions(
        string kind,
        [FromQuery] PageRequestDto request,
        [FromQuery] string? value,
        [FromQuery] List<string>? context,
        CancellationToken ct
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(
            await stepOptions.ListAsync(
                principal,
                kind,
                PipelineOptionRequest.Read(Request, request, value, context),
                ct
            )
        );
    }

    /// <summary>The channel's enabled chat commands (scope <c>read</c>).</summary>
    [HttpGet("commands")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationCommandRef>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListCommands(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.ListCommandsAsync(principal, ct));
    }

    /// <summary>Past events for the paired channel (scope <c>events</c>), oldest first.</summary>
    [HttpGet("events/history")]
    [ProducesResponseType<StatusResponseDto<AutomationHistoryPage>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEventHistory(
        [FromQuery] DateTimeOffset from,
        [FromQuery] DateTimeOffset to,
        [FromQuery] string? cursor = null,
        [FromQuery] int pageSize = 500,
        CancellationToken ct = default
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await history.ReadAsync(principal, from, to, cursor, pageSize, ct));
    }

    /// <summary>
    /// Start a pipeline, command or step (scope <c>invoke</c> + allowlist). It answers at once; with
    /// <c>waitForOutcome</c> it waits up to 5 seconds and says how the run ended.
    /// </summary>
    [HttpPost("invoke")]
    [ProducesResponseType<StatusResponseDto<AutomationInvokeResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Invoke(
        [FromBody] AutomationInvokeRequest request,
        CancellationToken ct
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.InvokePipelineAsync(principal, request, ct));
    }

    /// <summary>Send a chat message / reply / whisper as the bot (scope <c>chat</c>).</summary>
    [HttpPost("chat")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendChat(
        [FromBody] AutomationChatRequest request,
        CancellationToken ct
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        Result result = await commands.SendChatAsync(principal, request, ct);
        SetRetryAfter(result.ErrorCode, result.ErrorDetail);
        return ResultResponse(result);
    }

    /// <summary>
    /// Self-refresh the presented token's secret (stream-deck.md D8) — no scope requirement, the
    /// presented token IS the credential being refreshed. Called proactively by a paired device (a
    /// Stream Deck plugin) before its 30-day <c>ExpiresAt</c> lapses.
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType<StatusResponseDto<IssuedAutomationTokenDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return ResultResponse(
            await tokens.RefreshSelfAsync(principal.BroadcasterId, principal.TokenId, ct)
        );
    }

    /// <summary>Current playback state (scope <c>read</c>) — music-automation-controls.md §4.</summary>
    [HttpGet("music/now-playing")]
    [ProducesResponseType<StatusResponseDto<AutomationNowPlayingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNowPlaying(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetNowPlayingAsync(principal, ct));
    }

    /// <summary>The broadcaster's playback devices on the active music provider (scope <c>read</c>).</summary>
    [HttpGet("music/devices")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationDeviceDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetMusicDevices(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetDevicesAsync(principal, ct));
    }

    /// <summary>The broadcaster's playlists on the active music provider (scope <c>read</c>), paged.</summary>
    [HttpGet("music/playlists")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationPlaylistDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetMusicPlaylists(
        [FromQuery] int limit,
        [FromQuery] int offset,
        CancellationToken ct
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(
            await commands.GetPlaylistsAsync(
                principal,
                limit is > 0 and <= 50 ? limit : 20,
                Math.Max(0, offset),
                ct
            )
        );
    }

    /// <summary>The channel's OBS scenes (scope <c>read</c>) — Stream Deck property-inspector picker
    /// (S-STREAMDECK-OBS-REMAINDER), mirroring <see cref="ObsController.GetScenes"/>.</summary>
    [HttpGet("obs/scenes")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationObsSceneDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetObsScenes(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetObsScenesAsync(principal, ct));
    }

    /// <summary>The channel's OBS inputs (scope <c>read</c>) — Stream Deck property-inspector picker
    /// (S-STREAMDECK-OBS-REMAINDER), mirroring <see cref="ObsController.GetInputs"/>.</summary>
    [HttpGet("obs/inputs")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationObsInputDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetObsInputs(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetObsInputsAsync(principal, ct));
    }

    /// <summary>The items placed in one OBS scene (scope <c>read</c>) — Stream Deck property-inspector
    /// picker (S-STREAMDECK-OBS-REMAINDER), mirroring <see cref="ObsController.GetSceneItems"/>.</summary>
    [HttpGet("obs/scene-items")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationObsSceneItemDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetObsSceneItems(
        [FromQuery] string sceneName,
        CancellationToken ct
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetObsSceneItemsAsync(principal, sceneName, ct));
    }

    /// <summary>The OBS scene transitions (scope <c>read</c>) — Stream Deck property-inspector picker
    /// (S-STREAMDECK-OBS-REMAINDER), mirroring <see cref="ObsController.GetSceneTransitions"/>.</summary>
    [HttpGet("obs/scene-transitions")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationObsTransitionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetObsSceneTransitions(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetObsSceneTransitionsAsync(principal, ct));
    }

    /// <summary>The filters attached to one OBS source (scope <c>read</c>) — Stream Deck
    /// property-inspector picker (S-STREAMDECK-OBS-REMAINDER), mirroring
    /// <see cref="ObsController.GetSourceFilters"/>.</summary>
    [HttpGet("obs/source-filters")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<AutomationObsFilterDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetObsSourceFilters(
        [FromQuery] string sourceName,
        CancellationToken ct
    )
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetObsSourceFiltersAsync(principal, sourceName, ct));
    }

    /// <summary>Live streaming/recording state (scope <c>read</c>) — the seed read a Stream Deck tile
    /// makes right after connecting, before the first <c>obs.streaming.changed</c>/
    /// <c>obs.recording.changed</c> push arrives (S-STREAMDECK-OBS-REMAINDER), mirroring
    /// <see cref="GetNowPlaying"/>'s seed-read role for the music tiles.</summary>
    [HttpGet("obs/state")]
    [ProducesResponseType<StatusResponseDto<AutomationObsStateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetObsState(CancellationToken ct)
    {
        if (Principal is not { } principal)
            return UnauthenticatedResponse();
        return WithRetryAfter(await commands.GetObsStateAsync(principal, ct));
    }

    /// <summary>The principal the authentication handler parked for this request.</summary>
    private AutomationPrincipal? Principal =>
        HttpContext.Items[typeof(AutomationPrincipal)] as AutomationPrincipal;

    private IActionResult WithRetryAfter<T>(Result<T> result)
    {
        SetRetryAfter(result.ErrorCode, result.ErrorDetail);
        return ResultResponse(result);
    }

    /// <summary>§4.1: a rate-limit denial answers 429 WITH <c>Retry-After</c> (seconds ride the error detail).</summary>
    private void SetRetryAfter(string? errorCode, string? errorDetail)
    {
        if (errorCode == "RATE_LIMITED" && errorDetail is not null)
            Response.Headers.RetryAfter = errorDetail;
    }
}
