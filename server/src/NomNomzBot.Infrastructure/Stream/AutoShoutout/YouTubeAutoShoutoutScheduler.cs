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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Stream.AutoShoutout;

/// <summary>
/// The auto shoutout for a YouTube chatter, with the same rules as <see cref="AutoShoutoutScheduler"/>: a known
/// streamer's first chat of a stream waits until the stream is 10 minutes old and 5 minutes passed since the chat,
/// the 8 minute global floor passed and the 60 minute per-user cooldown is over. A streamer already shouted out
/// by hand or by the bot in this stream is skipped. The line goes to YouTube chat with the channel link; the
/// Twitch shoutout API is never called. The pending list lives in memory for one stream.
/// </summary>
public sealed class YouTubeAutoShoutoutScheduler : IYouTubeAutoShoutoutScheduler
{
    public const string SentEventType = "bot.shoutout.sent";
    public const string ChannelLinkPrefix = "https://www.youtube.com/channel/";
    public const string DefaultTemplate =
        "Go check out {target.displayname}! {target.link} Follow the channel to catch the next stream.";

    private static readonly TimeSpan MinStreamAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ChatDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan GlobalFloor = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan PerUserCooldown = TimeSpan.FromMinutes(60);

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, StreamSession> _sessions = [];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IChannelRegistry _registry;
    private readonly IBotSelfEchoGuard _botGuard;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<YouTubeAutoShoutoutScheduler> _logger;

    public YouTubeAutoShoutoutScheduler(
        IServiceScopeFactory scopeFactory,
        IChannelRegistry registry,
        IBotSelfEchoGuard botGuard,
        TimeProvider timeProvider,
        ILogger<YouTubeAutoShoutoutScheduler> logger
    )
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _botGuard = botGuard;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task TryEnqueueAsync(
        Guid broadcasterId,
        string youTubeChannelId,
        string displayName,
        CancellationToken cancellationToken
    )
    {
        ChannelContext? channel = _registry.Get(broadcasterId);
        if (channel is not { IsLive: true, WentLiveAt: DateTimeOffset streamStart })
            return;
        if (AlreadySeen(broadcasterId, streamStart, youTubeChannelId))
            return;
        if (
            await _botGuard.ShouldSuppressAsync(
                broadcasterId,
                AuthEnums.Platform.YouTube,
                youTubeChannelId,
                string.Empty,
                cancellationToken
            )
        )
            return;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (!await SettingOnAsync(db, channel.ConfigBroadcasterId, cancellationToken))
            return;
        bool isStreamer = await db
            .Channels.AsNoTracking()
            .AnyAsync(
                c =>
                    c.Provider == AuthEnums.Platform.YouTube
                    && c.ExternalChannelId == youTubeChannelId
                    && c.Enabled,
                cancellationToken
            );
        Record(
            broadcasterId,
            streamStart,
            youTubeChannelId,
            displayName,
            _timeProvider.GetUtcNow(),
            isStreamer
        );
    }

    public async Task ProcessDueAsync(CancellationToken cancellationToken)
    {
        List<Guid> channels;
        lock (_gate)
            channels = [.. _sessions.Keys];

        foreach (Guid broadcasterId in channels)
            await ProcessChannelAsync(broadcasterId, cancellationToken);
    }

    private bool AlreadySeen(Guid broadcasterId, DateTimeOffset streamStart, string userId)
    {
        lock (_gate)
            return _sessions.TryGetValue(broadcasterId, out StreamSession? session)
                && session.StreamStart == streamStart
                && session.Seen.Contains(userId);
    }

    private void Record(
        Guid broadcasterId,
        DateTimeOffset streamStart,
        string userId,
        string name,
        DateTimeOffset enqueuedAt,
        bool isStreamer
    )
    {
        lock (_gate)
        {
            if (
                !_sessions.TryGetValue(broadcasterId, out StreamSession? session)
                || session.StreamStart != streamStart
            )
            {
                session = new(streamStart);
                _sessions[broadcasterId] = session;
            }
            if (session.Seen.Add(userId) && isStreamer)
                session.Pending.Add(new(userId, name, enqueuedAt));
        }
    }

