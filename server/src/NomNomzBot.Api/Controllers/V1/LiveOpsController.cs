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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Raids;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages live stream operations: polls, predictions, raids, commercials, and clips.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/live-ops")]
[Authorize]
[Tags("LiveOps")]
public class LiveOpsController : BaseController
{
    private readonly ITwitchPollsApi _polls;
    private readonly ITwitchPredictionsApi _predictions;
    private readonly ITwitchRaidsApi _raids;
    private readonly ITwitchAdsApi _ads;
    private readonly ITwitchClipsApi _clips;
    private readonly ITwitchScheduleApi _schedule;
    private readonly ITwitchStreamsApi _streams;
    private readonly IChannelService _channels;
    private readonly IRaidScoringRulesStore _raidRules;
    private readonly ITtsProfanityCensor _censor;

    public LiveOpsController(
        ITwitchPollsApi polls,
        ITwitchPredictionsApi predictions,
        ITwitchRaidsApi raids,
        ITwitchAdsApi ads,
        ITwitchClipsApi clips,
        ITwitchScheduleApi schedule,
        ITwitchStreamsApi streams,
        IChannelService channels,
        IRaidScoringRulesStore raidRules,
        ITtsProfanityCensor censor
    )
    {
        _polls = polls;
        _predictions = predictions;
        _raids = raids;
        _ads = ads;
        _clips = clips;
        _schedule = schedule;
        _streams = streams;
        _channels = channels;
        _raidRules = raidRules;
        _censor = censor;
    }

    private const string FlaggedTextMessage =
        "The title or an option contains a word the text filter blocks. Change the wording and try again.";

    private const string FlaggedSegmentTitleMessage =
        "The segment title contains a word the text filter blocks. Change the wording and try again.";

    private const string FlaggedMarkerDescriptionMessage =
        "The marker description contains a word the text filter blocks. Change the wording and try again.";

    /// <summary>
    /// The outbound text gate for text typed into a poll, prediction, schedule segment or marker: true when the light profanity
    /// filter flags any of the texts, so the caller refuses it before Twitch sees it.
    /// </summary>
    private bool IsFlagged(IEnumerable<string?> texts) =>
        texts.Any(t => !string.IsNullOrWhiteSpace(t) && _censor.Censor(t).WasCensored);

    // ─── Polls ────────────────────────────────────────────────────────────────

    public record CreatePollDto(
        string Title,
        List<string> Choices,
        int DurationSeconds,
        bool ChannelPointsVotingEnabled = false,
        int ChannelPointsPerVote = 0
    );

    public record EndPollDto(string Status);

    /// <summary>List active and ended polls for the channel.</summary>
    [RequireAction("live-ops:polls:read")]
    [HttpGet("polls")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TwitchPoll>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPolls(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchPage<TwitchPoll>> result = await _polls.GetPollsAsync(
            broadcasterId,
            null,
            new(After: null, PageSize: 10),
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<IReadOnlyList<TwitchPoll>> { Data = result.Value.Items }
            ),
        };
    }

