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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Puts the stored channel events (follows, subs, raids, redemptions, polls) between the chat lines of a history
/// page, each at its own moment.
/// </summary>
public sealed class ChatEventHistory(
    IApplicationDbContext db,
    IHeldTextService heldText,
    IHubUserEnricher enricher
)
{
    private const string AnonymousName = "Anonymous";

    /// <summary>The newest <paramref name="limit"/> lines, messages and events counted together, oldest first.</summary>
    public async Task<List<DashboardChatMessageDto>> MergeAsync(
        Guid broadcasterId,
        List<DashboardChatMessageDto> messages,
        int limit,
        ChatAudience audience,
        CancellationToken ct
    )
    {
        List<ChannelEvent> rows = await ReadRowsAsync(broadcasterId, messages, limit, audience, ct);
        List<(ChannelEvent Row, StoredChatEvent Kind, ChannelEventData Data)> events =
        [
            .. rows.Select(row =>
                    (
                        Row: row,
                        Kind: StoredChatEvents.ByStoredType[row.Type],
                        Data: ChannelEventData.Parse(row.Data)
                    )
                )
                // A gifted recipient did not subscribe themselves; the gifter's own line covers them, as it does live.
                .Where(entry => !entry.Data.Flag("isGift")),
        ];
        await enricher.PrimeAsync(
            broadcasterId,
            events
                .Where(entry => NeedsViewer(entry.Kind, entry.Data))
                .Select(entry => (ProviderOf(entry.Data), UserId(entry.Data))),
            ct
        );

        List<DashboardChatMessageDto> lines = [.. messages];
        foreach ((ChannelEvent row, StoredChatEvent kind, ChannelEventData data) in events)
        {
            DashboardChatMessageDto line = await LineAsync(broadcasterId, row, kind, data, ct);
            if (!ChatEventTwins.IsTold(messages, line))
                lines.Add(line);
        }

        return [.. lines.OrderBy(ChatEventTwins.TimeOf).TakeLast(limit)];
    }

    private async Task<List<ChannelEvent>> ReadRowsAsync(
        Guid broadcasterId,
        List<DashboardChatMessageDto> messages,
        int limit,
        ChatAudience audience,
        CancellationToken ct
    )
    {
        List<string> types = StoredChatEvents.TypesFor(audience);
        IQueryable<ChannelEvent> query = db
            .ChannelEvents.AsNoTracking()
            .Where(row => row.ChannelId == broadcasterId && types.Contains(row.Type));

        // A full page starts at its oldest message. An event before that belongs to an older page.
        if (messages.Count >= limit)
        {
            DateTime oldest = messages.Min(ChatEventTwins.TimeOf).UtcDateTime;
            query = query.Where(row => row.CreatedAt >= oldest);
        }

        // A message hides at most its own event, so twice the page always leaves enough events to fill it.
        return await query.OrderByDescending(row => row.CreatedAt).Take(limit * 2).ToListAsync(ct);
    }

    private static string ProviderOf(ChannelEventData data) =>
        data.Text("provider") ?? AuthEnums.Platform.Twitch;

    private async Task<DashboardChatMessageDto> LineAsync(
        Guid broadcasterId,
        ChannelEvent row,
        StoredChatEvent kind,
        ChannelEventData data,
        CancellationToken ct
    )
    {
        DateTimeOffset at = MomentOf(row, data);
        string provider = ProviderOf(data);
        HubUserEnrichment? viewer = null;
        if (NeedsViewer(kind, data))
            viewer = await enricher.EnrichAsync(broadcasterId, provider, UserId(data), ct);
        (string userId, string name) = Person(kind, data, viewer);
        if (await IsNameHeldAsync(broadcasterId, kind, data, provider, at, ct))
            name = kind.HeldNamePlaceholder ?? name;

        DashboardChatMessageDto line = new(
            Id: $"event:{row.Id}",
            ChannelId: broadcasterId.ToString(),
            UserId: userId,
            DisplayName: name,
            Username: name,
            Message: string.Empty,
            Fragments: [],
            UserType: "viewer",
            IsSubscriber: false,
            IsVip: false,
            IsModerator: false,
            IsBroadcaster: false,
            IsCheer: false,
            IsCommand: false,
            Badges: [],
            BitsAmount: 0,
            Color: null,
            MessageType: "text",
            ReplyToMessageId: null,
            ReplyParentMessageBody: null,
            ReplyParentUserName: null,
            Timestamp: at.UtcDateTime.ToString("O"),
            Provider: provider,
            Kind: "event"
        );
        if (kind.IsRedemption)
            return line with
            {
                Id = $"redemption:{data.Text("redemptionId") ?? row.Id}",
                Username = data.Text("userLogin") ?? name,
                Kind = "message",
                MessageType = "redemption",
                Color = viewer?.Color,
                Redemption = new(
                    data.Text("kind") ?? "reward",
                    data.Text("rewardTitle", "title") ?? string.Empty,
                    data.Number("cost") ?? 0,
                    data.Text("costUnit") ?? "channel_points"
                ),
            };

        return line with
        {
            Event = new(
                kind.Type,
                data.Number(kind.AmountKeys),
                data.Text(kind.TitleKeys),
                data.Text("tier") is string tier ? TwitchSubTier.ToLabel(tier) : null,
                data.Number("cumulativeMonths", "months"),
                data.Text("amountDisplay"),
                data.Text("imageUrl")
            ),
        };
    }

    // A redemption line shows the viewer's chat color; an old row can hold the id without the name.
    private static bool NeedsViewer(StoredChatEvent kind, ChannelEventData data) =>
        kind.IsRedemption || (kind.IsPersonal && Name(data) is null);

    private static (string UserId, string Name) Person(
        StoredChatEvent kind,
        ChannelEventData data,
        HubUserEnrichment? viewer
    )
    {
        if (!kind.IsPersonal)
            return (string.Empty, string.Empty);

        if (data.Flag("isAnonymous", "anonymous"))
            return (string.Empty, AnonymousName);

        return (UserId(data), Name(data) ?? viewer?.DisplayName ?? string.Empty);
    }

    private static string UserId(ChannelEventData data) =>
        data.Text(
            "userId",
            "user.id",
            "gifterUserId",
            "fromUserId",
            "toUserId",
            "fromBroadcasterId"
        ) ?? string.Empty;

    private static string? Name(ChannelEventData data) =>
        data.Text(
            "userDisplayName",
            "user",
            "gifterDisplayName",
            "fromDisplayName",
            "toDisplayName",
            "fromBroadcasterDisplayName"
        );

    // The live push checks the same names before it shows them (FollowBroadcastHandler, RaidBroadcastHandler).
    private async Task<bool> IsNameHeldAsync(
        Guid broadcasterId,
        StoredChatEvent kind,
        ChannelEventData data,
        string provider,
        DateTimeOffset at,
        CancellationToken ct
    )
    {
        if (kind.HeldNamePlaceholder is null || provider != AuthEnums.Platform.Twitch)
            return false;

        string?[] names = [Name(data), data.Text("userLogin", "fromLogin")];
        foreach (string name in names.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            if (await heldText.IsChatLineHeldAsync(broadcasterId, UserId(data), name, at, ct))
                return true;

        return false;
    }

    // The journal fold can write a row long after the event; the event's own moment is in its data.
    private static DateTimeOffset MomentOf(ChannelEvent row, ChannelEventData data)
    {
        bool isKnown = DateTimeOffset.TryParse(
            data.Text("occurredAt"),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out DateTimeOffset occurredAt
        );
        return isKnown ? occurredAt : new(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc));
    }
}
