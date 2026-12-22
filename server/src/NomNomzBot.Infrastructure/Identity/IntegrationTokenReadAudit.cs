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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Writes one <see cref="IntegrationTokenReadLog"/> row per (connection, token type, actor, minute). Hot paths
/// (every Helix call, every chat poll) read a token many times a minute; the row stands for all of them. Writes
/// through its own scope and context, so saving never flushes the reader's pending changes. Singleton: the
/// minute memory is process-wide, and a restart at worst writes one extra row.
/// </summary>
public sealed class IntegrationTokenReadAudit(
    IServiceScopeFactory scopeFactory,
    IJournalActorAccessor actorAccessor,
    TimeProvider timeProvider,
    ILogger<IntegrationTokenReadAudit> logger
) : IIntegrationTokenReadAudit
{
    private readonly ConcurrentDictionary<(Guid, string, string), long> _lastMinute = new();

    public async Task RecordAsync(
        Guid connectionId,
        Guid? broadcasterId,
        string provider,
        string tokenType,
        CancellationToken cancellationToken = default
    )
    {
        JournalActor actor = actorAccessor.Current;
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        long minute = now.Ticks / TimeSpan.TicksPerMinute;
        (Guid, string, string) key = (
            connectionId,
            tokenType,
            $"{actor.Kind}:{actor.UserId}:{actor.TokenId}"
        );
        if (_lastMinute.TryGetValue(key, out long seen) && seen == minute)
            return;

        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.IntegrationTokenReadLogs.Add(
                new()
                {
                    ConnectionId = connectionId,
                    BroadcasterId = broadcasterId,
                    Provider = provider,
                    TokenType = tokenType,
                    ActorKind = actor.Kind,
                    ActorUserId = actor.UserId,
                    ActorTokenId = actor.TokenId,
                    OccurredAt = now,
                }
            );
            await db.SaveChangesAsync(cancellationToken);
            _lastMinute[key] = minute;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                exception,
                "Could not record the read of a {TokenType} token for connection {ConnectionId}",
                tokenType,
                connectionId
            );
        }
    }
}
