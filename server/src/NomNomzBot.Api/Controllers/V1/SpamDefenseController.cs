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
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The channel's spam defence (spam-defense.md §6) — the weights, what the bot may act on, and the log
/// of everything it has decided.
///
/// <para>Values, bounds and resource keys only: the plain-language explanation of what each knob costs
/// lives in the dashboard's i18n, never in the API, because the product ships in English and Dutch.</para>
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels")]
[Tags("Moderation")]
public class SpamDefenseController : BaseController
{
    private readonly ISpamDefenseService _spamDefense;
    private readonly ICurrentUserService _currentUser;
    private readonly ILockdownService _lockdown;
    private readonly IEventBus _eventBus;

    public SpamDefenseController(
        ISpamDefenseService spamDefense,
        ICurrentUserService currentUser,
        ILockdownService lockdown,
        IEventBus eventBus
    )
    {
        _eventBus = eventBus;
        _spamDefense = spamDefense;
        _currentUser = currentUser;
        _lockdown = lockdown;
    }

    /// <summary>
    /// The channel's spam-defence configuration: current values, the metadata to render an editor for
    /// them, and the five guarantees that have no switch. A channel that has never edited anything gets
    /// the shipped defaults with <c>isPinned: false</c>, so the dashboard can show what is a default and
    /// what the operator chose.
    /// </summary>
    [StreamerSettings]
    [HttpGet("{channelId}/spam-defense/policy")]
    [Authorize]
    [RequireAction("spam:policy:read")]
    [ProducesResponseType<StatusResponseDto<SpamDefensePolicyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPolicy(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<SpamDefensePolicyDto>
            {
                Data = await _spamDefense.GetPolicyAsync(tenantId, ct),
            }
        );
    }

