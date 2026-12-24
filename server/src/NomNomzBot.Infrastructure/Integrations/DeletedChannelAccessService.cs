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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Integrations;

/// <inheritdoc cref="IDeletedChannelAccessService"/>
public sealed class DeletedChannelAccessService(
    IApplicationDbContext db,
    ITwitchEventSubService eventSub,
    IChannelTokenRevocationService revocation,
    ILogger<DeletedChannelAccessService> logger
) : IDeletedChannelAccessService
{
    private const string ReconnectKey = "channel.deleted.reconnect";

    public async Task EndAsync(Guid broadcasterId)
    {
        // Twitch only removes subscriptions for a token that still works, so this goes first.
        await TryAsync("unsubscribe the events", () => UnsubscribeAsync(broadcasterId));
        await TryAsync("disconnect the accounts", () => DisconnectAsync(broadcasterId));
    }

    public async Task<IReadOnlyList<string>> TakeAccountsToReconnectAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Configuration? remembered = await FindAsync(broadcasterId, cancellationToken);
        if (remembered is null)
            return [];

        List<string> connected = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(connection =>
                connection.BroadcasterId == broadcasterId
                && connection.DeletedAt == null
                && connection.Status == AuthEnums.IntegrationStatus.Connected
            )
            .Select(connection => connection.Provider)
            .ToListAsync(cancellationToken);
        db.Configurations.Remove(remembered);
        await db.SaveChangesAsync(cancellationToken);
        return [.. ReadNames(remembered).Except(connected)];
    }

    private async Task UnsubscribeAsync(Guid broadcasterId)
    {
        Result unsubscribed = await eventSub.UnsubscribeAllAsync(broadcasterId);
        if (unsubscribed.IsFailure)
            logger.LogWarning(
                "Deleted channel {BroadcasterId}: its events are still subscribed: {Error}",
                broadcasterId,
                unsubscribed.ErrorMessage
            );
    }

    private async Task DisconnectAsync(Guid broadcasterId)
    {
        Result<ChannelTokenRevocationDto> ended = await revocation.RevokeAllAsync(broadcasterId);
        if (ended.IsFailure)
        {
            logger.LogError(
                "Deleted channel {BroadcasterId}: its accounts are not disconnected: {Error}",
                broadcasterId,
                ended.ErrorMessage
            );
            return;
        }

        if (ended.Value.NotEnded.Count > 0)
            logger.LogError(
                "Deleted channel {BroadcasterId}: still connected: {Parts}",
                broadcasterId,
                string.Join(", ", ended.Value.NotEnded)
            );
        await RememberAsync(broadcasterId, ended.Value.Disconnected);
    }

    private async Task RememberAsync(Guid broadcasterId, IReadOnlyList<string> names)
    {
        if (names.Count == 0)
            return;
        Configuration? remembered = await FindAsync(broadcasterId, CancellationToken.None);
        if (remembered is null)
        {
            remembered = new() { BroadcasterId = broadcasterId, Key = ReconnectKey };
            db.Configurations.Add(remembered);
        }

        remembered.Value = JsonSerializer.Serialize(names);
        await db.SaveChangesAsync();
    }

    private Task<Configuration?> FindAsync(Guid broadcasterId, CancellationToken ct) =>
        db
            .Configurations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                row => row.BroadcasterId == broadcasterId && row.Key == ReconnectKey,
                ct
            );

    private static List<string> ReadNames(Configuration remembered) =>
        JsonSerializer.Deserialize<List<string>>(remembered.Value ?? "[]") ?? [];

    private async Task TryAsync(string step, Func<Task> run)
    {
        try
        {
            await run();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "A deleted channel could not {Step}", step);
        }
    }
}
