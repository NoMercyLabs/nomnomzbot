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

using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Trust.Dtos;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Per-channel moderation endpoints for a broadcaster or their moderators — banning, timing out, and unbanning
/// viewers via Twitch, tuning the bot's own auto-moderation rules and blocked-term list, and reviewing moderation
/// history and stats.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/moderation")]
[Authorize]
[Tags("Moderation")]
public class ModerationController : BaseController
{
    private readonly IModerationService _moderationService;
    private readonly IOperatorNetworkBanService _networkBan;
    private readonly IViewerReportService _reports;
    private readonly IModerationQueueService _queue;
    private readonly ISharedBanService _sharedBans;
    private readonly INetworkNukeService _nuke;
    private readonly IModerationEscalationService _escalation;
    private readonly ICurrentUserService _currentUser;
    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly ITwitchModerationApi _twitchModeration;
    private readonly ITemplateHelperValidator _templateHelperValidator;
    private readonly IModerationHistoryService _history;
    private readonly IMassBanConsentService _massBan;
    private readonly IEnumerable<ICommandAction> _actions;
    private readonly IShoutoutSuggestionService _shoutoutSuggestions;
    private readonly IEventBus _eventBus;
    private readonly IOwnNameSpamRemovalService _ownNameSpamRemoval;
    private readonly IAutoShoutoutSwitchService _autoShoutout;

    public ModerationController(
        IModerationService moderationService,
        IOperatorNetworkBanService networkBan,
        IViewerReportService reports,
        IModerationQueueService queue,
        ISharedBanService sharedBans,
        INetworkNukeService nuke,
        IModerationEscalationService escalation,
        ICurrentUserService currentUser,
        IApplicationDbContext db,
        TimeProvider timeProvider,
        ITwitchModerationApi twitchModeration,
        ITemplateHelperValidator templateHelperValidator,
        IModerationHistoryService history,
        IMassBanConsentService massBan,
        IEnumerable<ICommandAction> actions,
        IShoutoutSuggestionService shoutoutSuggestions,
        IEventBus eventBus,
        IOwnNameSpamRemovalService ownNameSpamRemoval,
        IAutoShoutoutSwitchService autoShoutout
    )
    {
        _autoShoutout = autoShoutout;
        _eventBus = eventBus;
        _ownNameSpamRemoval = ownNameSpamRemoval;
        _shoutoutSuggestions = shoutoutSuggestions;
        _massBan = massBan;
        _twitchModeration = twitchModeration;
        _moderationService = moderationService;
        _networkBan = networkBan;
        _reports = reports;
        _queue = queue;
        _sharedBans = sharedBans;
        _nuke = nuke;
        _escalation = escalation;
        _currentUser = currentUser;
        _db = db;
        _timeProvider = timeProvider;
        _templateHelperValidator = templateHelperValidator;
        _history = history;
        _actions = actions;
    }

    // ─── Ban (this channel, or every channel the operator moderates) ───────────