    /// <summary>Create a new poll with optional channel point voting.</summary>
    [RequireAction("live-ops:polls:write")]
    [HttpPost("polls")]
    [ProducesResponseType<StatusResponseDto<TwitchPoll>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePoll(
        string channelId,
        [FromBody] CreatePollDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (IsFlagged([dto.Title, .. dto.Choices]))
            return BadRequestResponse(FlaggedTextMessage, "TEXT_FLAGGED");

        List<CreatePollChoiceRequest> choices =
        [
            .. dto.Choices.Select(c => new CreatePollChoiceRequest(c)),
        ];

        CreatePollRequest request = new(
            dto.Title,
            choices,
            dto.DurationSeconds,
            dto.ChannelPointsVotingEnabled ? true : null,
            (dto is { ChannelPointsVotingEnabled: true, ChannelPointsPerVote: > 0 }) switch
            {
                true => dto.ChannelPointsPerVote,
                false => null,
            }
        );

        Result<TwitchPoll> result = await _polls.CreatePollAsync(broadcasterId, request, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => StatusCode(
                StatusCodes.Status201Created,
                new StatusResponseDto<TwitchPoll> { Data = result.Value, Message = "Poll created." }
            ),
        };
    }

    /// <summary>End a poll with a specified outcome (ARCHIVED or TERMINATED).</summary>
    [RequireAction("live-ops:polls:write")]
    [HttpPatch("polls/{pollId}/end")]
    [ProducesResponseType<StatusResponseDto<TwitchPoll>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EndPoll(
        string channelId,
        string pollId,
        [FromBody] EndPollDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchPoll> result = await _polls.EndPollAsync(
            broadcasterId,
            pollId,
            dto.Status,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(new StatusResponseDto<TwitchPoll> { Data = result.Value }),
        };
    }

    // ─── Predictions ──────────────────────────────────────────────────────────

    public record CreatePredictionDto(
        string Title,
        List<string> Outcomes,
        int PredictionWindowSeconds
    );

    public record EndPredictionDto(string Status, string? WinningOutcomeId = null);

    /// <summary>List active and ended predictions for the channel.</summary>
    [RequireAction("live-ops:predictions:read")]
    [HttpGet("predictions")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TwitchPrediction>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetPredictions(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchPage<TwitchPrediction>> result = await _predictions.GetPredictionsAsync(
            broadcasterId,
            null,
            new(After: null, PageSize: 10),
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<IReadOnlyList<TwitchPrediction>> { Data = result.Value.Items }
            ),
        };
    }

    /// <summary>Create a new channel prediction with multiple outcomes.</summary>
    [RequireAction("live-ops:predictions:write")]
    [HttpPost("predictions")]
    [ProducesResponseType<StatusResponseDto<TwitchPrediction>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePrediction(
        string channelId,
        [FromBody] CreatePredictionDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (IsFlagged([dto.Title, .. dto.Outcomes]))
            return BadRequestResponse(FlaggedTextMessage, "TEXT_FLAGGED");

        List<CreatePredictionOutcome> outcomes =
        [
            .. dto.Outcomes.Select(o => new CreatePredictionOutcome(o)),
        ];

        CreatePredictionRequest request = new(dto.Title, outcomes, dto.PredictionWindowSeconds);

        Result<TwitchPrediction> result = await _predictions.CreatePredictionAsync(
            broadcasterId,
            request,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => StatusCode(
                StatusCodes.Status201Created,
                new StatusResponseDto<TwitchPrediction>
                {
                    Data = result.Value,
                    Message = "Prediction created.",
                }
            ),
        };
    }

    /// <summary>End a prediction with RESOLVED or CANCELED status and optional winning outcome.</summary>
    [RequireAction("live-ops:predictions:write")]
    [HttpPatch("predictions/{predictionId}/end")]
    [ProducesResponseType<StatusResponseDto<TwitchPrediction>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EndPrediction(
        string channelId,
        string predictionId,
        [FromBody] EndPredictionDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchPrediction> result = await _predictions.EndPredictionAsync(
            broadcasterId,
            predictionId,
            dto.Status,
            dto.WinningOutcomeId,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(new StatusResponseDto<TwitchPrediction> { Data = result.Value }),
        };
    }

    // ─── Raids ────────────────────────────────────────────────────────────────

    public record StartRaidDto(string TargetTwitchBroadcasterId);

    /// <summary>Start a raid to another channel.</summary>
    [RequireAction("live-ops:raids:write")]
    [HttpPost("raids")]
    [ProducesResponseType<StatusResponseDto<TwitchRaid>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> StartRaid(
        string channelId,
        [FromBody] StartRaidDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchRaid> result = await _raids.StartRaidAsync(
            broadcasterId,
            dto.TargetTwitchBroadcasterId,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => StatusCode(
                StatusCodes.Status201Created,
                new StatusResponseDto<TwitchRaid> { Data = result.Value, Message = "Raid started." }
            ),
        };
    }

    /// <summary>Cancel a raid that has not yet begun.</summary>
    [RequireAction("live-ops:raids:write")]
    [NotDestructive("Cancels an in-flight raid on the platform; no stored rows are deleted.")]
    [HttpDelete("raids")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CancelRaid(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = await _raids.CancelRaidAsync(broadcasterId, ct);
        return result.IsFailure ? TwitchResultResponse(result) : NoContent();
    }

    /// <summary>Get this channel's own raid target scoring rules. A channel that never saved rules gets the neutral set.</summary>
    [RequireAction("live-ops:raids:read")]
    [HttpGet("raids/scoring-rules")]
    [ProducesResponseType<StatusResponseDto<RaidScoringRules>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRaidScoringRules(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        RaidScoringRules rules = await _raidRules.GetAsync(broadcasterId, ct);
        return Ok(new StatusResponseDto<RaidScoringRules> { Data = rules });
    }

    /// <summary>Replace this channel's own raid target scoring rules. Rules that break a limit are refused and nothing is stored.</summary>
    [RequireAction("live-ops:raids:write")]
    [HttpPut("raids/scoring-rules")]
    [ProducesResponseType<StatusResponseDto<RaidScoringRules>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateRaidScoringRules(
        string channelId,
        [FromBody] RaidScoringRules rules,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<RaidScoringRules> result = await _raidRules.SaveAsync(broadcasterId, rules, ct);
        return result.IsFailure switch
        {
            true => ResultResponse(result),
            false => Ok(new StatusResponseDto<RaidScoringRules> { Data = result.Value }),
        };
    }

    // ─── Ads ──────────────────────────────────────────────────────────────────

    public record StartCommercialDto(int LengthSeconds);

    /// <summary>Get the channel's scheduled ad breaks from Twitch.</summary>
    [RequireAction("live-ops:ads:read")]
    [HttpGet("ads/schedule")]
    [ProducesResponseType<StatusResponseDto<TwitchAdSchedule>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdSchedule(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchAdSchedule> result = await _ads.GetAdScheduleAsync(broadcasterId, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(new StatusResponseDto<TwitchAdSchedule> { Data = result.Value }),
        };
    }

    /// <summary>Start a commercial break of specified length (30, 60, 90, 120, 150, or 180 seconds).</summary>
    [RequireAction("live-ops:ads:write")]
    [HttpPost("ads/commercial")]
    [ProducesResponseType<StatusResponseDto<TwitchCommercial>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartCommercial(
        string channelId,
        [FromBody] StartCommercialDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchCommercial> result = await _ads.StartCommercialAsync(
            broadcasterId,
            dto.LengthSeconds,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(new StatusResponseDto<TwitchCommercial> { Data = result.Value }),
        };
    }

    /// <summary>Delay the next scheduled ad break by 8 minutes.</summary>
    [RequireAction("live-ops:ads:write")]
    [HttpPost("ads/snooze")]
    [ProducesResponseType<StatusResponseDto<TwitchAdSnooze>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SnoozeNextAd(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchAdSnooze> result = await _ads.SnoozeNextAdAsync(broadcasterId, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(new StatusResponseDto<TwitchAdSnooze> { Data = result.Value }),
        };
    }

    // ─── Clips ────────────────────────────────────────────────────────────────

    /// <summary>Create a clip of the current broadcast.</summary>
    [RequireAction("live-ops:clips:write")]
    [HttpPost("clips")]
    [ProducesResponseType<StatusResponseDto<TwitchClipStub>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateClip(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchClipStub> result = await _clips.CreateClipAsync(broadcasterId, false, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => StatusCode(
                StatusCodes.Status201Created,
                new StatusResponseDto<TwitchClipStub>
                {
                    Data = result.Value,
                    Message = "Clip created.",
                }
            ),
        };
    }

    // ─── Stream schedule ────────────────────────────────────────────────────────
    // Helix "Schedule" category (broadcaster-liveops.md §3.5). Read-through — no local table; each write is
    // a Helix mutation. Segment CRUD + the vacation window; the iCalendar feed is served verbatim.

    /// <summary>Toggle a vacation and/or (re)schedule its window (Helix PATCH /schedule/settings).</summary>
    public record UpdateScheduleSettingsDto(
        bool? IsVacationEnabled,
        DateTimeOffset? VacationStartTime,
        DateTimeOffset? VacationEndTime,
        string? Timezone
    );

    /// <summary>Create a stream marker at the current live position (Helix POST /streams/markers).</summary>
    public record CreateMarkerDto(string? Description = null);

    /// <summary>Get the channel's stream schedule (segments + active vacation window) from Twitch.</summary>
    [RequireAction("live-ops:schedule:read")]
    [HttpGet("schedule")]
    [ProducesResponseType<StatusResponseDto<TwitchSchedule>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSchedule(
        string channelId,
        [FromQuery] string? after,
        [FromQuery] int pageSize,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchSchedule> result = await _schedule.GetScheduleAsync(
            broadcasterId,
            new(after, pageSize <= 0 ? 100 : pageSize),
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<TwitchSchedule>
                {
                    Data = ScheduleTimezone.Stamp(
                        result.Value,
                        await SavedTimezoneAsync(channelId, ct)
                    ),
                }
            ),
        };
    }

    /// <summary>Get the channel's schedule as an iCalendar feed (RFC 5545, text/calendar).</summary>
    [RequireAction("live-ops:schedule:read")]
    [HttpGet("schedule/icalendar")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/calendar")]
    public async Task<IActionResult> GetScheduleICalendar(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<string> result = await _schedule.GetICalendarAsync(broadcasterId, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Content(result.Value, "text/calendar"),
        };
    }

    /// <summary>
    /// PUBLIC webcal subscription feed for the channel's schedule (RFC 5545, text/calendar). Where
    /// <see cref="GetScheduleICalendar"/> serves a one-time Bearer-authed snapshot, this authorizes with the
    /// per-channel <c>OverlayToken</c> as a query param — the stable, read-only credential a calendar app embeds
    /// in a <c>webcal://…/live-ops/schedule/icalendar/subscribe?token=…</c> URL so it can keep polling the feed
    /// without a user session. The token must belong to the channel named in the route.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("schedule/icalendar/subscribe")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/calendar")]
    public async Task<IActionResult> SubscribeScheduleICalendar(
        string channelId,
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (string.IsNullOrWhiteSpace(token))
            return UnauthenticatedResponse("A calendar token is required.");

        ChannelOverlayInfo? channel = await _channels.GetByOverlayTokenAsync(token, ct);
        if (
            channel is null
            || !Guid.TryParse(channel.BroadcasterId, out Guid tokenChannel)
            || tokenChannel != broadcasterId
        )
            return UnauthenticatedResponse("Invalid calendar token.");

        Result<string> result = await _schedule.GetICalendarAsync(broadcasterId, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Content(result.Value, "text/calendar"),
        };
    }

    /// <summary>Add a single or recurring broadcast segment to the schedule (Helix POST /schedule/segment).</summary>
    [RequireAction("live-ops:schedule:write")]
    [HttpPost("schedule/segment")]
    [ProducesResponseType<StatusResponseDto<TwitchSchedule>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateScheduleSegment(
        string channelId,
        [FromBody] CreateScheduleSegmentRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (IsFlagged([request.Title]))
            return BadRequestResponse(FlaggedSegmentTitleMessage, "TEXT_FLAGGED");

        if (!ScheduleTimezone.IsValid(request.Timezone))
            return InvalidTimezoneResponse();

        Result<TwitchSchedule> result = await _schedule.CreateSegmentAsync(
            broadcasterId,
            request,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<TwitchSchedule>
                {
                    Data = ScheduleTimezone.Stamp(
                        result.Value,
                        await SavedTimezoneAsync(channelId, ct)
                    ),
                }
            ),
        };
    }

    /// <summary>Edit a scheduled segment (Helix PATCH /schedule/segment).</summary>
    [RequireAction("live-ops:schedule:write")]
    [HttpPatch("schedule/segment/{segmentId}")]
    [ProducesResponseType<StatusResponseDto<TwitchSchedule>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateScheduleSegment(
        string channelId,
        string segmentId,
        [FromBody] UpdateScheduleSegmentRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (IsFlagged([request.Title]))
            return BadRequestResponse(FlaggedSegmentTitleMessage, "TEXT_FLAGGED");

        if (request.Timezone is not null && !ScheduleTimezone.IsValid(request.Timezone))
            return InvalidTimezoneResponse();

        Result<TwitchSchedule> result = await _schedule.UpdateSegmentAsync(
            broadcasterId,
            segmentId,
            request,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<TwitchSchedule>
                {
                    Data = ScheduleTimezone.Stamp(
                        result.Value,
                        await SavedTimezoneAsync(channelId, ct)
                    ),
                }
            ),
        };
    }

    /// <summary>Remove a segment from the schedule (Helix DELETE /schedule/segment).</summary>
    [RequireAction("live-ops:schedule:write")]
    [NotDestructive(
        "Deletes one Twitch schedule segment; nothing in this schema carries a schedule-segment FK."
    )]
    [HttpDelete("schedule/segment/{segmentId}")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteScheduleSegment(
        string channelId,
        string segmentId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = await _schedule.DeleteSegmentAsync(broadcasterId, segmentId, ct);
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<bool> { Data = true, Message = "Schedule segment deleted." }
            ),
        };
    }

    /// <summary>Toggle or schedule the broadcaster's vacation window (Helix PATCH /schedule/settings).</summary>
    [RequireAction("live-ops:schedule:write")]
    [HttpPut("schedule/settings")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateScheduleSettings(
        string channelId,
        [FromBody] UpdateScheduleSettingsDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (dto.Timezone is not null && !ScheduleTimezone.IsValid(dto.Timezone))
            return InvalidTimezoneResponse();

        Result result = await _schedule.UpdateScheduleSettingsAsync(
            broadcasterId,
            dto.IsVacationEnabled,
            dto.VacationStartTime,
            dto.VacationEndTime,
            dto.Timezone,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => Ok(
                new StatusResponseDto<bool> { Data = true, Message = "Schedule settings updated." }
            ),
        };
    }

    // ─── Stream markers ───────────────────────────────────────────────────────
    // Helix "Streams" marker endpoint (broadcaster-liveops.md §3.6). Stateless — a marker on the current
    // live VOD position. Twitch rejects the call when the channel is offline (surfaced as the Twitch error).

    /// <summary>Mark the current live position for later VOD review (Helix POST /streams/markers).</summary>
    [RequireAction("live-ops:marker:create")]
    [HttpPost("markers")]
    [ProducesResponseType<StatusResponseDto<TwitchStreamMarker>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateStreamMarker(
        string channelId,
        [FromBody] CreateMarkerDto dto,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (IsFlagged([dto.Description]))
            return BadRequestResponse(FlaggedMarkerDescriptionMessage, "TEXT_FLAGGED");

        Result<TwitchStreamMarker> result = await _streams.CreateStreamMarkerAsync(
            broadcasterId,
            dto.Description,
            ct
        );
        return result.IsFailure switch
        {
            true => TwitchResultResponse(result),
            false => StatusCode(
                StatusCodes.Status201Created,
                new StatusResponseDto<TwitchStreamMarker>
                {
                    Data = result.Value,
                    Message = "Stream marker created.",
                }
            ),
        };
    }

    /// <summary>The streamer's saved IANA zone, or null when none is saved or it cannot be read.</summary>
    private async Task<string?> SavedTimezoneAsync(string channelId, CancellationToken ct)
    {
        Result<ChannelBasicsDto> basics = await _channels.GetBasicsAsync(channelId, ct);
        return basics.IsSuccess ? basics.Value.Timezone : null;
    }

    private IActionResult InvalidTimezoneResponse() =>
        BadRequestResponse(
            "The timezone must be an IANA zone id such as Europe/Amsterdam.",
            "VALIDATION_FAILED"
        );
}
