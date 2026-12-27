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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Chat;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Chat message history, sending, moderation, and chat-mode settings for a channel — the
/// dashboard operator's chat page.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/chat")]
[Authorize]
[Tags("Chat")]
public class ChatController : BaseController
{
    private readonly IApplicationDbContext _db;
    private readonly IChatProvider _chat;
    private readonly ITwitchChatApi _chatApi;
    private readonly IChatMessageDecorator _decorator;
    private readonly ICurrentUserService _currentUser;
    private readonly IOperatorChatSender _operatorSender;
    private readonly IOperatorMessageDeleter _operatorDeleter;
    private readonly IChatEmoteCatalogue _emoteCatalogue;
    private readonly IHubUserEnricher _enricher;
    private readonly IChatSearchService _search;
    private readonly IChatThreadService _threads;
    private readonly IChatHintService _hints;
    private readonly IActionAuthorizationService _authorization;
    private readonly IChatSenderPolicy _senderPolicy;
    private readonly ChatEventHistory _events;

    public ChatController(
        IApplicationDbContext db,
        IChatProvider chat,
        ITwitchChatApi chatApi,
        IChatMessageDecorator decorator,
        ICurrentUserService currentUser,
        IOperatorChatSender operatorSender,
        IOperatorMessageDeleter operatorDeleter,
        IChatEmoteCatalogue emoteCatalogue,
        IHubUserEnricher enricher,
        IChatSearchService search,
        IChatThreadService threads,
        IChatHintService hints,
        IActionAuthorizationService authorization,
        IChatSenderPolicy senderPolicy,
        ChatEventHistory events
    )
    {
        _events = events;
        _senderPolicy = senderPolicy;
        _hints = hints;
        _db = db;
        _chat = chat;
        _chatApi = chatApi;
        _decorator = decorator;
        _currentUser = currentUser;
        _operatorSender = operatorSender;
        _operatorDeleter = operatorDeleter;
        _emoteCatalogue = emoteCatalogue;
        _enricher = enricher;
        _search = search;
        _threads = threads;
        _authorization = authorization;
    }

    // ── DTOs ──────────────────────────────────────────────────────────────────

    // Chat history (GET messages) returns the SAME DashboardChatMessageDto the live DashboardHub broadcast emits
    // (chat-client.md §3.6 / §9·9) — one decorated + enriched shape (fragments, badges, pronouns, avatar, real
    // timestamp), so scrollback and the live feed render identically with no drift.

    // One page of a chat-history search: matches newest first, plus the opaque cursor to continue further back
    // (null once the scan has reached the channel's first stored message).
    public record ChatSearchResultDto(List<DashboardChatMessageDto> Messages, string? NextCursor);

    // SenderIdentity ∈ "you" (default — the logged-in operator's own Twitch account) | "bot" (the bot account).
    public record SendChatMessageRequest(
        string Message,
        string SenderIdentity = "you",
        string? ReplyToMessageId = null
    );

    // Twitch's id of a sent message, so the chat page can match the live copy to the line it already shows.
    // Null for a bot send, whose id the bot path does not report.
    public record ChatSendReceiptDto(string? MessageId);

    // What the composer may offer this caller: CanSendAsBot is true only for the broadcaster of a channel with
    // its own custom bot (IChatSenderPolicy). The composer shows the You/Bot choice only when it is true.
    public record ChatSenderOptionsDto(bool CanSendAsBot);

    // One composer-catalogue emote — the ChatEmote shape flattened for the wire (camelCase via the API's JSON
    // options). Provider ∈ Twitch|Bttv|Ffz|SevenTv; Urls keyed by scale "1".."4"; ZeroWidth stacks 7TV overlays.
    public record ChatEmoteCatalogueDto(
        string Code,
        string Provider,
        IReadOnlyDictionary<string, string> Urls,
        bool Animated,
        bool ZeroWidth,
        string? SetId,
        string? Id = null,
        string? Type = null,
        int? Tier = null,
        string? Origin = null,
        string? OwnerId = null,
        string? OwnerLogin = null,
        string? OwnerName = null,
        string? OwnerAvatarUrl = null,
        IReadOnlyDictionary<string, string>? StaticUrls = null
    )
    {
        public static ChatEmoteCatalogueDto From(ChatEmote e) =>
            new(
                e.Code,
                e.Provider.ToString(),
                e.Urls,
                e.Animated,
                e.ZeroWidth,
                e.SetId,
                e.Id,
                e.Type,
                e.Tier,
                e.Origin?.ToString().ToLowerInvariant(),
                e.OwnerChannel?.Id,
                e.OwnerChannel?.Login,
                e.OwnerChannel?.DisplayName,
                e.OwnerChannel?.AvatarUrl,
                e.StaticUrls ?? e.Urls
            );
    }

