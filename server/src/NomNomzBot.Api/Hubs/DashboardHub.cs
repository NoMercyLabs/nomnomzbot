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

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs;

[Authorize]
public class DashboardHub : Hub<IDashboardClient>
{
    // connectionId -> channelId -> the event CLASSES this connection subscribed for that channel. A dashboard
    // connection may watch MANY channels at once (chat-client multi-watch: a moderator monitoring several
    // channels' chat/events in one session), each with its own class set (BUILD item 5 — a chat-only pane
    // need not receive live-ops/music pushes). SignalR groups fan the pushes; this map is the authoritative
    // per-connection record of exactly which groups were joined, so LeaveChannel drops one channel's base +
    // class groups and disconnect cleans up everything (not just the most recent join).
    private static readonly ConcurrentDictionary<
        string,
        ConcurrentDictionary<string, IReadOnlyList<string>>
    > _connectionChannels = new();
    private readonly IChannelRegistry _registry;
    private readonly ILogger<DashboardHub> _logger;
    private readonly IChatProvider _chat;
    private readonly IChannelAccessService _access;
    private readonly IActionAuthorizationService _authorization;
    private readonly IOperatorChatSender _operatorSender;
    private readonly IExternalChatRelay _externalChat;
    private readonly IChatSenderPolicy _senderPolicy;

    public DashboardHub(
        IChannelRegistry registry,
        ILogger<DashboardHub> logger,
        IChatProvider chat,
        IChannelAccessService access,
        IActionAuthorizationService authorization,
        IOperatorChatSender operatorSender,
        IExternalChatRelay externalChat,
        IChatSenderPolicy senderPolicy
    )
    {
        _senderPolicy = senderPolicy;
        _externalChat = externalChat;
        _registry = registry;
        _logger = logger;
        _chat = chat;
        _access = access;
        _authorization = authorization;
        _operatorSender = operatorSender;
    }

    private string? CallerId => Context.UserIdentifier ?? Context.User?.FindFirst("sub")?.Value;

    public override async Task OnConnectedAsync()
    {
        _logger.LogDebug("Dashboard connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (
            _connectionChannels.TryRemove(
                Context.ConnectionId,
                out ConcurrentDictionary<string, IReadOnlyList<string>>? channels
            )
        )
        {
            foreach ((string broadcasterId, IReadOnlyList<string> classes) in channels)
            {
                await RemoveFromChannelGroupsAsync(broadcasterId, classes);
                if (Guid.TryParse(broadcasterId, out Guid tenantId))
                    _registry.ReleaseMusicDemand(tenantId, Context.ConnectionId);
            }
        }
        await _externalChat.DisconnectAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Joins a channel with EVERY push class — the universal dashboard shell wants everything.</summary>
    public Task<JoinChannelResponse> JoinChannel(string broadcasterId) =>
        JoinChannelCoreAsync(broadcasterId, DashboardEventClasses.All);

    /// <summary>
    /// Joins a channel subscribing only the given push classes (BUILD item 5 — e.g. a chat-only pane passes
    /// <c>["chat"]</c> and never receives live-ops/music traffic). Core pushes (stream status, config /
    /// permission / reward invalidations, alerts) are always on. Re-joining the same channel REPLACES its
    /// class set. Unknown class keys fail honestly rather than silently subscribing to nothing.
    /// </summary>
    public async Task<JoinChannelResponse> Subscribe(string broadcasterId, string[] eventClasses)
    {
        string[] invalid = [.. eventClasses.Where(c => !DashboardEventClasses.IsValid(c))];
        if (invalid.Length > 0)
            return new(
                false,
                $"Unknown event class(es): {string.Join(", ", invalid)}. "
                    + $"Valid: {string.Join(", ", DashboardEventClasses.All)}.",
                null
            );

        return await JoinChannelCoreAsync(
            broadcasterId,
            [.. eventClasses.Distinct(StringComparer.Ordinal)]
        );
    }

    private async Task<JoinChannelResponse> JoinChannelCoreAsync(
        string broadcasterId,
        IReadOnlyList<string> eventClasses
    )
    {
        string? userId = CallerId;
        if (userId == null)
            return new(false, "Not authenticated", null);

        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return new(false, "Access denied", null);

        // Every push targets the dashed-Guid group name, whichever form the client joined with.
        broadcasterId = tenantId.ToString();
        if (!await _access.CanResolveTenantAsync(userId, broadcasterId))
            return new(false, "Access denied", null);

        ChannelContext? ctx = _registry.Get(tenantId);
        eventClasses = await GrantedClassesAsync(userId, tenantId, eventClasses);

        ConcurrentDictionary<string, IReadOnlyList<string>> channels = _connectionChannels.GetOrAdd(
            Context.ConnectionId,
            static _ => new()
        );

        // A re-join replaces the channel's class set — drop groups no longer wanted before adding.
        if (channels.TryGetValue(broadcasterId, out IReadOnlyList<string>? previous))
            foreach (string stale in previous.Except(eventClasses, StringComparer.Ordinal))
                await Groups.RemoveFromGroupAsync(
                    Context.ConnectionId,
                    DashboardEventClasses.ClassGroup(broadcasterId, stale)
                );

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            DashboardEventClasses.BaseGroup(broadcasterId)
        );
        foreach (string eventClass in eventClasses)
            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                DashboardEventClasses.ClassGroup(broadcasterId, eventClass)
            );
        channels[broadcasterId] = eventClasses;

