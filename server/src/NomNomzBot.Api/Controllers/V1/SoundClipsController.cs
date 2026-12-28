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
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages audio clips for sound effects and notifications.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/sound-clips")]
[Authorize]
[Tags("Sound")]
public sealed class SoundClipsController : BaseController
{
    private readonly ISoundClipService _service;
    private readonly ISoundClipStore _store;
    private readonly ICurrentUserService _currentUser;
    private readonly ICurrentTenantService _currentTenant;

    public SoundClipsController(
        ISoundClipService service,
        ISoundClipStore store,
        ICurrentUserService currentUser,
        ICurrentTenantService currentTenant
    )
    {
        _service = service;
        _store = store;
        _currentUser = currentUser;
        _currentTenant = currentTenant;
    }

    private bool TryGetIds(out Guid broadcasterId, out Guid userId)
    {
        broadcasterId = _currentTenant.BroadcasterId ?? Guid.Empty;
        if (broadcasterId == Guid.Empty || !Guid.TryParse(_currentUser.UserId, out userId))
        {
            userId = Guid.Empty;
            return false;
        }
        return true;
    }

    // ── GET /sound-clips ─────────────────────────────────────────────────────

    /// <summary>List all sound clips for the channel, paginated.</summary>
    [HttpGet]
    [StreamerSettings]
    [RequireAction("sounds:read")]
    [ProducesResponseType<PaginatedResponse<SoundClipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] PageRequestDto pagination,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<PagedList<SoundClipDto>> result = await _service.ListAsync(
            broadcasterId,
            new(pagination.Page, pagination.Take),
            ct
        );