    // Mirrors Twitch's real Helix chat-settings surface (twitch-helix.md §3.2 / ITwitchChatApi) — every
    // field here is genuinely sent to and read back from Twitch, never persisted locally. UniqueChatMode
    // is Twitch's R9K/unique-message mode; NonModeratorChatDelay(Duration) is the "add a delay to chat
    // for non-moderators" toggle — both were previously missing from this DTO entirely (S066d).
    public record ChatSettingsDto(
        bool SlowMode,
        int SlowModeDelay,
        bool SubscriberOnly,
        bool EmotesOnly,
        bool FollowersOnly,
        int FollowersOnlyDuration,
        bool UniqueChatMode,
        bool NonModeratorChatDelay,
        int NonModeratorChatDelayDuration
    );

    private static ChatSettingsDto ToDto(TwitchChatSettings settings) =>
        new(
            SlowMode: settings.SlowMode,
            SlowModeDelay: settings.SlowModeWaitTime ?? 0,
            SubscriberOnly: settings.SubscriberMode,
            EmotesOnly: settings.EmoteMode,
            FollowersOnly: settings.FollowerMode,
            FollowersOnlyDuration: settings.FollowerModeDuration ?? 0,
            UniqueChatMode: settings.UniqueChatMode,
            NonModeratorChatDelay: settings.NonModeratorChatDelay ?? false,
            NonModeratorChatDelayDuration: settings.NonModeratorChatDelayDuration ?? 0
        );

    private static UpdateChatSettingsRequest ToUpdateRequest(ChatSettingsDto dto) =>
        new(
            EmoteMode: dto.EmotesOnly,
            FollowerMode: dto.FollowersOnly,
            FollowerModeDuration: dto.FollowersOnly ? dto.FollowersOnlyDuration : null,
            NonModeratorChatDelay: dto.NonModeratorChatDelay,
            NonModeratorChatDelayDuration: dto.NonModeratorChatDelay switch
            {
                true => dto.NonModeratorChatDelayDuration,
                false => null,
            },
            SlowMode: dto.SlowMode,
            SlowModeWaitTime: dto.SlowMode ? dto.SlowModeDelay : null,
            SubscriberMode: dto.SubscriberOnly,
            UniqueChatMode: dto.UniqueChatMode
        );

    // ── GET safety-status ─────────────────────────────────────────────────────

