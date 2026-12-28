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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages a channel's text-to-speech provider, voice, and playback settings, for the dashboard operator configuring chat-triggered TTS.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/tts")]
[Authorize]
[Tags("TTS")]
public class TtsConfigController : BaseController
{
    private readonly ITtsConfigService _ttsConfigService;
    private readonly ITtsLexiconService _ttsLexiconService;
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IWidgetService _widgetService;
    private readonly ITtsDispatchService _ttsDispatchService;
    private readonly ITtsPlaybackControl _playbackControl;

    public TtsConfigController(
        ITtsConfigService ttsConfigService,
        ITtsLexiconService ttsLexiconService,
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IWidgetService widgetService,
        ITtsDispatchService ttsDispatchService,
        ITtsPlaybackControl playbackControl
    )
    {
        _ttsConfigService = ttsConfigService;
        _ttsLexiconService = ttsLexiconService;
        _db = db;
        _currentUser = currentUser;
        _widgetService = widgetService;
        _ttsDispatchService = ttsDispatchService;
        _playbackControl = playbackControl;
    }

    /// <summary>
    /// The channel's TTS source for OBS (widgets-overlays.md §1.2): get-or-creates the system
    /// <c>audio</c> widget (the one Audio page every sound and TTS line plays out of; never a gallery
    /// browse/install) and returns its OBS browser-source URL plus when it last reported running. A fresh
    /// channel gets a working URL on the first call — no widget install required.
    /// </summary>
    [HttpGet("overlay")]
    [StreamerSettings]
    [RequireAction("tts:config:read")]
    [ProducesResponseType<StatusResponseDto<TtsOverlayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOverlay(string channelId, CancellationToken ct)
    {
        Result<WidgetDetail> result = await _widgetService.EnsureSystemWidgetAsync(
            channelId,
            WidgetKeyAliases.Audio,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(
            new StatusResponseDto<TtsOverlayDto>
            {
                Data = new(result.Value.OverlayUrl ?? string.Empty, result.Value.LastRanAt),
            }
        );
    }

    /// <summary>
    /// Fires a real test utterance through the LIVE dispatch pipeline (gate → censor → dispatch →
    /// <c>TtsUtteranceDispatchedEvent</c> → overlay push), so the streamer can prove the OBS browser source
    /// actually plays audio. This is NOT <see cref="TestVoice"/> — that endpoint only synthesizes bytes and
    /// hands them back to the caller and never touches the overlay. Speaks in the channel's default voice (no
    /// triggering viewer) and passes <c>ChannelEventId: null</c>, the same value a standalone chat-triggered
    /// utterance uses — no <c>ChannelEvent</c> is created, so there is genuinely nothing for Replay to
    /// correlate.
    /// </summary>
    [HttpPost("overlay/test")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [StreamerSettings]
    [RequireAction("tts:voice:test")]
    [ProducesResponseType<StatusResponseDto<TtsDispatchOutcome>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TestOverlay(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        TtsSpeakRequest request = new(
            BroadcasterId: broadcasterId,
            RequestedByUserId: Guid.Empty,
            RequestedByTwitchUserId: string.Empty,
            RequestedByDisplayName: string.Empty,
            Text: "This is a test of the text to speech overlay.",
            VoiceIdOverride: null,
            BitsAmount: 0,
            CommunityStanding: "broadcaster",
            SourceMessageId: null,
            StreamId: null,
            ChannelEventId: null,
            AlreadyPaid: true
        );

        Result<TtsDispatchOutcome> result = await _ttsDispatchService.RequestSpeakAsync(
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<TtsDispatchOutcome> { Data = result.Value });
    }

    /// <summary>Skip the utterance currently playing on the overlay and advance to the next queued one.</summary>
    [HttpPost("playback/skip")]
    [StreamerSettings]
    [RequireAction("tts:playback:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> SkipPlayback(string channelId, CancellationToken ct) =>
        SendPlaybackControlAsync(channelId, TtsPlaybackCommands.Skip, ct);

    /// <summary>Stop the current utterance and drop every queued utterance behind it.</summary>
    [HttpPost("playback/clear")]
    [StreamerSettings]
    [RequireAction("tts:playback:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> ClearPlayback(string channelId, CancellationToken ct) =>
        SendPlaybackControlAsync(channelId, TtsPlaybackCommands.Clear, ct);

    /// <summary>Pause the overlay's TTS queue — the current utterance and everything behind it holds.</summary>
    [HttpPost("playback/pause")]
    [StreamerSettings]
    [RequireAction("tts:playback:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> PausePlayback(string channelId, CancellationToken ct) =>
        SendPlaybackControlAsync(channelId, TtsPlaybackCommands.Pause, ct);

    /// <summary>Resume a paused overlay TTS queue.</summary>
    [HttpPost("playback/resume")]
    [StreamerSettings]
    [RequireAction("tts:playback:control")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> ResumePlayback(string channelId, CancellationToken ct) =>
        SendPlaybackControlAsync(channelId, TtsPlaybackCommands.Resume, ct);

    /// <summary>
    /// Pushes a TTS queue command carrying <paramref name="action"/> to the channel's
    /// one audio page. The overlay SDK owns the live playback queue client-side (§ SDK
    /// <c>ttsQueue</c>/<c>playNextTts</c>) — the server has no visibility into what is currently queued or
    /// playing, so this is a fire-and-forget command, not a state mutation the server can verify.
    /// </summary>
    private async Task<IActionResult> SendPlaybackControlAsync(
        string channelId,
        string action,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        await _playbackControl.SendAsync(broadcasterId, action, ct);
        return Ok(new StatusResponseDto<object> { Data = new { action } });
    }

    /// <summary>Get the channel's TTS configuration.</summary>
    [HttpGet("config")]
    [StreamerSettings]
    [RequireAction("tts:config:read")]
    [ProducesResponseType<StatusResponseDto<TtsConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConfig(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsConfigDto> result = await _ttsConfigService.GetConfigAsync(broadcasterId, ct);
        return ResultResponse(result);
    }

    /// <summary>Update the channel's TTS configuration.</summary>
    [HttpPut("config")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateConfig(
        string channelId,
        [FromBody] UpdateTtsConfigDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsConfigDto> result = await _ttsConfigService.UpdateConfigAsync(
            broadcasterId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<TtsConfigDto> { Data = result.Value });
    }

    /// <summary>
    /// The defaults a channel's TTS settings return to on reset — read-only, so the dashboard can show
    /// "current → default" before it writes.
    /// </summary>
    [HttpGet("config/defaults")]
    [StreamerSettings]
    [RequireAction("tts:config:read")]
    [ProducesResponseType<StatusResponseDto<TtsConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConfigDefaults(string channelId, CancellationToken ct)
    {
        Result<TtsConfigDto> result = await _ttsConfigService.GetDefaultConfigAsync(ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// The choices the TTS settings page may offer (providers, modes, standings) and the longest message cap —
    /// the same lists the config update validates against, so the page never lists a value the API refuses.
    /// </summary>
    [HttpGet("config/options")]
    [StreamerSettings]
    [RequireAction("tts:config:read")]
    [ProducesResponseType<StatusResponseDto<TtsConfigOptionsDto>>(StatusCodes.Status200OK)]
    public IActionResult GetConfigOptions(string channelId) =>
        Ok(new StatusResponseDto<TtsConfigOptionsDto> { Data = TtsConfigOptionsDto.Current() });

    /// <summary>
    /// Reset the channel's TTS settings to the defaults and return the resulting config. Leaves the BYOK keys,
    /// the default voice, the pronunciation lexicon, and per-viewer voice assignments untouched.
    /// </summary>
    [NotDestructive(
        "Resets the settings columns of the channel's one TtsConfig row in place - the row, BYOK keys, default voice, lexicon and per-viewer voice rows are never removed; no entity carries a TtsConfigId FK."
    )]
    [HttpPost("config/reset")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetConfig(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsConfigDto> result = await _ttsConfigService.ResetConfigAsync(broadcasterId, ct);
        return ResultResponse(result);
    }

    /// <summary>Store a BYOK provider API key (azure | elevenlabs). Vault-encrypted at rest; never echoed back.</summary>
    [HttpPut("config/byok/{provider}")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetByokKey(
        string channelId,
        string provider,
        [FromBody] SetTtsByokKeyDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsConfigDto> result = await _ttsConfigService.SetByokKeyAsync(
            broadcasterId,
            provider,
            request,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Remove a stored BYOK key so the provider falls back to the operator/app configuration.</summary>
    [NotDestructive(
        "Clears one stored BYOK provider key on the channel TTS config; no rows are deleted and it can be re-entered."
    )]
    [HttpDelete("config/byok/{provider}")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearByokKey(
        string channelId,
        string provider,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsConfigDto> result = await _ttsConfigService.ClearByokKeyAsync(
            broadcasterId,
            provider,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// Search the voice catalogue: free-text <c>q</c> matches name/display-name/description/tags; <c>locale</c>,
    /// <c>gender</c>, <c>provider</c>, and <c>accent</c> are equality filters. Paged (default 50). Backs the
    /// dashboard voice picker so a channel can browse thousands of voices instead of one flat list.
    /// </summary>
    [HttpGet("voices")]
    [StreamerSettings]
    [RequireAction("tts:voice:read")]
    [ProducesResponseType<PaginatedResponse<TtsVoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVoices(
        string channelId,
        [FromQuery] string? q = null,
        [FromQuery] string? locale = null,
        [FromQuery] string? gender = null,
        [FromQuery] string? provider = null,
        [FromQuery] string? accent = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default
    )
    {
        Result<PagedList<TtsVoiceDto>> result = await _ttsConfigService.SearchVoicesAsync(
            new(q, locale, gender, provider, accent, page, pageSize),
            ct
        );
        return VoicePage(result);
    }

    private IActionResult VoicePage(Result<PagedList<TtsVoiceDto>> result)
    {
        if (result.IsFailure)
            return ResultResponse(result);

        PagedList<TtsVoiceDto> paged = result.Value;
        return Ok(
            new PaginatedResponse<TtsVoiceDto>
            {
                Data = paged.Items,
                NextPage = paged.HasNextPage ? paged.Page + 1 : null,
                HasMore = paged.HasNextPage,
            }
        );
    }

    /// <summary>Generate a short test TTS clip to preview a voice.</summary>
    [HttpPost("test")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [StreamerSettings]
    [RequireAction("tts:voice:test")]
    [ProducesResponseType<StatusResponseDto<TtsTestResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TestVoice(
        string channelId,
        [FromBody] TtsTestRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsTestResultDto> result = await _ttsConfigService.TestVoiceAsync(
            broadcasterId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<TtsTestResultDto> { Data = result.Value });
    }

    // ── Pronunciation lexicon (tts.md) — per-channel phrase → spoken-replacement rules ──────────────
    // Reuses the config action keys: reading the rules is a config read, changing them is a config write.

    /// <summary>All pronunciation rules for the channel (phrase → what TTS speaks instead).</summary>
    [HttpGet("lexicon")]
    [StreamerSettings]
    [RequireAction("tts:config:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TtsLexiconEntryDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetLexicon(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<IReadOnlyList<TtsLexiconEntryDto>> result = await _ttsLexiconService.ListAsync(
            broadcasterId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Add a pronunciation rule. A duplicate (phrase, match kind) is refused with 409-style ALREADY_EXISTS.</summary>
    [HttpPost("lexicon")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsLexiconEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateLexiconEntry(
        string channelId,
        [FromBody] UpsertTtsLexiconEntryDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsLexiconEntryDto> result = await _ttsLexiconService.CreateAsync(
            broadcasterId,
            request,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Rewrite a pronunciation rule (phrase, replacement, and match kind).</summary>
    [HttpPut("lexicon/{entryId}")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsLexiconEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateLexiconEntry(
        string channelId,
        string entryId,
        [FromBody] UpsertTtsLexiconEntryDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!GuidUlidCodec.TryDecode(entryId, out Guid id))
            return BadRequestResponse("Invalid lexicon entry id.");
        Result<TtsLexiconEntryDto> result = await _ttsLexiconService.UpdateAsync(
            broadcasterId,
            id,
            request,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Remove a pronunciation rule.</summary>
    [NotDestructive("Deletes one TTS lexicon entry; no entity carries a lexicon-entry FK.")]
    [HttpDelete("lexicon/{entryId}")]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteLexiconEntry(
        string channelId,
        string entryId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!GuidUlidCodec.TryDecode(entryId, out Guid id))
            return BadRequestResponse("Invalid lexicon entry id.");
        Result result = await _ttsLexiconService.DeleteAsync(broadcasterId, id, ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Bulk-import per-viewer voice assignments (≤500 rows) — the migration surface for another bot's
    /// user→voice table. Unknown Twitch users and uncatalogued voices come back as skipped rows with a
    /// reason. With <c>?createMissing=true</c>, an unknown Twitch user whose row carries a username is
    /// created as a bare viewer User first (the chat-ingest identity seam) so their legacy voice lands;
    /// without it nothing is ever created for them.
    /// </summary>
    [HttpPost("voices/assignments/import")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [StreamerSettings]
    [RequireAction("tts:config:write")]
    [ProducesResponseType<StatusResponseDto<TtsVoiceImportResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportVoiceAssignments(
        string channelId,
        [FromBody] List<TtsVoiceAssignmentRowDto> request,
        CancellationToken ct,
        [FromQuery] bool createMissing = false
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<TtsVoiceImportResultDto> result =
            await _ttsConfigService.ImportUserVoiceAssignmentsAsync(
                broadcasterId,
                request,
                createMissing,
                ct
            );
        return ResultResponse(result);
    }

    /// <summary>Get a viewer's assigned TTS voice (404 when they use the channel default).</summary>
    [HttpGet("users/{userId}/voice")]
    [StreamerSettings]
    [RequireAction("tts:voice:read")]
    [ProducesResponseType<StatusResponseDto<UserTtsVoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserVoice(
        string channelId,
        string userId,
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<UserTtsVoiceDto> result = await _ttsConfigService.GetUserVoiceAsync(
            broadcasterId,
            platform,
            userId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Assign a specific TTS voice to a viewer.</summary>
    [HttpPut("users/{userId}/voice")]
    [StreamerSettings]
    [RequireAction("tts:uservoice:write")]
    [ProducesResponseType<StatusResponseDto<UserTtsVoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetUserVoice(
        string channelId,
        string userId,
        [FromBody] SetUserVoiceDto request,
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result<UserTtsVoiceDto> result = await _ttsConfigService.SetUserVoiceAsync(
            broadcasterId,
            platform,
            userId,
            request,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Remove a viewer's voice assignment so they fall back to the channel default.</summary>
    [NotDestructive(
        "Deletes one UserTtsVoice row; no entity carries a UserTtsVoiceId FK and the voice falls back to the channel default."
    )]
    [HttpDelete("users/{userId}/voice")]
    [StreamerSettings]
    [RequireAction("tts:uservoice:write")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearUserVoice(
        string channelId,
        string userId,
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        Result result = await _ttsConfigService.ClearUserVoiceAsync(
            broadcasterId,
            platform,
            userId,
            ct
        );
        return ResultResponse(result);
    }

    // ── Viewer self-service (the caller's OWN voice) ───────────────────────────
    // Self-scoped: [Authorize] only, no [RequireAction] — a viewer manages only their own voice. The service
    // enforces the channel's ViewerVoiceSelfServiceEnabled toggle (FEATURE_DISABLED → 403). The caller is a
    // dashboard User (JWT sub = internal User.Id), but a per-viewer voice keys on the PLATFORM external id the
    // dispatch resolver reads, so we map User.Id → the caller's identity under THIS channel's provider first.

    /// <summary>Search the voices a viewer may pick from for themselves on this channel (toggle-gated).</summary>
    [HttpGet("me/voices")]
    [ProducesResponseType<PaginatedResponse<TtsVoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOwnVoices(
        string channelId,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<PagedList<TtsVoiceDto>> result = await _ttsConfigService.SearchOwnVoicesAsync(
            broadcasterId,
            new(q, Page: page, PageSize: pageSize),
            ct
        );
        return VoicePage(result);
    }

    /// <summary>Get the caller's own assigned voice for this channel (Data is null when they use the channel default).</summary>
    [HttpGet("me/voice")]
    [ProducesResponseType<StatusResponseDto<UserTtsVoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOwnVoice(string channelId, CancellationToken ct)
    {
        CallerVoice caller = await ResolveCallerAsync(channelId, ct);
        if (caller.Error is not null)
            return caller.Error;

        Result<UserTtsVoiceDto?> result = await _ttsConfigService.GetOwnVoiceAsync(
            caller.BroadcasterId,
            caller.Platform!,
            caller.ExternalUserId!,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<UserTtsVoiceDto?> { Data = result.Value });
    }

    /// <summary>Pick the caller's own voice for this channel (toggle-gated; the voice must be one the channel can synthesize).</summary>
    [HttpPut("me/voice")]
    [ProducesResponseType<StatusResponseDto<UserTtsVoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetOwnVoice(
        string channelId,
        [FromBody] SetUserVoiceDto request,
        CancellationToken ct
    )
    {
        CallerVoice caller = await ResolveCallerAsync(channelId, ct);
        if (caller.Error is not null)
            return caller.Error;

        Result<UserTtsVoiceDto> result = await _ttsConfigService.SetOwnVoiceAsync(
            caller.BroadcasterId,
            caller.Platform!,
            caller.ExternalUserId!,
            request,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Reset the caller's own voice back to the channel default (toggle-gated).</summary>
    [NotDestructive(
        "Deletes the caller's own UserTtsVoice row; no entity carries a UserTtsVoiceId FK and the voice falls back to the channel default."
    )]
    [HttpDelete("me/voice")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearOwnVoice(string channelId, CancellationToken ct)
    {
        CallerVoice caller = await ResolveCallerAsync(channelId, ct);
        if (caller.Error is not null)
            return caller.Error;

        Result result = await _ttsConfigService.ClearOwnVoiceAsync(
            caller.BroadcasterId,
            caller.Platform!,
            caller.ExternalUserId!,
            ct
        );
        return ResultResponse(result);
    }

    // Resolves the authenticated caller to their platform external id ON THIS CHANNEL'S provider — the id the TTS
    // dispatch resolver keys a per-viewer voice on. A caller with no linked identity under the channel's provider
    // has never spoken on this platform, so the self-service routes 404 ("connect your <provider> account") rather
    // than writing a voice row against an id that will never be dispatched.
    private async Task<CallerVoice> ResolveCallerAsync(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return CallerVoice.Fail(BadRequestResponse("Invalid channel id."));

        if (!Guid.TryParse(_currentUser.UserId, out Guid callerUserId))
            return CallerVoice.Fail(UnauthenticatedResponse());

        string? provider = await _db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => c.Provider)
            .FirstOrDefaultAsync(ct);
        if (provider is null)
            return CallerVoice.Fail(NotFoundResponse("Channel not found."));

        string? externalUserId = await _db
            .UserIdentities.Where(i => i.UserId == callerUserId && i.Provider == provider)
            .Select(i => i.ProviderUserId)
            .FirstOrDefaultAsync(ct);
        if (externalUserId is null)
            return CallerVoice.Fail(
                NotFoundResponse($"Connect your {provider} account to pick a voice.")
            );

        return CallerVoice.Ok(broadcasterId, provider, externalUserId);
    }

    // The outcome of resolving the caller to their on-provider external id: either the ids to act on, or the
    // short-circuit error response to return unchanged.
    private readonly record struct CallerVoice(
        Guid BroadcasterId,
        string? Platform,
        string? ExternalUserId,
        IActionResult? Error
    )
    {
        public static CallerVoice Ok(Guid broadcasterId, string platform, string externalUserId) =>
            new(broadcasterId, platform, externalUserId, null);

        public static CallerVoice Fail(IActionResult error) => new(default, null, null, error);
    }
}
