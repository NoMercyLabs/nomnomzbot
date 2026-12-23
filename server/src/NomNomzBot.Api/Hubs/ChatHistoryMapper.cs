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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Maps persisted chat rows (in the order given) to the SAME <see cref="DashboardChatMessageDto"/> the live hub
/// emits (chat-client.md §3.6), so scrollback and the live feed render identically. Shared by the operator chat
/// page and viewer chat (§9a).
/// </summary>
public static class ChatHistoryMapper
{
    public static async Task<List<DashboardChatMessageDto>> MapAsync(
        IApplicationDbContext db,
        IChatMessageDecorator decorator,
        IHubUserEnricher enricher,
        IChatHintService? hintService,
        Guid broadcasterId,
        string channelId,
        IReadOnlyList<ChatMessage> rows,
        CancellationToken ct
    )
    {
        // Null for a viewer or an overlay: hints are for the streamer's and moderators' dashboard only.
        IReadOnlyDictionary<string, ChatHints> hints = (hintService is null) switch
        {
            true => new Dictionary<string, ChatHints>(),
            false => await ResolveHintsAsync(db, hintService, broadcasterId, rows, ct),
        };
        // One lookup for the channel's Twitch id so the third-party emote adapters match this channel's OWN emote
        // set (chat-decoration spec §3.2). Empty when the channel row is missing: decoration then falls back to
        // global-only sets, like the live hub path on an unknown channel.
        string twitchBroadcasterId =
            await db
                .Channels.Where(c => c.Id == broadcasterId)
                .Select(c => c.TwitchChannelId)
                .FirstOrDefaultAsync(ct)
            ?? string.Empty;

        // Every viewer of the page in one batch, so the rows below do not each ask the database.
        await enricher.PrimeAsync(
            broadcasterId,
            rows.Where(row => row.Kind == "message")
                .SelectMany(row =>
                    new[]
                    {
                        (row.Provider, row.UserId),
                        (AuthEnums.Platform.Twitch, row.SourceChannelId ?? string.Empty),
                    }
                ),
            ct
        );

        // Sequential on purpose: each message stays on the SAME request-scoped DbContext one at a time, avoiding the
        // "second operation on this context" hazard a concurrent fan-out would risk. Both steps are cache-backed.
        List<DashboardChatMessageDto> messages = new(rows.Count);
        foreach (ChatMessage row in rows)
        {
            if (row.Kind != "message")
            {
                messages.Add(MapNativeRow(row, channelId));
                continue;
            }

            DecoratedChatMessage decorated = await decorator.DecorateAsync(
                ToDecorationEvent(row, twitchBroadcasterId),
                ct
            );
            HubUserEnrichment? enrichment = await enricher.EnrichAsync(
                broadcasterId,
                row.Provider,
                row.UserId,
                ct
            );
            (bool isBroadcaster, bool isModerator, bool isVip, bool isSubscriber) = ParseUserType(
                row.UserType
            );
            HubUserEnrichment? sourceChannel = string.IsNullOrEmpty(row.SourceChannelId) switch
            {
                true => null,
                false => await enricher.EnrichAsync(
                    broadcasterId,
                    AuthEnums.Platform.Twitch,
                    row.SourceChannelId,
                    ct
                ),
            };

            // The same audience split as the hints: no hint service means a viewer or an overlay.
            CommandOutcomeDto? stored = CommandOutcomeDto.FromStored(row.CommandOutcomeJson);
            CommandOutcomeDto? outcome = (hintService is null) switch
            {
                true => stored?.ForViewer(),
                false => stored,
            };

            messages.Add(
                new(
                    Id: row.Id,
                    ChannelId: channelId,
                    UserId: row.UserId,
                    DisplayName: row.DisplayName,
                    Username: row.Username,
                    Message: row.Message,
                    Fragments: [.. decorated.Fragments.Select(ChatFragmentMapper.MapFragment)],
                    UserType: row.UserType,
                    IsSubscriber: isSubscriber,
                    IsVip: isVip,
                    IsModerator: isModerator,
                    IsBroadcaster: isBroadcaster,
                    IsCheer: row.IsCheer,
                    IsCommand: row.IsCommand,
                    Badges: [.. decorated.Badges.Select(ChatFragmentMapper.MapBadge)],
                    BitsAmount: row.BitsAmount ?? 0,
                    Color: row.ColorHex,
                    MessageType: row.MessageType,
                    AnimationId: row.AnimationId,
                    ReplyToMessageId: row.ReplyToMessageId,
                    ReplyThreadParentMessageId: row.ReplyThreadParentMessageId,
                    ReplyParentMessageBody: row.ReplyParentMessageBody,
                    ReplyParentUserName: row.ReplyParentUserName,
                    Timestamp: row.CreatedAt.ToString("O"),
                    AvatarUrl: enrichment?.AvatarUrl,
                    Pronouns: enrichment?.Pronouns,
                    Provider: row.Provider,
                    IsArtist: row.Badges.Any(b => b.IsArtist),
                    SourceChannelId: row.SourceChannelId,
                    SourceChannelName: row.SourceChannelName,
                    Removed: row.DeletedAt is null ? null : "deleted",
                    Hints: hints.TryGetValue(row.Id, out ChatHints? found) switch
                    {
                        true => ChatHintsDto.From(found),
                        false => null,
                    },
                    SourceBadges: decorated
                        .SourceBadges?.Select(ChatFragmentMapper.MapBadge)
                        .ToList(),
                    SourceChannelAvatarUrl: sourceChannel?.AvatarUrl,
                    BotReplyKind: row.BotReplyKind,
                    AnswersMessageId: row.AnswersMessageId,
                    CommandOutcome: outcome
                )
            );
        }

        return messages;
    }