    private async Task ProcessChannelAsync(Guid broadcasterId, CancellationToken cancellationToken)
    {
        ChannelContext? channel = _registry.Get(broadcasterId);
        List<PendingShoutout> pending;
        DateTimeOffset streamStart;
        lock (_gate)
        {
            if (!_sessions.TryGetValue(broadcasterId, out StreamSession? session))
                return;
            if (
                channel is not { IsLive: true, WentLiveAt: DateTimeOffset start }
                || session.StreamStart != start
            )
            {
                _sessions.Remove(broadcasterId);
                return;
            }
            streamStart = session.StreamStart;
            pending = [.. session.Pending];
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (!await SettingOnAsync(db, channel.ConfigBroadcasterId, cancellationToken))
        {
            Drop(broadcasterId, pending.Select(p => p.UserId));
            return;
        }

        foreach (PendingShoutout item in pending)
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            if (
                now - streamStart < MinStreamAge
                || now - item.EnqueuedAt < ChatDelay
                || ShoutoutCooldowns.GlobalActive(channel, GlobalFloor, now)
                || ShoutoutCooldowns.PerUserActive(channel, item.UserId, PerUserCooldown, now)
            )
                continue;

            if (await WasShoutedOutThisStreamAsync(db, broadcasterId, streamStart, item.UserId))
            {
                Drop(broadcasterId, [item.UserId]);
                continue;
            }

            if (await SendAsync(scope.ServiceProvider, db, channel, broadcasterId, item, now))
                Drop(broadcasterId, [item.UserId]);
        }
    }

    private async Task<bool> SendAsync(
        IServiceProvider services,
        IApplicationDbContext db,
        ChannelContext channel,
        Guid broadcasterId,
        PendingShoutout item,
        DateTimeOffset now
    )
    {
        try
        {
            string? template = await db
                .Channels.AsNoTracking()
                .Where(c =>
                    c.Provider == AuthEnums.Platform.YouTube && c.ExternalChannelId == item.UserId
                )
                .Select(c => c.ShoutoutTemplate)
                .FirstOrDefaultAsync();
            string text = Compose(template, item);

            IInboundOriginChatSender sender =
                services.GetRequiredService<IInboundOriginChatSender>();
            Result sent = await sender.SendMessageAsync(
                broadcasterId,
                AuthEnums.Platform.YouTube,
                text
            );
            if (sent.IsFailure)
            {
                _logger.LogWarning(
                    "YouTube auto shoutout to {UserId} was not sent: {Error}",
                    item.UserId,
                    sent.ErrorMessage
                );
                return false;
            }

            channel.LastGlobalShoutout = now;
            channel.LastShoutoutPerUser[item.UserId] = now;
            db.ChannelEvents.Add(
                new ChannelEvent
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ChannelId = broadcasterId,
                    Type = SentEventType,
                    Data = JsonSerializer.Serialize(
                        new { toUserId = item.UserId, platform = AuthEnums.Platform.YouTube }
                    ),
                    CreatedAt = now.UtcDateTime,
                }
            );
            await db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "YouTube auto shoutout to {UserId} threw", item.UserId);
            return false;
        }
    }

    internal static string Compose(string? template, PendingShoutout item) =>
        (string.IsNullOrWhiteSpace(template) ? DefaultTemplate : template)
            .Replace("{target.displayname}", item.DisplayName, StringComparison.Ordinal)
            .Replace("{target.name}", item.DisplayName, StringComparison.Ordinal)
            .Replace("{target.link}", ChannelLinkPrefix + item.UserId, StringComparison.Ordinal);

    private static async Task<bool> WasShoutedOutThisStreamAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        DateTimeOffset streamStart,
        string userId
    )
    {
        List<string> data = await db
            .ChannelEvents.AsNoTracking()
            .Where(e =>
                e.ChannelId == broadcasterId
                && e.CreatedAt >= streamStart.UtcDateTime
                && e.Type == SentEventType
                && e.Data != null
            )
            .Select(e => e.Data!)
            .ToListAsync();

        foreach (string payload in data)
        {
            using JsonDocument document = JsonDocument.Parse(payload);
            if (
                document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("toUserId", out JsonElement target)
                && target.ValueKind == JsonValueKind.String
                && target.GetString() == userId
            )
                return true;
        }

        return false;
    }

    private void Drop(Guid broadcasterId, IEnumerable<string> userIds)
    {
        List<string> ids = [.. userIds];
        lock (_gate)
            if (_sessions.TryGetValue(broadcasterId, out StreamSession? session))
                session.Pending.RemoveAll(p => ids.Contains(p.UserId));
    }

    private static Task<bool> SettingOnAsync(
        IApplicationDbContext db,
        Guid configBroadcasterId,
        CancellationToken cancellationToken
    ) =>
        db
            .Channels.AsNoTracking()
            .Where(c => c.Id == configBroadcasterId)
            .Select(c => c.AutoShoutoutEnabled)
            .FirstOrDefaultAsync(cancellationToken);

    private sealed class StreamSession(DateTimeOffset streamStart)
    {
        public DateTimeOffset StreamStart { get; } = streamStart;
        public List<PendingShoutout> Pending { get; } = [];
        public HashSet<string> Seen { get; } = [];
    }

    internal sealed record PendingShoutout(
        string UserId,
        string DisplayName,
        DateTimeOffset EnqueuedAt
    );
}
