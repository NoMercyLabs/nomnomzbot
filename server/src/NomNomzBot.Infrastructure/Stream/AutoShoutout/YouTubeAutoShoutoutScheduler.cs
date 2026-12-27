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

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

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
    public const string PendingEventType = "bot.shoutout.auto-pending.youtube";

    private const string SentEventType = YouTubeShoutoutSender.SentEventType;

    private static readonly TimeSpan MinStreamAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ChatDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan GlobalFloor = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan PerUserCooldown = TimeSpan.FromMinutes(60);

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, StreamSession> _sessions = [];
    private bool _recovered;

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
        // The streamer's own YouTube account talking in chat is never shouted out.
        if (await IsOwnAccountAsync(db, broadcasterId, youTubeChannelId, cancellationToken))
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
        PendingShoutout item = new(youTubeChannelId, displayName, _timeProvider.GetUtcNow());
        if (Record(broadcasterId, streamStart, item, isStreamer))
            await PersistAsync(db, broadcasterId, streamStart, item, cancellationToken);
    }

    private static async Task<bool> IsOwnAccountAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string youTubeChannelId,
        CancellationToken cancellationToken
    )
    {
        Guid ownerUserId = await db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Select(c => c.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);
        return await db
            .Channels.AsNoTracking()
            .OwnedBy(ownerUserId)
            .AnyAsync(
                c =>
                    c.Provider == AuthEnums.Platform.YouTube
                    && c.ExternalChannelId == youTubeChannelId,
                cancellationToken
            );
    }

    public async Task ProcessDueAsync(CancellationToken cancellationToken)
    {
        await RecoverOnceAsync(cancellationToken);

        List<Guid> channels;
        lock (_gate)
            channels = [.. _sessions.Keys];

        foreach (Guid broadcasterId in channels)
            await ProcessChannelAsync(broadcasterId, cancellationToken);
    }

    private async Task RecoverOnceAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_recovered)
                return;
            _recovered = true;
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        List<ChannelEvent> rows = await db
            .ChannelEvents.Where(e => e.Type == PendingEventType)
            .ToListAsync(cancellationToken);

        foreach (ChannelEvent row in rows)
        {
            StoredPendingShoutout? stored = JsonSerializer.Deserialize<StoredPendingShoutout>(
                row.Data ?? "null"
            );
            ChannelContext? channel = stored is null ? null : _registry.Get(stored.BroadcasterId);
            if (
                stored is null
                || channel is not { IsLive: true, WentLiveAt: DateTimeOffset start }
                || start != stored.StreamStart
            )
            {
                db.ChannelEvents.Remove(row);
                continue;
            }

            Record(
                stored.BroadcasterId,
                start,
                new(stored.UserId, stored.DisplayName, stored.EnqueuedAt),
                true
            );
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private bool AlreadySeen(Guid broadcasterId, DateTimeOffset streamStart, string userId)
    {
        lock (_gate)
            return _sessions.TryGetValue(broadcasterId, out StreamSession? session)
                && session.StreamStart == streamStart
                && session.Seen.Contains(userId);
    }

    private bool Record(
        Guid broadcasterId,
        DateTimeOffset streamStart,
        PendingShoutout item,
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
            if (!session.Seen.Add(item.UserId) || !isStreamer)
                return false;
            session.Pending.Add(item);
            return true;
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
            foreach (PendingShoutout item in pending)
                await DropAsync(db, broadcasterId, streamStart, item.UserId, cancellationToken);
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

            if (
                await WasShoutedOutThisStreamAsync(db, broadcasterId, streamStart, item.UserId)
                || await SendAsync(scope.ServiceProvider, broadcasterId, item, cancellationToken)
            )
                await DropAsync(db, broadcasterId, streamStart, item.UserId, cancellationToken);
        }
    }

    private async Task<bool> SendAsync(
        IServiceProvider services,
        Guid broadcasterId,
        PendingShoutout item,
        CancellationToken cancellationToken
    )
    {
        try
        {
            IYouTubeShoutoutSender sender = services.GetRequiredService<IYouTubeShoutoutSender>();
            Result sent = await sender.SendAsync(
                broadcasterId,
                new(item.UserId, item.DisplayName),
                templateOverride: string.Empty,
                cancellationToken
            );
            if (sent.IsFailure)
                _logger.LogWarning(
                    "YouTube auto shoutout to {UserId} was not sent: {Error}",
                    item.UserId,
                    sent.ErrorMessage
                );
            return sent.IsSuccess;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "YouTube auto shoutout to {UserId} threw", item.UserId);
            return false;
        }
    }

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

    private static async Task PersistAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        DateTimeOffset streamStart,
        PendingShoutout item,
        CancellationToken cancellationToken
    )
    {
        db.ChannelEvents.Add(
            new ChannelEvent
            {
                Id = PendingId(broadcasterId, streamStart, item.UserId),
                ChannelId = broadcasterId,
                Type = PendingEventType,
                Data = JsonSerializer.Serialize(
                    new StoredPendingShoutout(
                        broadcasterId,
                        streamStart,
                        item.UserId,
                        item.DisplayName,
                        item.EnqueuedAt
                    )
                ),
                CreatedAt = item.EnqueuedAt.UtcDateTime,
            }
        );
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task DropAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        DateTimeOffset streamStart,
        string userId,
        CancellationToken cancellationToken
    )
    {
        lock (_gate)
            if (_sessions.TryGetValue(broadcasterId, out StreamSession? session))
                session.Pending.RemoveAll(p => p.UserId == userId);

        string id = PendingId(broadcasterId, streamStart, userId);
        ChannelEvent? row = await db.ChannelEvents.FirstOrDefaultAsync(
            e => e.Id == id,
            cancellationToken
        );
        if (row is null)
            return;
        db.ChannelEvents.Remove(row);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string PendingId(Guid broadcasterId, DateTimeOffset streamStart, string userId)
    {
        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes($"{broadcasterId:N}:{streamStart.UtcTicks}:{userId}")
        );
        return "ya-" + Convert.ToHexString(hash.AsSpan(0, 16));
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

    private sealed record StoredPendingShoutout(
        Guid BroadcasterId,
        DateTimeOffset StreamStart,
        string UserId,
        string DisplayName,
        DateTimeOffset EnqueuedAt
    );
}
