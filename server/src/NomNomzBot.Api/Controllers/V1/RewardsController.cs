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
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages channel point rewards and redemption fulfillment.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/rewards")]
[Authorize]
[Tags("Rewards")]
public class RewardsController : BaseController
{
    private readonly IRewardService _rewardService;
    private readonly IRedemptionTimerService _redemptionTimers;
    private readonly IApplicationDbContext _db;

    public RewardsController(
        IRewardService rewardService,
        IRedemptionTimerService redemptionTimers,
        IApplicationDbContext db
    )
    {
        _rewardService = rewardService;
        _redemptionTimers = redemptionTimers;
        _db = db;
    }

    // UserId is the Twitch user id; InternalUserId is the User.Id (Guid), or null when no local User row exists —
    // the id the analytics viewer endpoint (.../analytics/viewers/{viewerUserId:guid}) is keyed on, so the
    // community detail panel opened from a leaderboard row can fetch that viewer's engagement stats.
    public record RewardsLeaderboardEntryDto(
        int Rank,
        string UserId,
        Guid? InternalUserId,
        string DisplayName,
        int Points
    );

    private sealed record ChatterTally(string Provider, string UserId, int Count);

    /// <summary>List all channel point rewards, paginated.</summary>
    [RequireAction("reward:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<RewardDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRewards(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<RewardDetail>> result = await _rewardService.ListAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Whether this channel can have channel points (Twitch Affiliate or Partner).</summary>
    [RequireAction("reward:read")]
    [HttpGet("availability")]
    [ProducesResponseType<StatusResponseDto<RewardAvailability>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailability(string channelId, CancellationToken ct)
    {
        Result<RewardAvailability> result = await _rewardService.GetAvailabilityAsync(
            channelId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>The channel-points redemption queue (newest first); pass ?status=unfulfilled for the pending lane.</summary>
    [RequireAction("reward:read")]
    [HttpGet("redemptions")]
    [ProducesResponseType<PaginatedResponse<RedemptionListItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRedemptions(
        string channelId,
        [FromQuery] string? status,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<RedemptionListItem>> result = await _rewardService.ListRedemptionsAsync(
            channelId,
            status,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Mark a queued redemption FULFILLED (Helix), removing it from the pending queue.</summary>
    [RequireAction("reward:redemption:fulfill")]
    [HttpPost("redemptions/{redemptionId}/fulfill")]
    public async Task<IActionResult> FulfillRedemption(
        string channelId,
        string redemptionId,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _rewardService.SetRedemptionStatusAsync(
                channelId,
                redemptionId,
                "FULFILLED",
                null,
                ct
            )
        );

    // ── Redemption countdown timers ("streamer does X for Y") ────────────────

    /// <summary>The channel's redemption countdowns: active (running/paused) first, then recent finished ones.
    /// RemainingSeconds is the live clock-derived value at response time.</summary>
    [RequireAction("reward:read")]
    [HttpGet("redemption-timers")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<RedemptionTimerDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListRedemptionTimers(string channelId, CancellationToken ct)
    {
        Result<IReadOnlyList<RedemptionTimerDto>> result = await _redemptionTimers.ListAsync(
            channelId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<IReadOnlyList<RedemptionTimerDto>> { Data = result.Value });
    }

    /// <summary>Pause a running countdown (the remaining time freezes).</summary>
    [RequireAction("reward:manage")]
    [HttpPost("redemption-timers/{timerId:guid}/pause")]
    public async Task<IActionResult> PauseRedemptionTimer(
        string channelId,
        Guid timerId,
        CancellationToken ct
    ) => ResultResponse(await _redemptionTimers.PauseAsync(channelId, timerId, ct));

    /// <summary>Resume a paused countdown.</summary>
    [RequireAction("reward:manage")]
    [HttpPost("redemption-timers/{timerId:guid}/resume")]
    public async Task<IActionResult> ResumeRedemptionTimer(
        string channelId,
        Guid timerId,
        CancellationToken ct
    ) => ResultResponse(await _redemptionTimers.ResumeAsync(channelId, timerId, ct));

    /// <summary>Finish the countdown now — completes the timer and fulfills the redemption on Twitch.</summary>
    [RequireAction("reward:manage")]
    [HttpPost("redemption-timers/{timerId:guid}/complete")]
    public async Task<IActionResult> CompleteRedemptionTimer(
        string channelId,
        Guid timerId,
        CancellationToken ct
    ) => ResultResponse(await _redemptionTimers.CompleteAsync(channelId, timerId, ct));

    /// <summary>Abandon the countdown without fulfilling — refunding stays a separate call.</summary>
    [RequireAction("reward:manage")]
    [HttpPost("redemption-timers/{timerId:guid}/cancel")]
    public async Task<IActionResult> CancelRedemptionTimer(
        string channelId,
        Guid timerId,
        CancellationToken ct
    ) => ResultResponse(await _redemptionTimers.CancelAsync(channelId, timerId, ct));

    /// <summary>Refund a queued redemption — CANCELED in Helix (the viewer's points are returned).</summary>
    [RequireAction("reward:redemption:refund")]
    [HttpPost("redemptions/{redemptionId}/refund")]
    public async Task<IActionResult> RefundRedemption(
        string channelId,
        string redemptionId,
        CancellationToken ct
    ) =>
        ResultResponse(
            await _rewardService.SetRedemptionStatusAsync(
                channelId,
                redemptionId,
                "CANCELED",
                null,
                ct
            )
        );

    /// <summary>Retrieve a channel point reward by ID.</summary>
    [RequireAction("reward:read")]
    [HttpGet("{rewardId}")]
    [ProducesResponseType<StatusResponseDto<RewardDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReward(
        string channelId,
        string rewardId,
        CancellationToken ct
    )
    {
        Result<RewardDetail> result = await _rewardService.GetAsync(channelId, rewardId, ct);
        return ResultResponse(result);
    }

    /// <summary>Create a new channel point reward.</summary>
    [RequireAction("reward:manage")]
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<RewardDetail>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateReward(
        string channelId,
        [FromBody] CreateRewardRequest request,
        CancellationToken ct
    )
    {
        Result<RewardDetail> result = await _rewardService.CreateAsync(
            channelId,
            request,
            cancellationToken: ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetReward),
            new { channelId, rewardId = result.Value.Id },
            new StatusResponseDto<RewardDetail>
            {
                Data = result.Value,
                Message = "Reward created successfully.",
            }
        );
    }

    /// <summary>Partially update a channel point reward.</summary>
    [RequireAction("reward:manage")]
    [HttpPatch("{rewardId}")]
    [ProducesResponseType<StatusResponseDto<RewardDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PatchReward(
        string channelId,
        string rewardId,
        [FromBody] UpdateRewardRequest request,
        CancellationToken ct
    )
    {
        Result<RewardDetail> result = await _rewardService.UpdateAsync(
            channelId,
            rewardId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<RewardDetail> { Data = result.Value });
    }

    /// <summary>Fully update a channel point reward.</summary>
    [RequireAction("reward:manage")]
    [HttpPut("{rewardId}")]
    [ProducesResponseType<StatusResponseDto<RewardDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateReward(
        string channelId,
        string rewardId,
        [FromBody] UpdateRewardRequest request,
        CancellationToken ct
    )
    {
        // PUT replaces the whole reward: a limit the body leaves out is off, exactly as it has always been
        // (the dashboard sends a blank limit as an absent field). PATCH keeps an absent limit as it is.
        UpdateRewardRequest replacement = request with
        {
            MaxPerStream = request.MaxPerStream ?? 0,
            MaxPerUserPerStream = request.MaxPerUserPerStream ?? 0,
            GlobalCooldownSeconds = request.GlobalCooldownSeconds ?? 0,
        };
        Result<RewardDetail> result = await _rewardService.UpdateAsync(
            channelId,
            rewardId,
            replacement,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<RewardDetail> { Data = result.Value });
    }

    /// <summary>
    /// Real, counted blast radius for deleting this reward (S-CONSEQ). The dashboard MUST call this and
    /// render the result before the delete confirm can proceed.
    /// </summary>
    [RequireAction("reward:manage")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{rewardId}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRewardDeleteBlastRadius(
        string channelId,
        string rewardId,
        CancellationToken ct
    )
    {
        Result<BlastRadiusDto> result = await _rewardService.GetDeleteBlastRadiusAsync(
            channelId,
            rewardId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<BlastRadiusDto> { Data = result.Value });
    }

    /// <summary>Delete a channel point reward. The confirm step calls
    /// <see cref="GetRewardDeleteBlastRadius"/> first and shows the counted dependents before this runs.</summary>
    [RequireAction("reward:manage")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{rewardId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteReward(
        string channelId,
        string rewardId,
        CancellationToken ct
    )
    {
        Result result = await _rewardService.DeleteAsync(channelId, rewardId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>Sync channel point rewards from Twitch Helix.</summary>
    [RequireAction("reward:sync")]
    [HttpPost("sync")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SyncRewards(string channelId, CancellationToken ct)
    {
        Result result = await _rewardService.SyncWithTwitchAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<object> { Message = "Rewards synced with Twitch." });
    }

    /// <summary>Import ALL of the channel's Twitch rewards — including external (non-bot) ones — into the local table.</summary>
    [RequireAction("reward:sync")]
    [HttpPost("import")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportRewards(string channelId, CancellationToken ct)
    {
        Result result = await _rewardService.ImportFromTwitchAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<object> { Message = "Rewards imported from Twitch." });
    }

    /// <summary>Convert an external reward to bot-controlled by recreating an equivalent reward under the bot's client.</summary>
    [RequireAction("reward:sync")]
    [HttpPost("{rewardId}/recreate")]
    [ProducesResponseType<StatusResponseDto<RewardDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RecreateReward(
        string channelId,
        string rewardId,
        CancellationToken ct
    )
    {
        Result<RewardDetail> result = await _rewardService.RecreateUnderBotAsync(
            channelId,
            rewardId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Top-50 chatter leaderboard ranked by message count, with resolved display names.</summary>
    [RequireAction("reward:read")]
    [HttpGet("leaderboard")]
    [ProducesResponseType<StatusResponseDto<List<RewardsLeaderboardEntryDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetLeaderboard(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        HiddenPeople hidden = await _db.HiddenFromBoardsAsync(broadcasterId, ct);

        // GroupBy+Select(new record)+OrderByDescending cannot be translated by the SQLite EF provider
        // — materialize after the GroupBy, then sort in memory.
        List<ChatterTally> topChatters =
        [
            .. (
                await _db
                    .ChatMessages.WrittenByPeople()
                    .Where(m => m.BroadcasterId == broadcasterId)
                    .GroupBy(m => new { m.Provider, m.UserId })
                    .Select(g => new ChatterTally(g.Key.Provider, g.Key.UserId, g.Count()))
                    .ToListAsync(ct)
            )
                .Where(t => !hidden.HasAccount(t.Provider, t.UserId))
                .OrderByDescending(t => t.Count)
                .Take(50),
        ];

        // ChatMessage.UserId holds the Twitch user string id — join on User.TwitchUserId to resolve both the
        // display name and the internal User.Id (the analytics viewer endpoint's key).
        List<string> userIds = [.. topChatters.Select(t => t.UserId)];
        var users = await _db
            .Users.Where(u => userIds.Contains(u.TwitchUserId!))
            .Select(u => new
            {
                u.TwitchUserId,
                u.Id,
                u.DisplayName,
            })
            .ToDictionaryAsync(u => u.TwitchUserId!, ct);

        List<RewardsLeaderboardEntryDto> entries =
        [
            .. topChatters.Select(
                (tally, index) =>
                {
                    users.TryGetValue(tally.UserId, out var user);
                    return new RewardsLeaderboardEntryDto(
                        index + 1,
                        tally.UserId,
                        user?.Id,
                        user?.DisplayName ?? "",
                        tally.Count
                    );
                }
            ),
        ];

        return Ok(new StatusResponseDto<List<RewardsLeaderboardEntryDto>> { Data = entries });
    }
}