    /// <summary>
    /// The platform defaults a channel returns to on Reset to defaults: the same read as the admin defaults
    /// page, open to a channel's own policy managers because the values are what every new channel starts with.
    /// </summary>
    [StreamerSettings]
    [HttpGet("{channelId}/spam-defense/defaults")]
    [Authorize]
    [RequireAction("spam:policy:read")]
    [ProducesResponseType<StatusResponseDto<SpamDefensePolicyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDefaults(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out _))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<SpamDefensePolicyDto>
            {
                Data = await _spamDefense.GetPolicyAsync(
                    SpamDefenseService.PlatformDefaultsScope,
                    ct
                ),
            }
        );
    }

    /// <summary>
    /// Saves the channel's spam-defence settings, creating the row on first edit.
    ///
    /// <para>Ranges are enforced server-side against the same catalogue the editor renders from, and the
    /// exoneration share must stay below the campaign share — otherwise a group on the borderline would
    /// flip between actioning people and reversing it. Failures name the control by resource key so the
    /// dashboard reports them in the operator's own language.</para>
    /// </summary>
    [StreamerSettings]
    [HttpPut("{channelId}/spam-defense/policy")]
    [Authorize]
    [RequireAction("spam:policy:manage")]
    [ProducesResponseType<StatusResponseDto<SpamDefenseSettings>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePolicy(
        string channelId,
        [FromBody] SpamDefenseSettings settings,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        Result<SpamDefenseSettings> result = await _spamDefense.UpdateSettingsAsync(
            tenantId,
            settings,
            ct
        );
        if (result.IsSuccess)
            await PublishChangeAsync(tenantId, "spam-defense", "updated", ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Recorded verdicts, newest first — the review queue, and during dry run the report of what the
    /// system WOULD have done. Reading a week of these is how an operator decides whether to switch
    /// enforcement on at all.
    /// </summary>
    [HttpGet("{channelId}/spam-defense/detections")]
    [Authorize]
    [RequireAction("spam:detections:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<SpamDetectionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetDetections(
        string channelId,
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<IReadOnlyList<SpamDetectionDto>>
            {
                Data = await _spamDefense.GetDetectionsAsync(tenantId, page, pageSize, ct),
            }
        );
    }

    /// <summary>
    /// Correlated cohorts — which groups the bot judged coordinated, which it exonerated, and how many
    /// accounts each one actually touched.
    /// </summary>
    [HttpGet("{channelId}/spam-defense/campaigns")]
    [Authorize]
    [RequireAction("spam:detections:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<SpamCampaignDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetCampaigns(
        string channelId,
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<IReadOnlyList<SpamCampaignDto>>
            {
                Data = await _spamDefense.GetCampaignsAsync(tenantId, page, pageSize, ct),
            }
        );
    }

    /// <summary>Follow-bot blocks, each with the per-account evidence that justified it (SD9).</summary>
    [HttpGet("{channelId}/spam-defense/follow-bot-blocks")]
    [Authorize]
    [RequireAction("spam:detections:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<FollowBotBlockDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetFollowBotBlocks(
        string channelId,
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<IReadOnlyList<FollowBotBlockDto>>
            {
                Data = await _spamDefense.GetFollowBotBlocksAsync(tenantId, page, pageSize, ct),
            }
        );
    }

    /// <summary>
    /// Restores an entire spike batch at once. Bulk by design: a misread viral moment can be hundreds
    /// of accounts, and undoing them one at a time is not a recovery path anybody would use.
    /// </summary>
    [HttpPost("{channelId}/spam-defense/follow-bot-blocks/{batchId}/restore")]
    [Authorize]
    [RequireAction("spam:detections:manage")]
    [ProducesResponseType<StatusResponseDto<FollowBotRestoreDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RestoreFollowBotBatch(
        string channelId,
        string batchId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        if (!GuidUlidCodec.TryDecode(batchId, out Guid batch))
            return BadRequestResponse("Invalid batch id.");
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<FollowBotRestoreDto> result = await _spamDefense.RestoreFollowBotBatchAsync(
            tenantId,
            batch,
            operatorUserId,
            ct
        );
        if (result.IsSuccess)
            await PublishChangeAsync(tenantId, "spam-catches", "restored", ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Marks a verdict wrong. Moderator-level on purpose: this is the correction path, and making it
    /// owner-only would leave moderators watching false positives they cannot fix.
    /// </summary>
    [HttpPost("{channelId}/spam-defense/detections/{detectionId}/overturn")]
    [Authorize]
    [RequireAction("spam:detections:manage")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OverturnDetection(
        string channelId,
        string detectionId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");
        if (!GuidUlidCodec.TryDecode(detectionId, out Guid id))
            return BadRequestResponse("Invalid detection id.");
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result result = await _spamDefense.OverturnDetectionAsync(tenantId, id, operatorUserId, ct);
        if (result.IsSuccess)
            await PublishChangeAsync(tenantId, "spam-catches", "overturned", ct);
        return ResultResponse(result);
    }

    // Another moderator with the page open sees the change at once.
    private Task PublishChangeAsync(
        Guid broadcasterId,
        string domain,
        string action,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = domain,
                Action = action,
            },
            ct
        );

    /// <summary>
    /// Every lockdown window of the channel not yet fully restored: the active ones, and any whose restore
    /// left a control tightened. Empty means the room is back to normal.
    /// </summary>
    [HttpGet("{channelId}/spam-defense/lockdown")]
    [Authorize]
    [RequireAction("spam:lockdown:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<LockdownWindowStatus>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetLockdown(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<IReadOnlyList<LockdownWindowStatus>>
            {
                Data = await _lockdown.GetActiveAsync(tenantId, ct),
            }
        );
    }

    /// <summary>
    /// Tightens the room by hand. The reason is required and stored on the window, so the log can say who
    /// asked for it and why; at least one control must be named, because a lockdown that tightens nothing
    /// would report success while protecting nobody.
    /// </summary>
    [HttpPost("{channelId}/spam-defense/lockdown")]
    [Authorize]
    [RequireAction("spam:lockdown:manage")]
    [ProducesResponseType<StatusResponseDto<LockdownWindowStatus>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EngageLockdown(
        string channelId,
        [FromBody] EngageLockdownRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return ResultResponse(await _lockdown.EngageByHandAsync(tenantId, request, ct));
    }

    /// <summary>Ends the platform's active window now and puts the room back. One click, at any point.</summary>
    [HttpPost("{channelId}/spam-defense/lockdown/end")]
    [Authorize]
    [RequireAction("spam:lockdown:manage")]
    [ProducesResponseType<StatusResponseDto<LockdownWindowStatus>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EndLockdown(
        string channelId,
        [FromBody] EndLockdownRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return ResultResponse(await _lockdown.EndAsync(tenantId, request.Platform, ct));
    }

    /// <summary>Adds the channel's lockdown length to the platform's active window, up to the longest it may last.</summary>
    [HttpPost("{channelId}/spam-defense/lockdown/extend")]
    [Authorize]
    [RequireAction("spam:lockdown:manage")]
    [ProducesResponseType<StatusResponseDto<LockdownWindowStatus>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExtendLockdown(
        string channelId,
        [FromBody] ExtendLockdownRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return ResultResponse(await _lockdown.AddTimeAsync(tenantId, request.Platform, ct));
    }
}