    /// <summary>
    /// How safe chat is right now: a level (Calm, Watch, Raid, Over) and four live meters over the last
    /// 60 seconds. Held in memory; the hub pushes the same shape as <c>chat_safety_status</c>.
    /// </summary>
    [RequireAction("moderation:read")]
    [HttpGet("safety-status")]
    [ProducesResponseType<StatusResponseDto<ChatSafetyStatusDto>>(StatusCodes.Status200OK)]
    public IActionResult GetSafetyStatus(string channelId, [FromServices] IChatSafetyMeter meter)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<ChatSafetyStatusDto> { Data = meter.Snapshot(broadcasterId) }
        );
    }

    // ── GET messages ──────────────────────────────────────────────────────────

    /// <summary>Get recent chat messages for the dashboard's chat feed, returned oldest first.</summary>
    [RequireAction("chat:read")]
    [HttpGet("messages")]
    [ProducesResponseType<StatusResponseDto<List<DashboardChatMessageDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetMessages(
        string channelId,
        [FromQuery] int limit = 50,
        CancellationToken ct = default
    )
    {
        limit = Math.Clamp(limit, 1, 200);

        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        bool canReadHeld = await CanReadHeldAsync(broadcasterId, ct);
        List<ChatMessage> rows = await _db
            .ChatMessages.IgnoreQueryFilters()
            .Where(m => m.BroadcasterId == broadcasterId && (m.Kind != "held" || canReadHeld))
            .OrderByDescending(m => m.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);

        // Chronological order (oldest first), matching the hub's live-append order.
        rows.Reverse();

        List<DashboardChatMessageDto> messages = await MapToDtosAsync(
            broadcasterId,
            channelId,
            rows,
            ct
        );
        List<DashboardChatMessageDto> lines = await _events.MergeAsync(
            broadcasterId,
            messages,
            limit,
            ChatAudience.Team,
            ct
        );

        return Ok(new StatusResponseDto<List<DashboardChatMessageDto>> { Data = lines });
    }

    // ── GET thread ────────────────────────────────────────────────────────────

    /// <summary>Get the complete stored reply thread containing this message, oldest first.</summary>
    [RequireAction("chat:read")]
    [HttpGet("messages/{messageId}/thread")]
    [ProducesResponseType<StatusResponseDto<List<DashboardChatMessageDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetThread(
        string channelId,
        string messageId,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<IReadOnlyList<ChatMessage>> result = await _threads.ReadAsync(
            broadcasterId,
            messageId,
            ct
        );
        if (result.IsFailure)
            return NotFoundResponse(result.ErrorMessage, result.ErrorCode);

        List<DashboardChatMessageDto> messages = await MapToDtosAsync(
            broadcasterId,
            channelId,
            result.Value.ToList(),
            ct
        );
        return Ok(new StatusResponseDto<List<DashboardChatMessageDto>> { Data = messages });
    }

    // ── GET search ────────────────────────────────────────────────────────────

    /// <summary>
    /// Fuzzy-search the channel's whole stored chat history, newest first. A page may come back short with a
    /// <c>nextCursor</c> (the scan is bounded per request); pass it as <c>before</c> to continue until it is null.
    /// </summary>
    [RequireAction("chat:read")]
    [HttpGet("search")]
    [ProducesResponseType<StatusResponseDto<ChatSearchResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchMessages(
        string channelId,
        [FromQuery] string? q = null,
        [FromQuery] int limit = 50,
        [FromQuery] string? before = null,
        CancellationToken ct = default
    )
    {
        limit = Math.Clamp(limit, 1, 200);

        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<ChatSearchPage> result = await _search.SearchAsync(
            broadcasterId,
            q ?? string.Empty,
            limit,
            before,
            ct
        );
        if (result.IsFailure)
            return BadRequestResponse(result.ErrorMessage, result.ErrorCode);

        bool canReadHeld = await CanReadHeldAsync(broadcasterId, ct);
        List<DashboardChatMessageDto> messages = await MapToDtosAsync(
            broadcasterId,
            channelId,
            result.Value.Messages.Where(m => m.Kind != "held" || canReadHeld).ToList(),
            ct
        );

        return Ok(
            new StatusResponseDto<ChatSearchResultDto>
            {
                Data = new(messages, result.Value.NextCursor),
            }
        );
    }

    // ── GET users/{userId}/messages ───────────────────────────────────────────

    /// <summary>
    /// One person's full stored chat history in this channel, newest first, paged by an opaque keyset cursor
    /// (<c>before</c>; <c>nextCursor</c> is null at the first line). <c>userId</c> is the platform user id that
    /// <c>ChatMessage.UserId</c> stores (the Twitch id), or the internal User.Id the profile carries
    /// (<c>internalUserId</c>), which is resolved to the platform id first.
    /// </summary>
    [RequireAction("chat:read")]
    [HttpGet("users/{userId}/messages")]
    [ProducesResponseType<StatusResponseDto<ChatSearchResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserMessages(
        string channelId,
        string userId,
        [FromQuery] int limit = 50,
        [FromQuery] string? before = null,
        CancellationToken ct = default
    )
    {
        limit = Math.Clamp(limit, 1, 200);

        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        ChatSearchCursor? position = null;
        if (before is not null)
        {
            if (!ChatSearchCursor.TryDecode(before, out ChatSearchCursor decoded))
                return BadRequestResponse("Invalid cursor.", "invalid_cursor");

            position = decoded;
        }

        string? platformUserId = await ResolvePlatformUserIdAsync(userId, ct);
        if (platformUserId is null)
            return NotFoundResponse("User not found.");

        bool canReadHeld = await CanReadHeldAsync(broadcasterId, ct);
        IQueryable<ChatMessage> rows = _db.ChatMessages.Where(m =>
            m.BroadcasterId == broadcasterId
            && m.UserId == platformUserId
            && m.DeletedAt == null
            && (m.Kind != "held" || canReadHeld)
        );

        if (position is { } at)
            rows = rows.Where(m =>
                m.CreatedAt < at.CreatedAt
                || (m.CreatedAt == at.CreatedAt && m.Id.CompareTo(at.Id) < 0)
            );

        // One extra row tells whether an older page exists without a count query.
        List<ChatMessage> fetched = await rows.OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(limit + 1)
            .ToListAsync(ct);

        bool hasMore = fetched.Count > limit;
        List<ChatMessage> page = fetched.Take(limit).ToList();
        string? nextCursor = hasMore switch
        {
            true => new ChatSearchCursor(page[^1].CreatedAt, page[^1].Id).Encode(),
            false => null,
        };

        List<DashboardChatMessageDto> messages = await MapToDtosAsync(
            broadcasterId,
            channelId,
            page,
            ct
        );

        return Ok(new StatusResponseDto<ChatSearchResultDto> { Data = new(messages, nextCursor) });
    }

    // A ULID or Guid is the internal User.Id (resolved to its Twitch id); anything else is already a platform id.
    private async Task<string?> ResolvePlatformUserIdAsync(string userId, CancellationToken ct) =>
        GuidUlidCodec.TryDecode(userId, out Guid internalId) switch
        {
            true => await _db
                .Users.Where(u => u.Id == internalId)
                .Select(u => u.TwitchUserId)
                .FirstOrDefaultAsync(ct),
            false => userId,
        };

    private async Task<bool> CanReadHeldAsync(Guid broadcasterId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid callerId))
            return false;

        Result<bool> allowed = await _authorization.AuthorizeActionAsync(
            callerId,
            broadcasterId,
            "moderation:read",
            ct
        );
        return allowed is { IsSuccess: true, Value: true };
    }

    // Maps persisted rows to the SAME DashboardChatMessageDto the live hub emits (shared with viewer chat).
    private Task<List<DashboardChatMessageDto>> MapToDtosAsync(
        Guid broadcasterId,
        string channelId,
        IReadOnlyList<ChatMessage> rows,
        CancellationToken ct
    ) =>
        ChatHistoryMapper.MapAsync(
            _db,
            _decorator,
            _enricher,
            _hints,
            broadcasterId,
            channelId,
            rows,
            ct
        );

    // ── POST message (send as the operator, or the bot) ────────────────────────
    // The dashboard's REST send path — the same Helix Send Chat Message that DashboardHub.SendChatMessage
    // performs, exposed over REST so the chat page can send without holding a hub connection. Defaults to the
    // logged-in operator's own Twitch account (chat-client.md §3.1); SenderIdentity="bot" sends as the bot.

    /// <summary>Send a chat message to the channel — as the logged-in operator by default, or as the bot.</summary>
    [RequireAction("chat:send")]
    [HttpPost("messages")]
    [ProducesResponseType<StatusResponseDto<ChatSendReceiptDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendMessage(
        string channelId,
        [FromBody] SendChatMessageRequest request,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        string message = string.IsNullOrWhiteSpace(request.Message) switch
        {
            true => string.Empty,
            false => request.Message.Trim(),
        };
        if (message.Length == 0)
            return BadRequestResponse("Message cannot be empty.");
        if (message.Length > 500)
            return BadRequestResponse("Message exceeds the 500-character limit.");

        // "bot" sends as the bot account (bot-voice posts); the default "you" sends as the logged-in operator's
        // own Twitch identity, so a moderator appears as themselves in the channel (chat-client.md §3.1).
        if (string.Equals(request.SenderIdentity, "bot", StringComparison.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(_currentUser.UserId, out Guid botCallerId))
                return UnauthenticatedResponse();

            // Refuse outright; never fall back to "you" (IChatSenderPolicy).
            Result botAllowed = await _senderPolicy.CanSendAsBotAsync(
                botCallerId,
                broadcasterId,
                ct
            );
            if (botAllowed.IsFailure)
                return UnauthorizedResponse(botAllowed.ErrorMessage, botAllowed.ErrorCode);

            bool sent = await _chat.SendMessageAsync(broadcasterId, message, ct);
            if (!sent)
                // The bot couldn't deliver the message to Twitch (no/unhealthy connection, dead token). Report it
                // honestly — a 503 the chat page surfaces — instead of a {data:true} that lies the send succeeded.
                return ServiceUnavailableResponse(
                    "The message could not be sent to Twitch. Your Twitch connection may need to be reconnected."
                );

            return Ok(new StatusResponseDto<ChatSendReceiptDto> { Data = new(null) });
        }

        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result<string> operatorResult = await _operatorSender.SendAsUserAsync(
            operatorUserId,
            broadcasterId,
            message,
            request.ReplyToMessageId,
            ct
        );

        // A failure carries the real Twitch reason (dead token, banned or timed out here, held by AutoMod).
        return TwitchResultResponse(
            operatorResult.Map(messageId => new ChatSendReceiptDto(messageId))
        );
    }

    // ── GET sender options (does the composer offer "send as the bot"?) ───────

    /// <summary>Whether the caller may send as the bot here: the broadcaster, with the channel's own custom bot.</summary>
    [RequireAction("chat:send")]
    [HttpGet("sender-options")]
    [ProducesResponseType<StatusResponseDto<ChatSenderOptionsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSenderOptions(
        string channelId,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!Guid.TryParse(_currentUser.UserId, out Guid callerId))
            return UnauthenticatedResponse();

        Result canSendAsBot = await _senderPolicy.CanSendAsBotAsync(callerId, broadcasterId, ct);
        return Ok(
            new StatusResponseDto<ChatSenderOptionsDto> { Data = new(canSendAsBot.IsSuccess) }
        );
    }

    // ── GET emote catalogue (composer autocomplete + inline rendering) ─────────

    /// <summary>Get the emotes usable in this channel for the composer, scoped to the sender identity
    /// (<paramref name="senderIdentity"/> = "you"|"bot", matching the You/Bot toggle): "you" → Twitch
    /// global+channel + the operator's own cross-channel emotes + BTTV/FFZ/7TV; "bot" → only what the bot can
    /// genuinely send (Twitch global + BTTV/FFZ/7TV), so the picker never offers emotes the bot cannot use.</summary>
    [RequireAction("chat:read")]
    [HttpGet("emotes")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChatEmoteCatalogueDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetEmotes(
        string channelId,
        [FromQuery] string? senderIdentity = null,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        // The user-emotes source is the LOGGED-IN OPERATOR's own cross-channel emotes (their personal
        // subscriptions), fetched on their token — so it must be keyed to the operator, not the tenant channel,
        // to be correct on a channel they moderate (chat-client.md §3.2). Mirrors the operator send/delete paths.
        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        // "bot" (case-insensitive) narrows the catalogue to the bot's usable set; anything else — including the
        // default — is the operator's own composer, matching the SendChatMessageRequest.SenderIdentity contract.
        ChatEmoteSender sender = string.Equals(
            senderIdentity,
            "bot",
            StringComparison.OrdinalIgnoreCase
        ) switch
        {
            true => ChatEmoteSender.Bot,
            false => ChatEmoteSender.Operator,
        };

        Result<IReadOnlyList<ChatEmote>> catalogue = await _emoteCatalogue.GetForChannelAsync(
            broadcasterId,
            operatorUserId,
            sender,
            ct
        );
        if (catalogue.IsFailure)
            return TwitchResultResponse(catalogue);

        List<ChatEmoteCatalogueDto> emotes =
        [
            .. catalogue.Value.Select(ChatEmoteCatalogueDto.From),
        ];
        return Ok(new StatusResponseDto<IReadOnlyList<ChatEmoteCatalogueDto>> { Data = emotes });
    }

    // ── DELETE message (moderation quick-action) ───────────────────────────────

    /// <summary>Delete a chat message — a moderator's quick-action from the dashboard's chat page, attributed to them.</summary>
    [RequireAction("moderation:delete_message")]
    [NotDestructive(
        "Removes one chat message on the platform; no entity carries a ChatMessageId FK."
    )]
    [HttpDelete("messages/{messageId}")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteMessage(
        string channelId,
        string messageId,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (string.IsNullOrWhiteSpace(messageId))
            return BadRequestResponse("Missing message id.");

        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        // Delete AS THE LOGGED-IN OPERATOR (their own token, moderator_id = them) so Twitch attributes the removal to
        // the moderator who clicked — not the broadcaster (chat-client.md §3.5). Mirrors the operator send path above;
        // the bot's IChatProvider stays the automation (pipeline / AutoMod) delete path.
        Result result = await _operatorDeleter.DeleteAsUserAsync(
            operatorUserId,
            broadcasterId,
            messageId,
            ct
        );

        // Edge case ONLY: the operator has no linked Twitch identity to act as (no usable operator token). Rather than
        // fail the moderation outright, fall back to the tenant delete (broadcaster's token, broadcaster as moderator_id).
        // This is the single path that mis-attributes to the broadcaster, and only when acting AS the operator is
        // impossible — every other failure is surfaced honestly below, never a silent broadcaster-attributed retry.
        if (result is { IsFailure: true, ErrorCode: TwitchErrorCodes.NoToken })
        {
            bool deleted = await _chat.DeleteMessageAsync(broadcasterId, messageId, ct);
            if (!deleted)
                return ConflictResponse(
                    "The message was not deleted: the channel has no usable token or the platform refused.",
                    TwitchErrorCodes.Conflict
                );
            await _operatorDeleter.RecordDeletionAsync(
                operatorUserId,
                broadcasterId,
                messageId,
                ct
            );
            return Ok(new StatusResponseDto<bool> { Data = true });
        }

        if (result.IsFailure)
            return TwitchResultResponse(result);

        return Ok(new StatusResponseDto<bool> { Data = true });
    }

    // ── GET settings ─────────────────────────────────────────────────────────

    /// <summary>Get the channel's real Twitch chat-mode settings (slow mode, sub-only, emote-only, followers-only, unique/R9K, non-mod delay).</summary>
    [RequireAction("moderation:chat:settings:read")]
    [HttpGet("settings")]
    [ProducesResponseType<StatusResponseDto<ChatSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSettings(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchChatSettings> result = await _chatApi.GetChatSettingsAsync(broadcasterId, ct);
        if (result.IsFailure)
            return TwitchResultResponse(result);

        return Ok(new StatusResponseDto<ChatSettingsDto> { Data = ToDto(result.Value) });
    }

    // ── PUT settings ──────────────────────────────────────────────────────────

    /// <summary>Replace the channel's chat-mode settings — sent straight to Twitch via Update Chat Settings.</summary>
    [RequireAction("moderation:chat:settings:write")]
    [HttpPut("settings")]
    [ProducesResponseType<StatusResponseDto<ChatSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSettings(
        string channelId,
        [FromBody] ChatSettingsDto request,
        CancellationToken ct
    ) => await SaveSettings(channelId, request, ct);

    // ── PATCH settings (partial update) ───────────────────────────────────────

    /// <summary>Partially update the channel's chat-mode settings, merging only the supplied fields, then sending the merged result to Twitch.</summary>
    [RequireAction("moderation:chat:settings:write")]
    [HttpPatch("settings")]
    [ProducesResponseType<StatusResponseDto<ChatSettingsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PatchSettings(
        string channelId,
        [FromBody] JsonElement patch,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchChatSettings> existing = await _chatApi.GetChatSettingsAsync(
            broadcasterId,
            ct
        );
        if (existing.IsFailure)
            return TwitchResultResponse(existing);

        ChatSettingsDto current = ToDto(existing.Value);

        bool slowMode = patch.TryGetProperty("slowMode", out JsonElement sm) switch
        {
            true => sm.GetBoolean(),
            false => current.SlowMode,
        };
        int slowModeDelay = patch.TryGetProperty("slowModeDelay", out JsonElement smd) switch
        {
            true => smd.GetInt32(),
            false => current.SlowModeDelay,
        };
        bool subscriberOnly = patch.TryGetProperty("subscriberOnly", out JsonElement so) switch
        {
            true => so.GetBoolean(),
            false => current.SubscriberOnly,
        };
        bool emotesOnly = patch.TryGetProperty("emotesOnly", out JsonElement eo) switch
        {
            true => eo.GetBoolean(),
            false => current.EmotesOnly,
        };
        bool followersOnly = patch.TryGetProperty("followersOnly", out JsonElement fo) switch
        {
            true => fo.GetBoolean(),
            false => current.FollowersOnly,
        };
        int followersOnlyDuration = patch.TryGetProperty(
            "followersOnlyDuration",
            out JsonElement fod
        ) switch
        {
            true => fod.GetInt32(),
            false => current.FollowersOnlyDuration,
        };
        bool uniqueChatMode = patch.TryGetProperty("uniqueChatMode", out JsonElement ucm) switch
        {
            true => ucm.GetBoolean(),
            false => current.UniqueChatMode,
        };
        bool nonModeratorChatDelay = patch.TryGetProperty(
            "nonModeratorChatDelay",
            out JsonElement nmcd
        ) switch
        {
            true => nmcd.GetBoolean(),
            false => current.NonModeratorChatDelay,
        };
        int nonModeratorChatDelayDuration = patch.TryGetProperty(
            "nonModeratorChatDelayDuration",
            out JsonElement nmcdd
        ) switch
        {
            true => nmcdd.GetInt32(),
            false => current.NonModeratorChatDelayDuration,
        };

        ChatSettingsDto merged = new(
            slowMode,
            slowModeDelay,
            subscriberOnly,
            emotesOnly,
            followersOnly,
            followersOnlyDuration,
            uniqueChatMode,
            nonModeratorChatDelay,
            nonModeratorChatDelayDuration
        );
        return await SaveSettings(channelId, merged, ct);
    }

    private async Task<IActionResult> SaveSettings(
        string channelId,
        ChatSettingsDto settings,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<TwitchChatSettings> result = await _chatApi.UpdateChatSettingsAsync(
            broadcasterId,
            ToUpdateRequest(settings),
            ct
        );
        if (result.IsFailure)
            return TwitchResultResponse(result);

        return Ok(new StatusResponseDto<ChatSettingsDto> { Data = ToDto(result.Value) });
    }

    // ── Announcement ──────────────────────────────────────────────────────────

    public record AnnounceRequest(string Message, string? Color = null);

    /// <summary>Send a Twitch chat announcement message with an optional highlight color.</summary>
    [RequireAction("chat:announce")]
    [HttpPost("announce")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Announce(
        string channelId,
        [FromBody] AnnounceRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = await _chatApi.SendAnnouncementAsync(
            broadcasterId,
            request.Message,
            request.Color,
            ct
        );
        return result.IsFailure ? TwitchResultResponse(result) : NoContent();
    }

    // ── Whisper (the chat page's /w) ──────────────────────────────────────────

    public record SendWhisperRequest(string ToTwitchUserId, string Message);

    /// <summary>Send a Twitch whisper from the logged-in operator's own account, as /w does in Twitch chat.</summary>
    [RequireAction("chat:send")]
    [HttpPost("whispers")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SendWhisper(
        string channelId,
        [FromBody] SendWhisperRequest request,
        [FromServices] ITwitchWhispersApi whispers,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out _))
            return BadRequestResponse("Invalid channel id.");

        string message = request.Message.Trim();
        if (message.Length == 0)
            return BadRequestResponse("A whisper cannot be empty.");

        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        Result result = await whispers.SendWhisperAsync(
            operatorUserId,
            request.ToTwitchUserId,
            message,
            ct
        );
        return result.IsFailure ? TwitchResultResponse(result) : NoContent();
    }
}