        // Fast music-poll cadence only while someone is actually subscribed to the music class for this
        // channel (a re-join that drops the class, e.g. switching to a chat-only pane, releases it).
        if (tenantId != Guid.Empty)
        {
            if (eventClasses.Contains(DashboardEventClasses.Music, StringComparer.Ordinal))
                _registry.TouchMusicDemand(tenantId, Context.ConnectionId);
            else
                _registry.ReleaseMusicDemand(tenantId, Context.ConnectionId);
        }

        _logger.LogDebug(
            "Connection {C} joined channel {B} (classes: {Classes})",
            Context.ConnectionId,
            broadcasterId,
            string.Join(",", eventClasses)
        );

        StreamStatusDto status = (ctx != null) switch
        {
            true => new(
                ctx.IsLive,
                ctx.CurrentStreamId,
                ctx.CurrentTitle,
                ctx.CurrentGame,
                ctx.WentLiveAt?.ToString("O")
            ),
            false => new StreamStatusDto(false, null, null, null, null),
        };

        return new(true, null, status, eventClasses);
    }

    /// <summary>Gate 2 per class: keeps only the classes whose read action the caller holds in this channel.</summary>
    private async Task<IReadOnlyList<string>> GrantedClassesAsync(
        string userId,
        Guid tenantId,
        IReadOnlyList<string> requested
    )
    {
        if (tenantId == Guid.Empty || !Guid.TryParse(userId, out Guid callerId))
            return [];
        List<string> granted = [];
        foreach (string eventClass in requested)
        {
            Result<bool> allowed = await _authorization.AuthorizeActionAsync(
                callerId,
                tenantId,
                DashboardEventClasses.ReadActionFor(eventClass)
            );
            if (allowed is { IsSuccess: true, Value: true })
                granted.Add(eventClass);
        }
        return granted;
    }

    /// <summary>
    /// Joins the viewer-safe <c>viewer-music:{channel}</c> group: any signed-in user receives the channel's
    /// <c>sr_queue_changed</c> and <c>MusicStateChanged</c> pushes (the data the public song-request page
    /// already shows) and nothing else. The gated <c>music</c> class is untouched. SignalR drops the group
    /// membership on disconnect.
    /// </summary>
    public async Task<JoinChannelResponse> JoinViewerMusic(string broadcasterId)
    {
        if (CallerId == null)
            return new(false, "Not authenticated", null);

        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return new(false, "Access denied", null);

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            DashboardEventClasses.ViewerMusicGroup(tenantId.ToString())
        );
        return new(true, null, null);
    }

    public async Task LeaveViewerMusic(string broadcasterId)
    {
        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return;

        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            DashboardEventClasses.ViewerMusicGroup(tenantId.ToString())
        );
    }

    /// <summary>
    /// Joins the viewer chat group <c>viewer-chat:{channel}</c> (chat-client.md §9a): live chat lines plus the
    /// deletion pushes with the moderator emptied. Needs <c>chat:viewer:read</c>, which the owner can raise to
    /// switch viewer chat off.
    /// </summary>
    public async Task<JoinChannelResponse> JoinViewerChat(string broadcasterId)
    {
        string? userId = CallerId;
        if (userId is null || !Guid.TryParse(userId, out Guid callerId))
            return new(false, "Not authenticated", null);

        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return new(false, "Access denied", null);

        if (!await _access.CanResolveTenantAsync(userId, tenantId.ToString()))
            return new(false, "Access denied", null);

        Result<bool> allowed = await _authorization.AuthorizeActionAsync(
            callerId,
            tenantId,
            "chat:viewer:read"
        );
        if (allowed is not { IsSuccess: true, Value: true })
            return new(false, "Access denied", null);

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            ViewerChatEvents.Group(tenantId.ToString())
        );
        return new(true, null, null);
    }

    /// <summary>
    /// Reads the chat of any Twitch channel, keyed by its Twitch broadcaster id, on the caller's own token
    /// (chat-client.md "Any Twitch channel"). Any signed-in user may: Twitch decides what the token can read.
    /// The lines arrive as <c>ExternalChatEvent</c> on this connection only.
    /// </summary>
    public async Task<TwitchChatJoinResponse> JoinTwitchChat(string twitchBroadcasterId)
    {
        string? userId = CallerId;
        if (userId is null || !Guid.TryParse(userId, out Guid callerId))
            return new(false, "Not authenticated", TwitchErrorCodes.Unauthorized, null);

        if (
            string.IsNullOrWhiteSpace(twitchBroadcasterId)
            || !twitchBroadcasterId.All(char.IsAsciiDigit)
        )
            return new(false, "Unknown channel", TwitchErrorCodes.NotFound, null);

        Result joined = await _externalChat.JoinAsync(
            callerId,
            Context.ConnectionId,
            twitchBroadcasterId,
            Context.ConnectionAborted
        );
        if (joined.IsSuccess)
            return new(true, null, null, null);

        string? missingScope =
            joined.ErrorCode == TwitchErrorCodes.MissingScope ? TwitchScopes.UserReadChat : null;
        return new(
            false,
            joined.ErrorMessage ?? "Could not open this chat",
            joined.ErrorCode,
            missingScope
        );
    }

    /// <summary>
    /// Sends one chat line to any Twitch channel by its Twitch id, as the caller on their own token
    /// (chat-client.md "Any Twitch channel", Send). Never the bot. Twitch decides whether the caller may speak.
    /// </summary>
    public async Task<TwitchChatSendResponse> SendTwitchChatMessage(
        string twitchBroadcasterId,
        string message,
        string? replyToMessageId
    )
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 500)
            return new(false, "Message too long or empty", "invalid_message", null);

        if (
            string.IsNullOrWhiteSpace(twitchBroadcasterId)
            || !twitchBroadcasterId.All(char.IsAsciiDigit)
        )
            return new(false, "Unknown channel", TwitchErrorCodes.NotFound, null);

        if (CallerId is null || !Guid.TryParse(CallerId, out Guid callerId))
            return new(false, "Not authenticated", TwitchErrorCodes.Unauthorized, null);

        Result sent = await _operatorSender.SendToTwitchChannelAsync(
            callerId,
            twitchBroadcasterId,
            message.Trim(),
            replyToMessageId,
            Context.ConnectionAborted
        );
        if (sent.IsSuccess)
            return new(true, null, null, null);

        string? missingScope =
            sent.ErrorCode == TwitchErrorCodes.MissingScope ? TwitchScopes.UserWriteChat : null;
        return new(
            false,
            sent.ErrorMessage ?? "The message could not be sent to Twitch.",
            sent.ErrorCode,
            missingScope
        );
    }

    public Task LeaveTwitchChat(string twitchBroadcasterId) =>
        _externalChat.LeaveAsync(Context.ConnectionId, twitchBroadcasterId);

    public async Task LeaveViewerChat(string broadcasterId)
    {
        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return;

        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            ViewerChatEvents.Group(tenantId.ToString())
        );
    }

    public async Task LeaveChannel(string broadcasterId)
    {
        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return;

        broadcasterId = tenantId.ToString();
        IReadOnlyList<string> joinedClasses = DashboardEventClasses.All;
        if (
            _connectionChannels.TryGetValue(
                Context.ConnectionId,
                out ConcurrentDictionary<string, IReadOnlyList<string>>? channels
            )
        )
        {
            if (channels.TryRemove(broadcasterId, out IReadOnlyList<string>? tracked))
                joinedClasses = tracked;
            if (channels.IsEmpty)
                _connectionChannels.TryRemove(Context.ConnectionId, out _);
        }

        await RemoveFromChannelGroupsAsync(broadcasterId, joinedClasses);
        _registry.ReleaseMusicDemand(tenantId, Context.ConnectionId);
    }

    private async Task RemoveFromChannelGroupsAsync(
        string broadcasterId,
        IReadOnlyList<string> eventClasses
    )
    {
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            DashboardEventClasses.BaseGroup(broadcasterId)
        );
        foreach (string eventClass in eventClasses)
            await Groups.RemoveFromGroupAsync(
                Context.ConnectionId,
                DashboardEventClasses.ClassGroup(broadcasterId, eventClass)
            );
    }

    public async Task<SendMessageResponse> SendChatMessage(
        string broadcasterId,
        string message,
        string senderIdentity = "you"
    )
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 500)
            return new(false, "Message too long or empty", null);

        if (!GuidUlidCodec.TryDecode(broadcasterId, out Guid tenantId))
            return new(false, "Invalid channel", null);

        broadcasterId = tenantId.ToString();

        // Hubs cannot carry [RequireAction], so this enforces the SAME two gates the REST send path
        // (ChatController POST messages) gets from the middleware + attribute: Gate 1 entry
        // (CanResolveTenantAsync) and Gate 2 `chat:send` (Moderator floor) — sending in chat (as the operator by
        // default, or the bot) is a moderator action, never an any-authenticated-caller one.
        string? userId = CallerId;
        if (userId is null || !Guid.TryParse(userId, out Guid callerId))
            return new(false, "Not authenticated", null);

        if (!await _access.CanResolveTenantAsync(userId, broadcasterId))
            return new(false, "Access denied", null);

        Result<bool> allowed = await _authorization.AuthorizeActionAsync(
            callerId,
            tenantId,
            "chat:send"
        );
        if (!allowed.IsSuccess || !allowed.Value)
            return new(false, "Access denied", null);

        if (string.Equals(senderIdentity, "bot", StringComparison.OrdinalIgnoreCase))
        {
            // Refuse outright; never fall back to "you" (IChatSenderPolicy).
            Result botAllowed = await _senderPolicy.CanSendAsBotAsync(callerId, tenantId);
            if (botAllowed.IsFailure)
                return new(false, botAllowed.ErrorMessage, null);
        }

        try
        {
            // Honour the real outcome — a swallowed Helix failure (dead token, no connection, or the operator is
            // banned/timed-out here) returns a failure, and reporting success would LIE to the dashboard exactly
            // like the old {data:true} path. Default identity is the operator (their own account); "bot" sends as
            // the bot account instead (chat-client.md §3.1).
            bool sent;
            string? error = null;
            if (string.Equals(senderIdentity, "bot", StringComparison.OrdinalIgnoreCase))
            {
                sent = await _chat.SendMessageAsync(tenantId, message);
            }
            else
            {
                Result operatorResult = await _operatorSender.SendAsUserAsync(
                    callerId,
                    tenantId,
                    message,
                    null
                );
                sent = operatorResult.IsSuccess;
                error = operatorResult.ErrorMessage;
            }

            return sent switch
            {
                true => new(true, null, null),
                false => new SendMessageResponse(
                    false,
                    error ?? "The message could not be sent to Twitch.",
                    null
                ),
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send chat message for {B}", broadcasterId);
            return new(false, "Failed to send message", null);
        }
    }

    public Task<ActionResponse> TriggerAction(string broadcasterId, string action, object? data)
    {
        // Not wired to any business action yet. Returning success here would LIE to the dashboard —
        // the caller would believe the action ran when nothing happened. Fail honestly instead.
        _logger.LogWarning(
            "TriggerAction {Action} for {B} rejected: not implemented",
            action,
            broadcasterId
        );
        return Task.FromResult(new ActionResponse(false, "Not implemented."));
    }
}