    public static DashboardChatMessageDto MapNativeRow(ChatMessage row, string channelId) =>
        new(
            Id: row.Id,
            ChannelId: channelId,
            UserId: row.UserId,
            DisplayName: row.DisplayName,
            Username: row.Username,
            Message: row.Message,
            Fragments: [],
            UserType: row.UserType,
            IsSubscriber: false,
            IsVip: false,
            IsModerator: false,
            IsBroadcaster: false,
            IsCheer: false,
            IsCommand: false,
            Badges: [],
            BitsAmount: 0,
            Color: row.ColorHex,
            MessageType: row.MessageType,
            AnimationId: row.AnimationId,
            ReplyToMessageId: null,
            ReplyThreadParentMessageId: null,
            ReplyParentMessageBody: null,
            ReplyParentUserName: null,
            Timestamp: row.CreatedAt.ToString("O"),
            Provider: row.Provider,
            Kind: row.Kind,
            NoticeType: row.NoticeType,
            SystemText: row.SystemText,
            AnnouncementColor: row.AnnouncementColor,
            SourceChannelId: row.SourceChannelId,
            SourceChannelName: row.SourceChannelName,
            SubTier: row.SubTier,
            CumulativeMonths: row.CumulativeMonths,
            GiftCount: row.GiftCount,
            RaidViewerCount: row.RaidViewerCount,
            RecipientUserId: row.RecipientUserId,
            RecipientDisplayName: row.RecipientDisplayName,
            HeldStatus: row.HeldStatus
        );

    // The hints of a whole page in one batch: the channel's timezone (its owner's) places the day boundary, and the
    // streams that overlap the page tell which stream each row was sent in (stored rows carry no stream id).
    private static async Task<IReadOnlyDictionary<string, ChatHints>> ResolveHintsAsync(
        IApplicationDbContext db,
        IChatHintService hintService,
        Guid broadcasterId,
        IReadOnlyList<ChatMessage> rows,
        CancellationToken ct
    )
    {
        if (rows.Count == 0)
            return new Dictionary<string, ChatHints>();

        string? timezone = await db
            .Channels.Where(c => c.Id == broadcasterId)
            .Join(db.Users, c => c.OwnerUserId, u => u.Id, (_, u) => u.Timezone)
            .FirstOrDefaultAsync(ct);
        DateTime first = rows.Min(r => r.CreatedAt);
        DateTime last = rows.Max(r => r.CreatedAt);
        List<(DateTime Start, DateTime? End)> streams = (
            await db
                .Streams.IgnoreQueryFilters()
                .Where(s =>
                    s.ChannelId == broadcasterId
                    && s.StartedAt != null
                    && s.StartedAt <= last
                    && (s.EndedAt == null || s.EndedAt >= first)
                )
                .Select(s => new { s.StartedAt, s.EndedAt })
                .ToListAsync(ct)
        )
            .Select(s => (s.StartedAt!.Value.UtcDateTime, s.EndedAt?.UtcDateTime))
            .ToList();

        return await hintService.ResolveAsync(
            broadcasterId,
            timezone,
            [
                // The bot's own line gets no hints, live or here.
                .. rows.Where(r => r.BotReplyKind == null)
                    .Select(r => new ChatHintRequest(
                        r.Id,
                        r.Provider,
                        r.UserId,
                        r.CreatedAt,
                        streams
                            .Where(s =>
                                s.Start <= r.CreatedAt && (s.End is null || s.End >= r.CreatedAt)
                            )
                            .Select(s => (DateTime?)s.Start)
                            .FirstOrDefault()
                    )),
            ],
            ct
        );
    }

    // Rebuilds the minimal ChatMessageReceivedEvent the decorator needs from a persisted (raw, un-enriched) row, so
    // the exact decorator pipeline of the live hub broadcast also decorates chat history.
    private static ChatMessageReceivedEvent ToDecorationEvent(
        ChatMessage row,
        string twitchBroadcasterId
    )
    {
        (bool isBroadcaster, bool isModerator, bool isVip, bool isSubscriber) = ParseUserType(
            row.UserType
        );

        return new()
        {
            BroadcasterId = row.BroadcasterId,
            MessageId = row.Id,
            TwitchBroadcasterId = twitchBroadcasterId,
            UserId = row.UserId,
            UserDisplayName = row.DisplayName,
            UserLogin = row.Username,
            Message = row.Message,
            Fragments = row.Fragments,
            Badges = row.Badges,
            SourceChannelId = row.SourceChannelId,
            SourceBadges = row.SourceBadges,
            ColorHex = row.ColorHex,
            MessageType = row.MessageType,
            AnimationId = row.AnimationId,
            IsSubscriber = isSubscriber,
            IsVip = isVip,
            IsArtist = row.Badges.Any(b => b.IsArtist),
            IsModerator = isModerator,
            IsBroadcaster = isBroadcaster,
            Bits = row.BitsAmount ?? 0,
            ReplyParentMessageId = row.ReplyToMessageId,
        };
    }

    // The reverse of ChatMessagePersistenceHandler.ResolveUserType's priority (broadcaster > moderator > vip >
    // subscriber), recovering the role flags the decorator's link-preview standing gate needs (chat-decoration §9·9).
    private static (
        bool IsBroadcaster,
        bool IsModerator,
        bool IsVip,
        bool IsSubscriber
    ) ParseUserType(string userType) =>
        userType switch
        {
            "broadcaster" => (true, false, false, false),
            "moderator" => (false, true, false, false),
            "vip" => (false, false, true, false),
            "subscriber" => (false, false, false, true),
            _ => (false, false, false, false),
        };
}