        if (!result.IsSuccess)
            return BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage });

        PagedList<SoundClipDto> page = result.Value;
        return Ok(
            new PaginatedResponse<SoundClipDto>
            {
                Data = page.Items,
                Total = page.TotalCount,
                HasMore = page.HasNextPage,
            }
        );
    }

    // ── GET /sound-clips/{id} ─────────────────────────────────────────────────

    /// <summary>Retrieve a sound clip by ID.</summary>
    [HttpGet("{id:guid}")]
    [StreamerSettings]
    [RequireAction("sounds:read")]
    [ProducesResponseType<StatusResponseDto<SoundClipDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<SoundClipDto> result = await _service.GetAsync(broadcasterId, id, ct);
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<SoundClipDto> { Data = result.Value }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── POST /sound-clips (multipart upload) ─────────────────────────────────

    /// <summary>Upload a new sound clip (multipart audio file, max 10 MB).</summary>
    [HttpPost]
    [StreamerSettings]
    [RequireAction("sounds:write")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [RequestSizeLimit(11 * 1024 * 1024)] // 11 MB envelope (10 MB content + headers)
    [Consumes("multipart/form-data")]
    [ProducesResponseType<StatusResponseDto<SoundClipDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Upload(
        [FromForm] UploadSoundClipFormModel form,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid userId))
            return Unauthorized();

        if (form.File is null || form.File.Length == 0)
            return BadRequest(new StatusResponseDto<object> { Message = "No file provided." });

        UploadSoundClipRequest request = new(
            form.Name,
            form.DisplayName ?? form.Name,
            form.File.FileName,
            form.File.ContentType,
            form.File.OpenReadStream(),
            form.DefaultVolume,
            form.CooldownSeconds,
            form.MinPermissionLevel,
            form.TriggerWord
        );

        Result<SoundClipDto> result = await _service.UploadAsync(
            broadcasterId,
            userId,
            request,
            ct
        );

        if (!result.IsSuccess)
            return BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage });

        return CreatedAtAction(
            nameof(Get),
            new { id = result.Value.Id },
            new StatusResponseDto<SoundClipDto> { Data = result.Value }
        );
    }

    // ── PUT /sound-clips/{id} ─────────────────────────────────────────────────

    /// <summary>Update sound clip metadata (name, display name, volume).</summary>
    [HttpPut("{id:guid}")]
    [StreamerSettings]
    [RequireAction("sounds:write")]
    [ProducesResponseType<StatusResponseDto<SoundClipDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateSoundClipRequest body,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid userId))
            return Unauthorized();

        Result<SoundClipDto> result = await _service.UpdateAsync(
            broadcasterId,
            id,
            userId,
            body,
            ct
        );

        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<SoundClipDto> { Data = result.Value }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── DELETE /sound-clips/{id} ─────────────────────────────────────────────

    /// <summary>
    /// Real, counted blast radius for deleting this sound clip (S-CONSEQ). The dashboard MUST call this and
    /// render the result before the delete confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{id:guid}/blast-radius")]
    [StreamerSettings]
    [RequireAction("sounds:write")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDeleteBlastRadius(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<BlastRadiusDto> result = await _service.GetDeleteBlastRadiusAsync(
            broadcasterId,
            id,
            ct
        );
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<BlastRadiusDto> { Data = result.Value }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    /// <summary>Delete a sound clip. The confirm step calls
    /// <see cref="GetDeleteBlastRadius"/> first and shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{id:guid}")]
    [StreamerSettings]
    [RequireAction("sounds:write")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid userId))
            return Unauthorized();

        Result result = await _service.DeleteAsync(broadcasterId, id, userId, ct);
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<bool> { Data = true }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── POST /sound-clips/{id}/preview ────────────────────────────────────────

    /// <summary>Play preview of sound clip (for testing before use).</summary>
    [HttpPost("{id:guid}/preview")]
    [StreamerSettings]
    [RequireAction("sounds:write")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Preview(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result result = await _service.PreviewAsync(broadcasterId, id, ct);
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<bool> { Data = true }),
            false => BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── POST /sound-clips/stop ────────────────────────────────────────────────

    /// <summary>
    /// Stop all sound-clip playback on this channel's overlay right now (S-OBS-06). Gated by the same action
    /// key as play/preview. A 409 means no overlay is currently connected — nothing to stop.
    /// </summary>
    [HttpPost("stop")]
    [StreamerSettings]
    [RequireAction("sounds:write")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Stop(CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result result = await _service.StopAsync(broadcasterId, ct);
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<bool> { Data = true }),
            false => Conflict(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── GET /sound-clips/stream/{*storageKey} ────────────────────────────────
    // Serves the clip audio file for overlay playback. Anonymous — the overlay has no JWT;
    // the storage key is opaque and per-broadcaster (no cross-channel disclosure risk).

    /// <summary>Stream the clip's audio file for overlay playback; anonymous, range-request enabled.</summary>
    [HttpGet("stream/{*storageKey}")]
    [AllowAnonymous]
    public async Task<IActionResult> Stream(string storageKey, CancellationToken ct)
    {
        // Prevent path traversal.
        if (storageKey.Contains(".."))
            return BadRequest();

        Result<Stream> result = await _store.OpenAsync(storageKey, ct);
        if (!result.IsSuccess)
            return NotFound();

        string mimeType = GuessMimeFromKey(storageKey);
        return File(result.Value, mimeType, enableRangeProcessing: true);
    }

    private static string GuessMimeFromKey(string key)
    {
        if (key.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            return "audio/mpeg";
        if (key.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            return "audio/ogg";
        if (key.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            return "audio/wav";
        return "application/octet-stream";
    }

    // ── Form model ────────────────────────────────────────────────────────────

    public sealed class UploadSoundClipFormModel
    {
        public string Name { get; set; } = null!;
        public string? DisplayName { get; set; }
        public int DefaultVolume { get; set; } = 80;

        /// <summary>Global per-clip cooldown (seconds) for the chat soundboard trigger; 0 = none.</summary>
        public int CooldownSeconds { get; set; }

        /// <summary>Minimum community-standing ladder level to fire the chat trigger (0 = everyone).</summary>
        /// <summary>The rung NAME the requester must clear, e.g. <c>Moderator</c>.</summary>
        public string MinPermissionLevel { get; set; } = "Everyone";

        /// <summary>Optional bare, prefix-less chat trigger word; blank = no chat trigger.</summary>
        public string? TriggerWord { get; set; }

        public IFormFile? File { get; set; }
    }
}