    /// <summary>
    /// Ban a viewer in THIS channel (a permanent ban, or a timeout when <c>DurationSeconds</c> is set). Returns a
    /// one-row <see cref="NetworkBanResultDto"/>. Any scope other than <c>this_channel</c> is refused with a 400.
    /// </summary>
    [RequireAction("moderation:ban")]
    [HttpPost("actions/ban")]
    [ProducesResponseType<StatusResponseDto<NetworkBanResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BanUser(
        string channelId,
        [FromBody] BanUserRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        if (request.Scope != "this_channel")
            return BadRequestResponse("Scope must be this_channel.");

        // this_channel — a permanent ban, or a timeout when a duration is supplied. The local mod-log record is
        // attributed to the actual acting moderator (actorId), the same discipline UnbanUserScoped/WarnUser
        // already follow — never left to default to the tenant/broadcaster id.
        string actorId = AuditActorId(_currentUser);
        Result<ModerationActionResult> single = request.DurationSeconds switch
        {
            { } seconds => await _moderationService.TimeoutAsync(
                channelId,
                operatorUserId,
                request.TargetTwitchUserId,
                seconds,
                request.Reason,
                actorId,
                ct
            ),
            _ => await _moderationService.BanAsync(
                channelId,
                operatorUserId,
                request.TargetTwitchUserId,
                request.Reason,
                actorId,
                ct
            ),
        };
        if (single.IsFailure)
            return ResultResponse(single);

        string login = await ResolveChannelLoginAsync(channelId, ct);
        NetworkBanResultDto oneRow = new(1, 1, [new(login, true, null)]);
        return Ok(new StatusResponseDto<NetworkBanResultDto> { Data = oneRow });
    }

    /// <summary>
    /// Lists every channel the operator moderates and what a mass ban would do there, so channels can be excluded
    /// before anything is banned. <c>attacked</c> and <c>excluded</c> are channel logins, as in the request.
    /// </summary>
    [RequireAction("moderation:ban")]
    [HttpGet("actions/mass-ban/channels")]
    [ProducesResponseType<StatusResponseDto<List<MassBanChannelPreviewDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> PreviewMassBan(
        string channelId,
        [FromQuery] List<string>? attacked,
        [FromQuery] List<string>? excluded,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<IReadOnlyList<MassBanChannelPreview>> preview = await _massBan.PreviewAsync(
            operatorUserId,
            new MassBanScope(attacked ?? [], excluded ?? []),
            ct
        );
        if (preview.IsFailure)
            return ResultResponse(preview);

        List<MassBanChannelPreviewDto> rows =
        [
            .. preview.Value.Select(p => new MassBanChannelPreviewDto(
                p.BroadcasterId,
                p.BroadcasterLogin,
                p.Status,
                p.OptIn,
                p.IsOwnChannel,
                p.IsAttacked,
                p.IsLive,
                p.UsesBot
            )),
        ];
        return Ok(new StatusResponseDto<List<MassBanChannelPreviewDto>> { Data = rows });
    }

    /// <summary>
    /// How the operator's mass-ban batches went, newest first: the counts per channel and, for every account that is
    /// not banned, whether it failed for good (with Twitch's reason), is waiting for a retry, or was not tried yet.
    /// </summary>
    [RequireAction("moderation:ban")]
    [HttpGet("actions/mass-ban/batches")]
    [ProducesResponseType<StatusResponseDto<List<MassBanBatchDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMassBanBatches(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        IReadOnlyList<MassBanBatchReport> batches = await _massBan.ListBatchesAsync(
            operatorUserId,
            ct
        );
        return Ok(
            new StatusResponseDto<List<MassBanBatchDto>>
            {
                Data =
                [
                    .. batches.Select(b => new MassBanBatchDto(
                        b.BatchId,
                        b.ChannelLogin,
                        b.RequestedBy,
                        b.StartedByYou,
                        b.RequestedAt,
                        b.CompletedAt,
                        b.Total,
                        b.Banned,
                        b.Failed,
                        b.Retrying,
                        b.Waiting,
                        [
                            .. b.Targets.Select(t => new MassBanTargetResultDto(
                                t.TwitchUserId,
                                t.Status,
                                t.Attempts,
                                t.Error,
                                t.NextAttemptAt
                            )),
                        ]
                    )),
                ],
            }
        );
    }

    /// <summary>
    /// Takes a whole mass ban back in every channel it reached. Any batch of the list names it, and only the
    /// moderator who started it can do this. The accounts are lifted in the background; the batch list says how each
    /// one went. An account that was banned or restricted before the list stays that way.
    /// </summary>
    [RequireAction("moderation:massban")]
    [HttpPost("actions/mass-ban/batches/{batchId:guid}/revert")]
    [ProducesResponseType<StatusResponseDto<MassBanTakeBackDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevertMassBan(
        string channelId,
        Guid batchId,
        [FromServices] IMassBanTakeBackService takeBack,
        CancellationToken ct
    )
    {
        if (_currentUser.Impersonation is not null)
            return ActAsRefusedResponse("taking back a mass ban");
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();
        return ResultResponse(await takeBack.RequestAsync(operatorUserId, batchId, ct));
    }

    /// <summary>
    /// The caller's own switch for this channel: may the bot remove spam here in the caller's name. It applies only
    /// where the caller holds a role and the channel does not run the bot itself.
    /// </summary>
    [RequireAction("moderation:ban")]
    [HttpGet("spam-defense/own-name-removal")]
    [ProducesResponseType<StatusResponseDto<OwnNameSpamRemovalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOwnNameSpamRemoval(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid moderatorUserId))
            return UnauthenticatedResponse();
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return NotFoundResponse("Channel not found.");

        OwnNameSpamRemovalDto state = await _ownNameSpamRemoval.GetAsync(
            broadcasterId,
            moderatorUserId,
            ct
        );
        return Ok(new StatusResponseDto<OwnNameSpamRemovalDto> { Data = state });
    }

    /// <summary>Turns the caller's own switch on or off. It never changes another moderator's choice.</summary>
    [RequireAction("moderation:ban")]
    [HttpPut("spam-defense/own-name-removal")]
    [ProducesResponseType<StatusResponseDto<OwnNameSpamRemovalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetOwnNameSpamRemoval(
        string channelId,
        [FromBody] OwnNameSpamRemovalRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid moderatorUserId))
            return UnauthenticatedResponse();
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return NotFoundResponse("Channel not found.");

        Result<OwnNameSpamRemovalDto> state = await _ownNameSpamRemoval.SetAsync(
            broadcasterId,
            moderatorUserId,
            request.Enabled,
            ct
        );
        if (state.IsFailure)
            return ResultResponse(state);
        return Ok(new StatusResponseDto<OwnNameSpamRemovalDto> { Data = state.Value });
    }

    /// <summary>The channels this operator opted into their mass bans on the streamer's word.</summary>
    [RequireAction("moderation:ban")]
    [HttpGet("actions/mass-ban/opt-ins")]
    [ProducesResponseType<StatusResponseDto<List<ModeratorMassBanOptInDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListMassBanOptIns(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        IReadOnlyList<ModeratorMassBanOptInRecord> optIns = await _massBan.ListOptInsAsync(
            operatorUserId,
            ct
        );
        return Ok(
            new StatusResponseDto<List<ModeratorMassBanOptInDto>>
            {
                Data = [.. optIns.Select(ToDto)],
            }
        );
    }

    /// <summary>
    /// Records, on the streamer's word, that a channel the operator moderates takes part in their mass bans — the
    /// way in for a channel that never joined the bot. Refused with a 403 for a streamer who signed up: only their
    /// own switch counts. The note says where the permission came from.
    /// </summary>
    [RequireAction("moderation:ban")]
    [HttpPut("actions/mass-ban/opt-ins/{broadcasterLogin}")]
    [ProducesResponseType<StatusResponseDto<ModeratorMassBanOptInDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OptInMassBanChannel(
        string channelId,
        string broadcasterLogin,
        [FromBody] ModeratorMassBanOptInRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<ModeratorMassBanOptInRecord> optIn = await _massBan.OptInChannelAsync(
            operatorUserId,
            broadcasterLogin,
            request.Note ?? "",
            ct
        );
        if (optIn.IsFailure)
            return ResultResponse(optIn);
        return Ok(new StatusResponseDto<ModeratorMassBanOptInDto> { Data = ToDto(optIn.Value) });
    }

    /// <summary>Removes the operator's opt-in for that channel; 404 when there was none.</summary>
    [RequireAction("moderation:ban")]
    [NotDestructive(
        "Deletes the caller's own opt-in row for one channel; nothing references it, and batches already queued keep their own targets."
    )]
    [HttpDelete("actions/mass-ban/opt-ins/{broadcasterLogin}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveMassBanOptIn(
        string channelId,
        string broadcasterLogin,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        bool removed = await _massBan.RemoveOptInAsync(operatorUserId, broadcasterLogin, ct);
        return removed ? NoContent() : NotFoundResponse("No opt-in recorded for that channel.");
    }

    private static ModeratorMassBanOptInDto ToDto(ModeratorMassBanOptInRecord r) =>
        new(r.BroadcasterId, r.BroadcasterLogin, r.Note, r.RecordedAt);

    private IActionResult ActAsRefusedResponse(string action) =>
        UnauthorizedResponse(
            $"An act-as session cannot start {action}. Sign in as the moderator to do this.",
            "ACT_AS_NOT_ALLOWED"
        );

    /// <summary>
    /// Ban a list of accounts (for example a follow-bot storm) in EVERY channel the operator moderates, one batch
    /// per channel (chat-client.md §3.5). The operator's own channel, every channel with an open lockdown window
    /// (the request's <c>AttackedChannels</c> is ignored) and every offline channel start banning at once; a live channel is held until its streamer, a lead moderator or an editor types
    /// <c>!allow massban</c>, or until the stream ends. <c>ExcludedChannels</c> and channels whose owner opted out
    /// get nothing. Each ban rides the operator's own token.
    /// </summary>
    [RequireAction("moderation:massban")]
    [HttpPost("actions/mass-ban")]
    [ProducesResponseType<StatusResponseDto<MassBanResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MassBan(
        string channelId,
        [FromBody] MassBanRequest request,
        CancellationToken ct
    )
    {
        if (_currentUser.Impersonation is not null)
            return ActAsRefusedResponse("a mass ban");
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<MassBanSweepResult> sweep = await _massBan.RequestConfirmedAsync(
            operatorUserId,
            _currentUser.Username ?? string.Empty,
            [
                .. request.Targets.Select(t => new MassBanTarget(
                    t.TwitchUserId,
                    t.Reason ?? string.Empty
                )),
            ],
            new MassBanScope(request.AttackedChannels ?? [], request.ExcludedChannels ?? []),
            request.ConfirmedCount,
            ct
        );
        if (sweep.IsFailure)
            return ResultResponse(sweep);

        MassBanResultDto dto = new([
            .. sweep.Value.Channels.Select(c => new MassBanChannelOutcomeDto(
                c.BroadcasterLogin,
                c.Status,
                c.Accounts
            )),
        ]);
        return Ok(new StatusResponseDto<MassBanResultDto> { Data = dto });
    }

    /// <summary>
    /// Unban a viewer in THIS channel. Returns a one-row <see cref="NetworkBanResultDto"/>. Any scope other than
    /// <c>this_channel</c> is refused with a 400.
    /// </summary>
    [RequireAction("moderation:unban")]
    [HttpPost("actions/unban")]
    [ProducesResponseType<StatusResponseDto<NetworkBanResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UnbanUserScoped(
        string channelId,
        [FromBody] UnbanUserRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        if (request.Scope != "this_channel")
            return BadRequestResponse("Scope must be this_channel.");

        // this_channel — a single unban.
        string actorId = AuditActorId(_currentUser);
        Result<ModerationActionResult> single = await _moderationService.UnbanAsync(
            channelId,
            operatorUserId,
            request.TargetTwitchUserId,
            actorId,
            ct
        );
        if (single.IsFailure)
            return ResultResponse(single);

        string login = await ResolveChannelLoginAsync(channelId, ct);
        NetworkBanResultDto oneRow = new(1, 1, [new(login, true, null)]);
        return Ok(new StatusResponseDto<NetworkBanResultDto> { Data = oneRow });
    }

    private static NetworkBanResultDto ToDto(NetworkBanResult result) =>
        new(
            result.Attempted,
            result.Succeeded,
            [
                .. result.Channels.Select(channel => new ChannelBanOutcomeDto(
                    channel.BroadcasterLogin,
                    channel.Succeeded,
                    channel.Error
                )),
            ]
        );

    private async Task<string> ResolveChannelLoginAsync(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid id))
            return channelId;
        return await _db
                .Channels.Where(channel => channel.Id == id)
                .Select(channel => channel.Name)
                .FirstOrDefaultAsync(ct)
            ?? channelId;
    }

    // ─── Rules ───────────────────────────────────────────────────────────────

    /// <summary>List the channel's auto-moderation rules, paginated.</summary>
    [RequireAction("moderation:filter:read")]
    [StreamerSettings]
    [HttpGet("rules")]
    [ProducesResponseType<PaginatedResponse<ModerationRuleDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRules(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<ModerationRuleListItem>> result = await _moderationService.ListRulesAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Create a new auto-moderation rule for the channel.</summary>
    [RequireAction("moderation:filter:write")]
    [StreamerSettings]
    [HttpPost("rules")]
    [ProducesResponseType<StatusResponseDto<ModerationRuleDetail>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateRule(
        string channelId,
        [FromBody] CreateModerationRuleRequest request,
        CancellationToken ct
    )
    {
        Result<ModerationRuleDetail> result = await _moderationService.CreateRuleAsync(
            channelId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(ListRules),
            new { channelId },
            new StatusResponseDto<ModerationRuleDetail>
            {
                Data = result.Value,
                Message = "Rule created successfully.",
            }
        );
    }

    /// <summary>Update an existing auto-moderation rule.</summary>
    [RequireAction("moderation:filter:write")]
    [StreamerSettings]
    [HttpPut("rules/{ruleId:int}")]
    [ProducesResponseType<StatusResponseDto<ModerationRuleDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRule(
        string channelId,
        int ruleId,
        [FromBody] UpdateModerationRuleRequest request,
        CancellationToken ct
    )
    {
        Result<ModerationRuleDetail> result = await _moderationService.UpdateRuleAsync(
            channelId,
            ruleId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ModerationRuleDetail> { Data = result.Value });
    }

    /// <summary>Delete an auto-moderation rule.</summary>
    [RequireAction("moderation:filter:write")]
    [NotDestructive(
        "Deletes one moderation rule row; no entity carries a moderation-rule FK (escalation history records the action taken, not the rule id)."
    )]
    [StreamerSettings]
    [HttpDelete("rules/{ruleId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteRule(string channelId, int ruleId, CancellationToken ct)
    {
        string actorId = AuditActorId(_currentUser);
        Result result = await _moderationService.DeleteRuleAsync(channelId, ruleId, actorId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    // ─── AutoMod Config ──────────────────────────────────────────────────────

    /// <summary>Get the channel's auto-moderation config (link filter, caps filter, banned phrases, emote spam).</summary>
    [RequireAction("moderation:automod:read")]
    [StreamerSettings]
    [HttpGet("automod")]
    [ProducesResponseType<StatusResponseDto<AutomodConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAutomodConfig(string channelId, CancellationToken ct)
    {
        Result<AutomodConfigDto> result = await _moderationService.GetAutomodConfigAsync(
            channelId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Save the channel's auto-moderation config, upserting its built-in filter rules.</summary>
    [RequireAction("moderation:automod:write")]
    [StreamerSettings]
    [HttpPost("automod")]
    [ProducesResponseType<StatusResponseDto<AutomodConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveAutomodConfig(
        string channelId,
        [FromBody] AutomodConfigDto request,
        CancellationToken ct
    )
    {
        Result<AutomodConfigDto> result = await _moderationService.SaveAutomodConfigAsync(
            channelId,
            request,
            ct
        );
        return ResultResponse(result);
    }

    // ─── Bans ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// List users currently banned in the channel, with the real total. <c>search</c> looks through every ban.
    /// Without <c>page</c> and <c>pageSize</c> the whole list comes back.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("bans")]
    [ProducesResponseType<PaginatedResponse<BannedUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBannedUsers(
        string channelId,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] IModerationListService lists,
        CancellationToken ct
    )
    {
        Result<PagedList<BannedUserDto>> result = await lists.GetBansAsync(
            channelId,
            new(search, AskedPage(page, pageSize)),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return GetPaginatedResponse(result.Value, new());
    }

    // Older callers send no page and expect every row.
    private static PaginationParams? AskedPage(int? page, int? pageSize) =>
        (page, pageSize) switch
        {
            (null, null) => null,
            ({ } asked, null) => new(asked),
            (_, { } size) => new(page ?? 1, size),
        };

    /// <summary>Unban a user from the channel via the Twitch moderation API.</summary>
    [RequireAction("moderation:unban")]
    [NotDestructive(
        "Lifts a ban - a moderation state change that destroys no rows and is re-appliable."
    )]
    [HttpDelete("bans/{userId}")]
    [ProducesResponseType<StatusResponseDto<ModerationActionResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UnbanUser(
        string channelId,
        string userId,
        [FromServices] IModerationListService lists,
        CancellationToken ct,
        [FromQuery] string? platform = null
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        string actorId = AuditActorId(_currentUser);
        Result<ModerationActionResult> result = await _moderationService.UnbanAsync(
            channelId,
            operatorUserId,
            userId,
            actorId,
            ct,
            platform
        );
        await lists.ForgetBansAsync(channelId, ct);
        return ResultResponse(result);
    }

    // ─── Moderator roster ────────────────────────────────────────────────────

    /// <summary>List the channel's current Twitch moderators, live from the Twitch moderation API.</summary>
    [RequireAction("moderation:read")]
    [HttpGet("moderators")]
    [ProducesResponseType<StatusResponseDto<List<ModeratorDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetModerators(string channelId, CancellationToken ct)
    {
        Result<List<ModeratorDto>> result = await _moderationService.GetModeratorsAsync(
            channelId,
            ct
        );
        return ResultResponse(result);
    }

    // ─── Protection status ───────────────────────────────────────────────────

    /// <summary>
    /// Whether protection is running in this channel: one check per thing it depends on (the bot is a moderator,
    /// spam defence acts rather than only records, automatic action reaches each connected platform, Twitch sends
    /// the moderation events). A check that cannot be read is reported as unknown, never as ok.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("protection-status")]
    [ProducesResponseType<StatusResponseDto<ProtectionStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProtectionStatus(
        string channelId,
        [FromServices] IProtectionStatusService protectionStatus,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        return ResultResponse(await protectionStatus.GetAsync(broadcasterId, ct));
    }

    /// <summary>Grant a viewer moderator privileges via the Twitch moderation API.</summary>
    [RequireAction("moderation:moderator:write")]
    [HttpPost("moderators")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AddModerator(
        string channelId,
        [FromBody] ModeratorRequest request,
        CancellationToken ct
    )
    {
        Result result = await _moderationService.AddModeratorAsync(
            channelId,
            request.TargetTwitchUserId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>Revoke a viewer's moderator privileges via the Twitch moderation API.</summary>
    [RequireAction("moderation:moderator:write")]
    [NotDestructive(
        "Revokes moderator privileges on Twitch; no local row is deleted and the grant is re-appliable."
    )]
    [HttpDelete("moderators/{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveModerator(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        Result result = await _moderationService.RemoveModeratorAsync(channelId, userId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    // ─── Clear chat ──────────────────────────────────────────────────────────

    /// <summary>Clear every message from the channel's chat room via the Twitch moderation API.</summary>
    [RequireAction("moderation:delete_message")]
    [HttpPost("chat/clear")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ClearChat(string channelId, CancellationToken ct)
    {
        Result result = await _moderationService.ClearChatAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    // ─── Mod Log ─────────────────────────────────────────────────────────────

    /// <summary>Get the channel's moderation action log, paginated, with moderator and target usernames resolved.</summary>
    [RequireAction("moderation:action:read")]
    [HttpGet("log")]
    [ProducesResponseType<PaginatedResponse<ModLogEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetModLog(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<ModerationActionLog>> result = await _moderationService.GetActionsAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        PagedList<ModLogEntryDto> mapped = new(
            [
                .. result.Value.Items.Select(a => new ModLogEntryDto(
                    a.Id,
                    a.Action,
                    a.ModeratorUsername,
                    a.TargetUsername,
                    a.Reason,
                    a.Timestamp,
                    a.DurationSeconds
                )),
            ],
            result.Value.TotalCount,
            result.Value.Page,
            result.Value.PageSize
        );
        return GetPaginatedResponse(mapped, request);
    }

    // ─── History (queryable per-action log — owner punch list 2026-09-08 §3/§12) ──

    /// <summary>
    /// The channel's browsable moderation history — every ban/timeout/unban/warn/note, newest first,
    /// filterable by person and date range and paginated. Backs the Moderation History page; also reachable
    /// per-person from the Community Profile page (<c>userId</c>).
    /// </summary>
    [RequireAction("moderation:history:read")]
    [HttpGet("history")]
    [ProducesResponseType<PaginatedResponse<ModerationHistoryEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(
        string channelId,
        [FromQuery] PageRequestDto request,
        [FromQuery] Guid? userId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? actionType,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<ModerationHistoryEntryDto>> result = await _history.GetHistoryAsync(
            broadcasterId,
            new ModerationHistoryQuery(userId, from, to, actionType),
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        PagedList<ModerationHistoryEntryDto> value = result.Value;
        return GetPaginatedResponse(
            new PagedList<ModerationHistoryEntryDto>(
                value.Items,
                value.Page,
                value.PageSize,
                value.TotalCount
            ),
            request
        );
    }

    /// <summary>One person's moderation history within this channel — the Community Profile page's history section.</summary>
    [RequireAction("moderation:history:read")]
    [HttpGet("history/{userId:guid}")]
    [ProducesResponseType<PaginatedResponse<ModerationHistoryEntryDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetHistoryForUser(
        string channelId,
        Guid userId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    ) => GetHistory(channelId, request, userId, null, null, null, ct);

    /// <summary>
    /// Adds a manual, non-enforcement note about a person — a moderator leaving context with no matching Twitch
    /// action. It lands in the shared user-note store (the notes <c>users/{userId}/notes</c> lists).
    /// </summary>
    [RequireAction("moderation:history:write")]
    [HttpPost("history/{userId:guid}/notes")]
    [ProducesResponseType<StatusResponseDto<UserNoteDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddHistoryNote(
        string channelId,
        Guid userId,
        [FromBody] AddModerationNoteRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!Guid.TryParse(_currentUser.UserId, out Guid moderatorUserId))
            return UnauthenticatedResponse();

        Result<UserNoteDto> result = await _history.AddNoteAsync(
            broadcasterId,
            userId,
            moderatorUserId,
            request.Note,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return Ok(new StatusResponseDto<UserNoteDto> { Data = result.Value });
    }

    public record AddModerationNoteRequest(string Note);

    // ─── Shield Mode ─────────────────────────────────────────────────────────

    /// <summary>Check whether the channel's Shield Mode is currently active, live from the Twitch moderation API.</summary>
    [RequireAction("moderation:shieldmode:read")]
    [HttpGet("shield")]
    [ProducesResponseType<StatusResponseDto<ShieldModeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShieldMode(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<bool> result = await _moderationService.GetShieldModeAsync(
            channelId,
            operatorUserId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ShieldModeDto> { Data = new(result.Value) });
    }

    /// <summary>Turn the channel's Shield Mode on or off via the Twitch moderation API and notify open dashboards.</summary>
    [RequireAction("moderation:shieldmode:write")]
    [HttpPatch("shield")]
    [ProducesResponseType<StatusResponseDto<ShieldModeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetShieldMode(
        string channelId,
        [FromBody] SetShieldRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<bool> result = await _moderationService.SetShieldModeAsync(
            channelId,
            operatorUserId,
            request.Enabled,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ShieldModeDto> { Data = new(result.Value) });
    }

    public record SetShieldRequest(bool Enabled);

    // ─── Blocked Terms ────────────────────────────────────────────────────────

    /// <summary>
    /// List the channel's blocked terms, with the real total. <c>search</c> looks through every term. Without
    /// <c>page</c> and <c>pageSize</c> the whole list comes back.
    /// </summary>
    [RequireAction("moderation:filter:read")]
    [HttpGet("blocked-terms")]
    [ProducesResponseType<PaginatedResponse<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBlockedTerms(
        string channelId,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] IModerationListService lists,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<PagedList<string>> result = await lists.GetBlockedTermsAsync(
            channelId,
            operatorUserId,
            new(search, AskedPage(page, pageSize)),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return GetPaginatedResponse(result.Value, new());
    }

    /// <summary>Add a term to the channel's blocked-terms list via the Twitch moderation API.</summary>
    [RequireAction("moderation:blocklist:write")]
    [HttpPost("blocked-terms")]
    [ProducesResponseType<StatusResponseDto<List<string>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddBlockedTerm(
        string channelId,
        [FromBody] AddTermRequest request,
        [FromServices] IModerationListService lists,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<List<string>> result = await _moderationService.AddBlockedTermAsync(
            channelId,
            operatorUserId,
            request.Term,
            ct
        );
        await lists.ForgetBlockedTermsAsync(channelId, operatorUserId, ct);
        return ResultResponse(result);
    }

    /// <summary>Remove a term from the channel's blocked-terms list via the Twitch moderation API.</summary>
    [RequireAction("moderation:blocklist:write")]
    [NotDestructive(
        "Removes one blocked term on the platform; no entity carries a blocked-term FK."
    )]
    [HttpDelete("blocked-terms/{term}")]
    [ProducesResponseType<StatusResponseDto<List<string>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveBlockedTerm(
        string channelId,
        string term,
        [FromServices] IModerationListService lists,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<List<string>> result = await _moderationService.RemoveBlockedTermAsync(
            channelId,
            operatorUserId,
            term,
            ct
        );
        await lists.ForgetBlockedTermsAsync(channelId, operatorUserId, ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Block a term in the operator's own channel AND every moderated channel that opted in (the same plan as a mass
    /// ban), AS THE OPERATOR (their own token), best-effort per channel. A channel that did not opt in gets no call.
    /// Returns one outcome row per channel acted in.
    /// </summary>
    [RequireAction("moderation:blocklist:write")]
    [HttpPost("blocked-terms/all-moderated")]
    [ProducesResponseType<StatusResponseDto<NetworkBanResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddBlockedTermEverywhere(
        [FromBody] AddTermRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<NetworkBanResult> sweep = await _networkBan.BlockTermAcrossModeratedAsync(
            operatorUserId,
            request.Term,
            ct
        );
        if (sweep.IsFailure)
            return ResultResponse(sweep);

        return Ok(new StatusResponseDto<NetworkBanResultDto> { Data = ToDto(sweep.Value) });
    }

    /// <summary>The reversal of <see cref="AddBlockedTermEverywhere"/>: removes the term from every one of those channels.</summary>
    [RequireAction("moderation:blocklist:write")]
    [NotDestructive(
        "Removes one blocked term per channel on the platform; no entity carries a blocked-term FK."
    )]
    [HttpDelete("blocked-terms/all-moderated/{term}")]
    [ProducesResponseType<StatusResponseDto<NetworkBanResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveBlockedTermEverywhere(string term, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<NetworkBanResult> sweep = await _networkBan.UnblockTermAcrossModeratedAsync(
            operatorUserId,
            term,
            ct
        );
        if (sweep.IsFailure)
            return ResultResponse(sweep);

        return Ok(new StatusResponseDto<NetworkBanResultDto> { Data = ToDto(sweep.Value) });
    }

    public record AddTermRequest(string Term);

    // ─── Unban requests ───────────────────────────────────────────────────────

    /// <summary>List the channel's unban requests (default: the pending queue), live from the Twitch moderation API.</summary>
    [RequireAction("moderation:unbanrequest:read")]
    [HttpGet("unban-requests")]
    [ProducesResponseType<StatusResponseDto<List<UnbanRequestDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUnbanRequests(
        string channelId,
        [FromQuery] string status,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<List<UnbanRequestDto>> result = await _moderationService.GetUnbanRequestsAsync(
            channelId,
            operatorUserId,
            string.IsNullOrWhiteSpace(status) ? "pending" : status,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Approve or deny an unban request via the Twitch moderation API.</summary>
    [RequireAction("moderation:unbanrequest:resolve")]
    [HttpPost("unban-requests/{unbanRequestId}/resolve")]
    [ProducesResponseType<StatusResponseDto<UnbanRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResolveUnbanRequest(
        string channelId,
        string unbanRequestId,
        [FromBody] ResolveUnbanRequestRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<UnbanRequestDto> result = await _moderationService.ResolveUnbanRequestAsync(
            channelId,
            operatorUserId,
            unbanRequestId,
            request.Approve,
            request.Confirm,
            request.Note,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<UnbanRequestDto> { Data = result.Value });
    }

    // ─── Per-user enforcement (warn / suspicious) ─────────────────────────────

    /// <summary>Warn a chatter via the Twitch moderation API — they must acknowledge it before chatting again.</summary>
    [RequireAction("moderation:warn")]
    [HttpPost("warn")]
    [ProducesResponseType<StatusResponseDto<ModerationActionResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> WarnUser(
        string channelId,
        [FromBody] WarnUserRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        string actorId = AuditActorId(_currentUser);
        Result<ModerationActionResult> result = await _moderationService.WarnUserAsync(
            channelId,
            operatorUserId,
            request.TargetUserId,
            request.Reason,
            actorId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ModerationActionResult> { Data = result.Value });
    }

    /// <summary>Flag a chatter as suspicious (active_monitoring or restricted) via the Twitch moderation API.</summary>
    [RequireAction("moderation:suspicioususer:write")]
    [HttpPost("suspicious")]
    [ProducesResponseType<StatusResponseDto<SuspiciousStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetSuspiciousStatus(
        string channelId,
        [FromBody] SetSuspiciousStatusRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<SuspiciousStatusDto> result = await _moderationService.SetSuspiciousStatusAsync(
            channelId,
            operatorUserId,
            request.TargetUserId,
            request.Status,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<SuspiciousStatusDto> { Data = result.Value });
    }

    /// <summary>The suspicious-user flag Twitch last reported for a chatter; <c>none</c> when there is none.</summary>
    [RequireAction("moderation:suspicioususer:read")]
    [HttpGet("suspicious/{userId}")]
    [ProducesResponseType<StatusResponseDto<SuspiciousFlagDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSuspiciousFlag(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        Result<SuspiciousFlagDto> result = await _moderationService.GetSuspiciousFlagAsync(
            channelId,
            userId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<SuspiciousFlagDto> { Data = result.Value });
    }

    /// <summary>Clear a chatter's suspicious-user flag via the Twitch moderation API.</summary>
    [RequireAction("moderation:suspicioususer:write")]
    [NotDestructive("Clears a per-user suspicious flag; no rows are deleted.")]
    [HttpDelete("suspicious/{userId}")]
    [ProducesResponseType<StatusResponseDto<SuspiciousStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearSuspiciousStatus(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<SuspiciousStatusDto> result = await _moderationService.ClearSuspiciousStatusAsync(
            channelId,
            operatorUserId,
            userId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<SuspiciousStatusDto> { Data = result.Value });
    }

    /// <summary>The channel's escalation ladder policy (moderation.md §3.11, J.10) — the default disabled ladder when unset.</summary>
    [RequireAction("moderation:escalation:read")]
    [StreamerSettings]
    [HttpGet("escalation")]
    [ProducesResponseType<StatusResponseDto<ModerationEscalationPolicyDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetEscalationPolicy(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        return ResultResponse(await _escalation.GetPolicyAsync(broadcaster, ct));
    }

    /// <summary>Saves the escalation ladder (whole ladder replaced; steps strictly ascending). LeadModerator tier.</summary>
    [RequireAction("moderation:escalation:write")]
    [StreamerSettings]
    [HttpPut("escalation")]
    [ProducesResponseType<StatusResponseDto<ModerationEscalationPolicyDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> UpsertEscalationPolicy(
        string channelId,
        [FromBody] UpsertEscalationPolicyRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        Result<ModerationEscalationPolicyDto> saved = await _escalation.UpsertPolicyAsync(
            broadcaster,
            request,
            ct
        );
        if (saved.IsSuccess)
        {
            await _eventBus.PublishAsync(
                new ChannelConfigChangedEvent
                {
                    BroadcasterId = broadcaster,
                    Domain = "escalation",
                    Action = "updated",
                },
                ct
            );
        }
        return ResultResponse(saved);
    }

    /// <summary>Forgiveness — clears the viewer's ladder tally so their next offense starts at rung one.</summary>
    [RequireAction("moderation:escalation:write")]
    [HttpPost("escalation/users/{userId:guid}/reset")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetEscalation(
        string channelId,
        Guid userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        Result result = await _escalation.ResetUserAsync(broadcaster, userId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// Step one of the LeadModerator nuke: the server issues a short-lived, one-use confirmation that names the
    /// target and the channel count the nuke reaches (the origin channel only).
    /// </summary>
    [RequireAction("moderation:nuke")]
    [HttpPost("nuke/confirmation")]
    [ProducesResponseType<StatusResponseDto<NetworkNukeConfirmationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmNuke(
        string channelId,
        [FromBody] NetworkNukeConfirmationRequest request,
        CancellationToken ct
    )
    {
        if (_currentUser.Impersonation is not null)
            return ActAsRefusedResponse("a nuke");
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        if (!Guid.TryParse(_currentUser.UserId, out Guid actorUserId))
            return UnauthenticatedResponse();
        return ResultResponse(await _nuke.ConfirmAsync(broadcaster, actorUserId, request, ct));
    }

    /// <summary>
    /// The LeadModerator nuke (moderation.md §3.4): bans the target in the origin channel only. The body must
    /// carry the confirmation the server issued for this actor, channel and target.
    /// </summary>
    [RequireAction("moderation:nuke")]
    [HttpPost("nuke")]
    [ProducesResponseType<StatusResponseDto<NetworkNukeBatchDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Nuke(
        string channelId,
        [FromBody] NetworkNukeRequest request,
        CancellationToken ct
    )
    {
        if (_currentUser.Impersonation is not null)
            return ActAsRefusedResponse("a nuke");
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        if (!Guid.TryParse(_currentUser.UserId, out Guid actorUserId))
            return UnauthenticatedResponse();
        return ResultResponse(await _nuke.NukeAsync(broadcaster, actorUserId, request, ct));
    }

    /// <summary>The one-shot reversal (un-nuke) of a whole batch.</summary>
    [RequireAction("moderation:nuke")]
    [HttpPost("nuke/{batchId:guid}/revert")]
    [ProducesResponseType<StatusResponseDto<NetworkNukeBatchDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevertNuke(
        string channelId,
        Guid batchId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid actorUserId))
            return UnauthenticatedResponse();
        return ResultResponse(await _nuke.RevertAsync(actorUserId, batchId, ct));
    }

    /// <summary>The origin channel's nuke-batch history, newest first.</summary>
    [RequireAction("moderation:nuke:read")]
    [HttpGet("nuke")]
    [ProducesResponseType<PaginatedResponse<NetworkNukeBatchDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListNukeBatches(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<NetworkNukeBatchDto>> result = await _nuke.ListBatchesAsync(
            broadcaster,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>The channel's shared-chat ban policy + trust list (moderation.md §3.5, J.9/J.9a).</summary>
    [RequireAction("moderation:sharedban:read")]
    [HttpGet("shared-bans")]
    [ProducesResponseType<StatusResponseDto<SharedBanSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSharedBanSettings(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        return ResultResponse(await _sharedBans.GetSettingsAsync(broadcaster, ct));
    }

    /// <summary>Saves the shared-ban policy (both opt-in switches explicit). LeadModerator tier.</summary>
    [RequireAction("moderation:sharedban:write")]
    [HttpPut("shared-bans")]
    [ProducesResponseType<StatusResponseDto<SharedBanSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveSharedBanSettings(
        string channelId,
        [FromBody] SaveSharedBanSettingsRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        if (!Guid.TryParse(_currentUser.UserId, out Guid actorUserId))
            return UnauthenticatedResponse();
        return ResultResponse(
            await _sharedBans.SaveSettingsAsync(broadcaster, actorUserId, request, ct)
        );
    }

    /// <summary>Adds a partner channel to the inbound-ban trust list (idempotent). LeadModerator tier.</summary>
    [RequireAction("moderation:sharedban:write")]
    [HttpPost("shared-bans/trusted")]
    [ProducesResponseType<StatusResponseDto<SharedBanTrustedChannelDto>>(
        StatusCodes.Status201Created
    )]
    public async Task<IActionResult> AddSharedBanTrustedChannel(
        string channelId,
        [FromBody] AddTrustedChannelRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        if (!Guid.TryParse(_currentUser.UserId, out Guid actorUserId))
            return UnauthenticatedResponse();
        Result<SharedBanTrustedChannelDto> result = await _sharedBans.AddTrustedChannelAsync(
            broadcaster,
            actorUserId,
            request.TrustedChannelId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return StatusCode(
            StatusCodes.Status201Created,
            new StatusResponseDto<SharedBanTrustedChannelDto> { Data = result.Value }
        );
    }

    /// <summary>Removes a partner channel from the trust list. LeadModerator tier.</summary>
    [RequireAction("moderation:sharedban:write")]
    [NotDestructive(
        "Deletes one shared-ban trust row; no entity carries a trust-row FK and trust can be re-established."
    )]
    [HttpDelete("shared-bans/trusted/{trustedChannelId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveSharedBanTrustedChannel(
        string channelId,
        Guid trustedChannelId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));
        if (!Guid.TryParse(_currentUser.UserId, out Guid actorUserId))
            return UnauthenticatedResponse();
        Result result = await _sharedBans.RemoveTrustedChannelAsync(
            broadcaster,
            actorUserId,
            trustedChannelId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// Set a viewer's BOT-SIDE standing (J.12): muted (features ignore them, chat still shows),
    /// shadowbanned (muted + hidden from overlays), or blacklisted (dropped entirely). Never touches
    /// Twitch — ban/timeout stay the Twitch-native punishments.
    /// </summary>
    [RequireAction("moderation:suspicioususer:write")]
    [HttpPost("users/{userId}/standing")]
    [ProducesResponseType<StatusResponseDto<ModerationStandingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetModerationStanding(
        string channelId,
        string userId,
        [FromBody] SetModerationStandingRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<ModerationStandingDto> result = await _moderationService.SetModerationStandingAsync(
            channelId,
            operatorUserId,
            userId,
            request.Provider,
            request.Standing,
            request.Reason,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ModerationStandingDto> { Data = result.Value });
    }

    /// <summary>Clear a viewer's bot-side standing back to normal.</summary>
    [RequireAction("moderation:suspicioususer:write")]
    [NotDestructive(
        "Clears one ChannelModerationStanding row; no entity carries a standing FK and standing is recomputed from history."
    )]
    [HttpDelete("users/{userId}/standing")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ClearModerationStanding(
        string channelId,
        string userId,
        [FromQuery] string provider,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result result = await _moderationService.ClearModerationStandingAsync(
            channelId,
            operatorUserId,
            userId,
            provider,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// The per-user moderation summary for the mod panel — the bot's recorded actions against this viewer
    /// (ban/timeout/warn/unban counts + recent actions). The bot's own history, not Twitch's complete record.
    /// </summary>
    [RequireAction("moderation:usercontext:read")]
    [HttpGet("users/{userId}/context")]
    [ProducesResponseType<StatusResponseDto<UserModerationContextDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserContext(
        string channelId,
        string userId,
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        Result<UserModerationContextDto> result = await _moderationService.GetUserContextAsync(
            channelId,
            userId,
            platform,
            ct
        );
        return ResultResponse(result);
    }

    // ─── User notes (mod panel) ────────────────────────────────────────────────

    /// <summary>List the moderator notes about a viewer (pinned first, then most recent).</summary>
    [RequireAction("moderation:usercontext:read")]
    [HttpGet("users/{userId}/notes")]
    [ProducesResponseType<StatusResponseDto<List<UserNoteDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListUserNotes(
        string channelId,
        string userId,
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        Result<List<UserNoteDto>> result = await _moderationService.ListUserNotesAsync(
            channelId,
            userId,
            platform,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Add a moderator note about a viewer, attributed to the acting moderator.</summary>
    [RequireAction("moderation:note:write")]
    [HttpPost("users/{userId}/notes")]
    [ProducesResponseType<StatusResponseDto<UserNoteDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddUserNote(
        string channelId,
        string userId,
        [FromBody] CreateUserNoteRequest request,
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        string actorId = AuditActorId(_currentUser);
        Result<UserNoteDto> result = await _moderationService.AddUserNoteAsync(
            channelId,
            userId,
            request,
            actorId,
            platform,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<UserNoteDto> { Data = result.Value });
    }

    /// <summary>Edit a moderator note's text and/or pinned state.</summary>
    [RequireAction("moderation:note:write")]
    [HttpPut("notes/{noteId:int}")]
    [ProducesResponseType<StatusResponseDto<UserNoteDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateUserNote(
        string channelId,
        int noteId,
        [FromBody] UpdateUserNoteRequest request,
        CancellationToken ct
    )
    {
        Result<UserNoteDto> result = await _moderationService.UpdateUserNoteAsync(
            channelId,
            noteId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<UserNoteDto> { Data = result.Value });
    }

    /// <summary>Delete a moderator note.</summary>
    [RequireAction("moderation:note:write")]
    [NotDestructive("Deletes one moderator note row; no entity carries a note FK.")]
    [HttpDelete("notes/{noteId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteUserNote(
        string channelId,
        int noteId,
        CancellationToken ct
    )
    {
        Result result = await _moderationService.DeleteUserNoteAsync(channelId, noteId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    // ─── Viewer reports ───────────────────────────────────────────────────────

    /// <summary>File a report about a chatter (any viewer in the channel). Enters the moderator triage queue.</summary>
    [RequireAction("moderation:report:file")]
    [HttpPost("reports")]
    [ProducesResponseType<StatusResponseDto<ViewerReportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FileReport(
        string channelId,
        [FromBody] FileViewerReportRequest request,
        CancellationToken ct
    )
    {
        string actorId = AuditActorId(_currentUser);
        Result<ViewerReportDto> result = await _reports.FileReportAsync(
            channelId,
            request,
            actorId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ViewerReportDto> { Data = result.Value });
    }

    /// <summary>List the channel's viewer reports (default: the open queue).</summary>
    [RequireAction("moderation:report:read")]
    [HttpGet("reports")]
    [ProducesResponseType<StatusResponseDto<List<ViewerReportDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListReports(
        string channelId,
        [FromQuery] string status,
        CancellationToken ct
    )
    {
        Result<List<ViewerReportDto>> result = await _reports.ListReportsAsync(
            channelId,
            string.IsNullOrWhiteSpace(status) ? "open" : status,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Resolve a viewer report — <c>dismiss</c> or <c>escalate</c> — recording the acting moderator.</summary>
    [RequireAction("moderation:report:triage")]
    [HttpPatch("reports/{reportId:guid}")]
    [ProducesResponseType<StatusResponseDto<ViewerReportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResolveReport(
        string channelId,
        Guid reportId,
        [FromBody] ResolveViewerReportRequest request,
        CancellationToken ct
    )
    {
        string actorId = AuditActorId(_currentUser);
        Result<ViewerReportDto> result = await _reports.ResolveReportAsync(
            channelId,
            reportId,
            request.Action,
            actorId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ViewerReportDto> { Data = result.Value });
    }

    // ─── Twitch's OWN AutoMod levels (S-OWN23) ──────────────────────────────────

    /// <summary>
    /// The channel's REAL Twitch AutoMod levels. Distinct from <c>GET automod</c>, which returns the
    /// bot's own filters: this is Twitch's pre-publish hold — the only lever that stops a message before
    /// chat ever sees it. <c>overallLevel</c> is null when the broadcaster drives categories individually.
    /// </summary>
    [RequireAction("moderation:automod:twitch:read")]
    [HttpGet("automod/twitch")]
    [ProducesResponseType<StatusResponseDto<TwitchAutoModSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTwitchAutoModSettings(
        string channelId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchAutoModSettings> result = await _twitchModeration.GetAutoModSettingsAsync(
            tenantId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return Ok(new StatusResponseDto<TwitchAutoModSettingsDto> { Data = ToDto(result.Value) });
    }

    /// <summary>
    /// Sets the channel's Twitch AutoMod levels. Twitch treats the overall dial and the per-category
    /// levels as mutually exclusive, so sending both is rejected rather than silently resolved one way.
    /// Levels are 0–4 (0 = AutoMod off for that category).
    /// </summary>
    [RequireAction("moderation:automod:twitch:manage")]
    [HttpPut("automod/twitch")]
    [ProducesResponseType<StatusResponseDto<TwitchAutoModSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTwitchAutoModSettings(
        string channelId,
        [FromBody] UpdateTwitchAutoModSettingsRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        int?[] categories =
        [
            request.Aggression,
            request.Bullying,
            request.Disability,
            request.Misogyny,
            request.RaceEthnicityOrReligion,
            request.SexBasedTerms,
            request.SexualitySexOrGender,
            request.Swearing,
        ];
        bool anyCategory = categories.Any(level => level.HasValue);

        if (request.OverallLevel.HasValue && anyCategory)
            return BadRequestResponse(
                "Set either the overall AutoMod level or the individual categories — Twitch does not accept both."
            );
        if (!request.OverallLevel.HasValue && !anyCategory)
            return BadRequestResponse(
                "Provide an overall AutoMod level or at least one category level."
            );

        int?[] all = [request.OverallLevel, .. categories];
        if (all.Any(level => level is < 0 or > 4))
            return BadRequestResponse("AutoMod levels must be between 0 and 4.");

        Result<TwitchAutoModSettings> result = await _twitchModeration.UpdateAutoModSettingsAsync(
            tenantId,
            new UpdateAutoModSettingsRequest(
                request.OverallLevel,
                request.Aggression,
                request.Bullying,
                request.Disability,
                request.Misogyny,
                request.RaceEthnicityOrReligion,
                request.SexBasedTerms,
                request.SexualitySexOrGender,
                request.Swearing
            ),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return Ok(new StatusResponseDto<TwitchAutoModSettingsDto> { Data = ToDto(result.Value) });
    }

    private static TwitchAutoModSettingsDto ToDto(TwitchAutoModSettings s) =>
        new(
            s.OverallLevel,
            s.Aggression,
            s.Bullying,
            s.Disability,
            s.Misogyny,
            s.RaceEthnicityOrReligion,
            s.SexBasedTerms,
            s.SexualitySexOrGender,
            s.Swearing
        );

    // ─── AutoMod review queue ───────────────────────────────────────────────────

    /// <summary>List the channel's AutoMod review queue (default: pending) — held messages awaiting a mod's approve/deny.</summary>
    [RequireAction("moderation:queue:read")]
    [HttpGet("automod/queue")]
    [ProducesResponseType<StatusResponseDto<List<ModerationQueueItemDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAutoModQueue(
        string channelId,
        [FromQuery] string status,
        CancellationToken ct
    )
    {
        Result<List<ModerationQueueItemDto>> result = await _queue.ListAsync(
            channelId,
            string.IsNullOrWhiteSpace(status) ? "pending" : status,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// Resolve a held AutoMod message — <c>approve</c> releases it to chat, <c>deny</c> drops it. A deny may
    /// carry a follow-up <c>timeout</c>/<c>ban</c> against the sender, executed as the acting operator. On a
    /// clean resolve the envelope's <c>message</c> is empty; when the deny succeeded but the follow-up failed,
    /// <c>message</c> carries the follow-up error and <c>data</c> the (denied) item — both halves of the truth.
    /// </summary>
    [RequireAction("moderation:queue:resolve")]
    [HttpPost("automod/queue/{queueItemId:guid}/resolve")]
    [ProducesResponseType<StatusResponseDto<ModerationQueueItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResolveAutoModQueueItem(
        string channelId,
        Guid queueItemId,
        [FromBody] ResolveModerationQueueItemRequest request,
        CancellationToken ct
    )
    {
        string actorId = AuditActorId(_currentUser);
        Result<ResolveModerationQueueItemResultDto> result = await _queue.ResolveAsync(
            channelId,
            queueItemId,
            request,
            actorId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(
            new StatusResponseDto<ModerationQueueItemDto>
            {
                Data = result.Value.Item,
                Message = result.Value.FollowUpError,
            }
        );
    }

    // ─── Stats ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Get today's moderation counts for the channel — bans, timeouts, deleted messages, and AutoMod actions —
    /// derived from the channel's event log.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("stats")]
    [ProducesResponseType<StatusResponseDto<ModerationStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(string channelId, CancellationToken ct)
    {
        DateTime today = _timeProvider.GetUtcNow().UtcDateTime.Date;

        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        List<string> events = await _db
            .ChannelEvents.Where(e => e.ChannelId == broadcasterId && e.CreatedAt >= today)
            .Select(e => e.Type)
            .ToListAsync(ct);

        int bansToday = events.Count(t => t.Contains("ban", StringComparison.OrdinalIgnoreCase));
        int timeouts = events.Count(t => t.Contains("timeout", StringComparison.OrdinalIgnoreCase));
        int deletedMessages = events.Count(t =>
            t.Contains("delete", StringComparison.OrdinalIgnoreCase)
        );
        int automodActions = events.Count(t =>
            t.Contains("automod", StringComparison.OrdinalIgnoreCase)
        );

        return Ok(
            new StatusResponseDto<ModerationStatsDto>
            {
                Data = new(bansToday, timeouts, deletedMessages, automodActions),
            }
        );
    }

    // ─── Actions ─────────────────────────────────────────────────────────────

    /// <summary>List moderation actions (bans, timeouts, unbans) taken in the channel, paginated.</summary>
    [RequireAction("moderation:action:read")]
    [HttpGet("actions")]
    [ProducesResponseType<PaginatedResponse<ModerationActionResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListActions(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<ModerationActionLog>> result = await _moderationService.GetActionsAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Time out, ban, or unban a user in the channel, dispatched by the requested action type.</summary>
    [RequireAction("moderation:ban")]
    [HttpPost("actions")]
    [ProducesResponseType<StatusResponseDto<ModerationActionResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PerformAction(
        string channelId,
        [FromBody] PerformModerationActionRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        string actorId = AuditActorId(_currentUser);
        Result<ModerationActionResult> result = request.Action switch
        {
            "timeout" => await _moderationService.TimeoutAsync(
                channelId,
                operatorUserId,
                request.TargetUserId,
                request.DurationSeconds ?? 600,
                request.Reason,
                actorId,
                ct
            ),

            "ban" => await _moderationService.BanAsync(
                channelId,
                operatorUserId,
                request.TargetUserId,
                request.Reason,
                actorId,
                ct
            ),

            "unban" => await _moderationService.UnbanAsync(
                channelId,
                operatorUserId,
                request.TargetUserId,
                actorId,
                ct
            ),

            _ => Result.Failure<ModerationActionResult>(
                $"Unknown action '{request.Action}'. Supported: timeout, ban, unban.",
                "VALIDATION_FAILED"
            ),
        };

        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ModerationActionResult> { Data = result.Value });
    }

    // ─── Shoutout ─────────────────────────────────────────────────────────────

    public record ShoutoutRequest(string TargetTwitchUserId);

    public record ShoutoutOutcomeDto(string Path);

    /// <summary>Run the same announcement, TTS and queue path as a manual chat shoutout.</summary>
    [RequireAction("moderation:shoutout")]
    [HttpPost("shoutout")]
    [ProducesResponseType<StatusResponseDto<ShoutoutOutcomeDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<StatusResponseDto<ShoutoutOutcomeDto>>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Shoutout(
        string channelId,
        [FromBody] ShoutoutRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        ICommandAction? action = _actions.FirstOrDefault(a => a.ActionType == "shoutout");
        if (action is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        PipelineExecutionContext context = new()
        {
            BroadcasterId = broadcasterId,
            TriggeredByUserId = AuditActorId(_currentUser),
            ActorUserId = Guid.TryParse(AuditActorId(_currentUser), out Guid actorUserId) switch
            {
                true => actorUserId,
                false => null,
            },
            TriggeredByDisplayName = string.Empty,
            MessageId = Guid.CreateVersion7().ToString(),
            RawMessage = string.Empty,
            CancellationToken = ct,
        };
        Application.Abstractions.Pipeline.ActionDefinition definition = new()
        {
            Type = "shoutout",
            Parameters = new()
            {
                ["user_id"] = JsonSerializer.SerializeToElement(request.TargetTwitchUserId),
                ["tts"] = JsonSerializer.SerializeToElement(true),
            },
        };
        Application.Abstractions.Pipeline.ActionResult result = await action.ExecuteAsync(
            context,
            definition
        );
        if (!result.Succeeded)
            return BadRequestResponse(result.ErrorMessage ?? "Shoutout failed.");

        string output = result.Output ?? string.Empty;
        string path =
            output.StartsWith("already queued", StringComparison.Ordinal) ? "already_queued"
            : output.StartsWith("queued", StringComparison.Ordinal) ? "queued"
            : output.StartsWith("already announced", StringComparison.Ordinal) ? "already_announced"
            : output.StartsWith("announced", StringComparison.Ordinal) ? "announce_only"
            : output.StartsWith("shoutout sent", StringComparison.Ordinal) ? "sent"
            : string.Empty;
        if (path.Length == 0)
            return StatusCode(StatusCodes.Status500InternalServerError);
        StatusResponseDto<ShoutoutOutcomeDto> response = new() { Data = new(path) };
        return path is "queued" or "already_queued" ? Accepted(response) : Ok(response);
    }

    /// <summary>
    /// Chatters of the current stream the streamer may want to shout out: up to 10, most streams in the last
    /// 30 days first. Empty while the channel is offline. Send one with <c>POST moderation/shoutout</c>.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("shoutout-suggestions")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ShoutoutSuggestionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetShoutoutSuggestions(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<IReadOnlyList<ShoutoutSuggestionDto>> result = await _shoutoutSuggestions.GetAsync(
            broadcasterId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(
            new StatusResponseDto<IReadOnlyList<ShoutoutSuggestionDto>> { Data = result.Value }
        );
    }

    /// <summary>"Not now": hides one suggested chatter for the rest of the current stream.</summary>
    [RequireAction("moderation:shoutout")]
    [HttpPost("shoutout-suggestions/{twitchUserId}/dismiss")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult DismissShoutoutSuggestion(string channelId, string twitchUserId)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = _shoutoutSuggestions.Dismiss(broadcasterId, twitchUserId);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// The shoutout response: the announcement text and, optionally, the one target (pipeline, action or
    /// command) that runs instead of posting it. A request without <paramref name="Target"/> leaves the stored
    /// target as it is, so older clients keep working.
    /// </summary>
    public record ShoutoutTemplateDto(string? Template, BindingTarget? Target = null);

    /// <summary>
    /// The channel's custom shoutout announcement template (the <c>shoutout</c> pipeline action posts this,
    /// resolved via the normal template-variable engine, alongside every native Twitch shoutout) and the target
    /// it runs instead, if one is set. Null/empty means the built-in default is used.
    /// </summary>
    [StreamerSettings]
    [RequireAction("moderation:read")]
    [HttpGet("shoutout-template")]
    [ProducesResponseType<StatusResponseDto<ShoutoutTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShoutoutTemplate(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Channel? channel = await _db
            .Channels.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == broadcasterId, ct);
        return Ok(
            new StatusResponseDto<ShoutoutTemplateDto>
            {
                Data = new(channel?.ShoutoutTemplate, channel?.GetBindingTarget()),
            }
        );
    }

    public record AutoShoutoutDto(bool Enabled);

    /// <summary>
    /// Whether this channel gives a known streamer an automatic shoutout on their first chat of a stream
    /// (after the stream is 10 minutes old). Off by default.
    /// </summary>
    [StreamerSettings]
    [RequireAction("moderation:read")]
    [HttpGet("auto-shoutout")]
    [ProducesResponseType<StatusResponseDto<AutoShoutoutDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAutoShoutout(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        bool enabled = await _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => c.AutoShoutoutEnabled)
            .FirstOrDefaultAsync(ct);
        return Ok(new StatusResponseDto<AutoShoutoutDto> { Data = new(enabled) });
    }

    /// <summary>Turns this channel's automatic shoutouts on or off.</summary>
    [StreamerSettings]
    [RequireAction("moderation:shoutout")]
    [HttpPut("auto-shoutout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetAutoShoutout(
        string channelId,
        [FromBody] AutoShoutoutDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result saved = await _autoShoutout.SetAsync(broadcasterId, request.Enabled, ct);
        if (saved.IsFailure)
            return ResultResponse(saved);
        return NoContent();
    }

    /// <summary>
    /// Whether moderators' mass bans across their channels also reach this channel. Off by default: the
    /// channel owner opts in.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("mass-ban-opt-in")]
    [ProducesResponseType<StatusResponseDto<MassBanOptInDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMassBanOptIn(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        bool? accepts = await _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => (bool?)c.AcceptsModeratorMassBans)
            .FirstOrDefaultAsync(ct);
        if (accepts is null)
            return NotFoundResponse("Channel not found.");
        return Ok(new StatusResponseDto<MassBanOptInDto> { Data = new(accepts.Value) });
    }

    /// <summary>
    /// The channel owner turns moderators' mass bans for this channel on or off. Off also declines every mass ban
    /// that still waits for this channel.
    /// </summary>
    [RequireAction("moderation:massban:optout")]
    [HttpPut("mass-ban-opt-in")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetMassBanOptIn(
        string channelId,
        [FromBody] MassBanOptInDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(c => c.Id == broadcasterId, ct);
        if (channel is null)
            return NotFoundResponse("Channel not found.");

        channel.AcceptsModeratorMassBans = request.Accepts;
        await _db.SaveChangesAsync(ct);
        // A batch that still waits for this channel was let in by the yes that is now taken back.
        if (!request.Accepts)
            await _massBan.DeclineAsync(broadcasterId, _currentUser.Username ?? string.Empty, ct);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "mass-bans",
                Action = "updated",
            },
            ct
        );
        return NoContent();
    }

    /// <summary>
    /// Whether an admin network block also bans its blocked actor in this channel. Off by default: the channel
    /// owner opts in.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("network-block-opt-in")]
    [ProducesResponseType<StatusResponseDto<NetworkBlockOptInDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNetworkBlockOptIn(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        bool? accepts = await _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => (bool?)c.AcceptsNetworkBlocks)
            .FirstOrDefaultAsync(ct);
        if (accepts is null)
            return NotFoundResponse("Channel not found.");
        return Ok(new StatusResponseDto<NetworkBlockOptInDto> { Data = new(accepts.Value) });
    }

    /// <summary>The channel owner turns admin network blocks for this channel on or off.</summary>
    [RequireAction("moderation:networkblock:optin")]
    [HttpPut("network-block-opt-in")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetNetworkBlockOptIn(
        string channelId,
        [FromBody] NetworkBlockOptInDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(c => c.Id == broadcasterId, ct);
        if (channel is null)
            return NotFoundResponse("Channel not found.");

        channel.AcceptsNetworkBlocks = request.Accepts;
        await _db.SaveChangesAsync(ct);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "network-blocks",
                Action = "updated",
            },
            ct
        );
        return NoContent();
    }

    /// <summary>Sets (or clears, with a null/empty template) the channel's custom shoutout announcement template.</summary>
    [StreamerSettings]
    [RequireAction("moderation:shoutout")]
    [HttpPut("shoutout-template")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetShoutoutTemplate(
        string channelId,
        [FromBody] ShoutoutTemplateDto request,
        [FromServices] IShoutoutMessageService shoutoutMessages,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result saved = await shoutoutMessages.SaveTemplateAsync(
            broadcasterId,
            request.Template,
            request.Target,
            ct
        );
        if (saved.IsFailure)
            return ResultResponse(saved);

        await PublishShoutoutsChangedAsync(broadcasterId, null, "updated", ct);
        return NoContent();
    }

    /// <summary>Tells every open dashboard of the channel that a shoutout message changed.</summary>
    private Task PublishShoutoutsChangedAsync(
        Guid broadcasterId,
        string? entityId,
        string action,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "shoutouts",
                EntityId = entityId,
                Action = action,
            },
            ct
        );

    public record ShoutoutOverrideDto(
        string TargetTwitchUserId,
        string TargetDisplayName,
        string MessageTemplate
    );

    public record UpsertShoutoutOverrideRequest(
        string TargetTwitchUserId,
        string TargetDisplayName,
        string MessageTemplate
    );

    /// <summary>
    /// This broadcaster's own per-target shoutout overrides — old-bot parity (the legacy bot's <c>Shoutout</c>
    /// table): a personal line THIS broadcaster wrote for a specific person, regardless of whether that
    /// person has ever connected to NomNomzBot. Wins over the target's own <see cref="ShoutoutTemplateDto"/>.
    /// </summary>
    [StreamerSettings]
    [RequireAction("moderation:read")]
    [HttpGet("shoutout-overrides")]
    [ProducesResponseType<StatusResponseDto<List<ShoutoutOverrideDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetShoutoutOverrides(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        List<ShoutoutOverrideDto> overrides = await _db
            .ShoutoutOverrides.Where(o => o.BroadcasterId == broadcasterId)
            .OrderBy(o => o.TargetDisplayName)
            .Select(o => new ShoutoutOverrideDto(
                o.TargetTwitchUserId,
                o.TargetDisplayName,
                o.MessageTemplate
            ))
            .ToListAsync(ct);

        return Ok(new StatusResponseDto<List<ShoutoutOverrideDto>> { Data = overrides });
    }

    /// <summary>Creates or updates this broadcaster's own shoutout line for one specific target.</summary>
    [StreamerSettings]
    [RequireAction("moderation:shoutout")]
    [HttpPut("shoutout-overrides")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetShoutoutOverride(
        string channelId,
        [FromBody] UpsertShoutoutOverrideRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (string.IsNullOrWhiteSpace(request.TargetTwitchUserId))
            return BadRequestResponse("A target Twitch user id is required.");
        if (string.IsNullOrWhiteSpace(request.MessageTemplate))
            return BadRequestResponse("A non-empty message template is required.");
        if (await _db.IsOnAnotherPlatformOnlyAsync(request.TargetTwitchUserId, ct))
            return BadRequestResponse(
                "This id is not a Twitch id. A shoutout text needs a person with a Twitch account."
            );

        Result helperValidation = _templateHelperValidator.Validate(
            request.MessageTemplate,
            TemplateHelperContext.EventResponse
        );
        if (helperValidation.IsFailure)
            return ResultResponse(helperValidation);

        // One line per person: keyed on (broadcaster, target). The shoutout and the raid message both use it.
        ShoutoutOverride? existing = await _db.ShoutoutOverrides.FirstOrDefaultAsync(
            o =>
                o.BroadcasterId == broadcasterId
                && o.TargetTwitchUserId == request.TargetTwitchUserId,
            ct
        );
        if (existing is null)
            _db.ShoutoutOverrides.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    TargetTwitchUserId = request.TargetTwitchUserId,
                    TargetDisplayName = request.TargetDisplayName,
                    MessageTemplate = request.MessageTemplate.Trim(),
                }
            );
        else
        {
            existing.TargetDisplayName = request.TargetDisplayName;
            existing.MessageTemplate = request.MessageTemplate.Trim();
        }
        await _db.SaveChangesAsync(ct);
        await PublishShoutoutsChangedAsync(
            broadcasterId,
            request.TargetTwitchUserId,
            existing is null ? "created" : "updated",
            ct
        );
        return NoContent();
    }

    /// <summary>Removes this broadcaster's own shoutout line for one target — future shoutouts fall back to
    /// the target's own template, then this channel's default.</summary>
    [StreamerSettings]
    [RequireAction("moderation:shoutout")]
    [NotDestructive(
        "Deletes one shoutout-override row; no other entity carries an FK to it, and the target's own "
            + "ShoutoutTemplate / this channel's default remain unaffected."
    )]
    [HttpDelete("shoutout-overrides/{targetTwitchUserId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteShoutoutOverride(
        string channelId,
        string targetTwitchUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        ShoutoutOverride? existing = await _db.ShoutoutOverrides.FirstOrDefaultAsync(
            o => o.BroadcasterId == broadcasterId && o.TargetTwitchUserId == targetTwitchUserId,
            ct
        );
        if (existing is null)
            return NotFoundResponse("No shoutout override found for this target.");

        _db.ShoutoutOverrides.Remove(existing);
        await _db.SaveChangesAsync(ct);
        await PublishShoutoutsChangedAsync(broadcasterId, targetTwitchUserId, "deleted", ct);
        return NoContent();
    }
}
