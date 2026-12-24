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
using NomNomzBot.Api.Hubs.Access;
using NomNomzBot.Application.Abstractions.Persistence;

namespace NomNomzBot.Api.Hubs.Overlay;

/// <summary>
/// Closes the overlay connections that still hold a token their widget or channel no longer accepts. A widget
/// rotation keeps the old URL working for a grace window, but a page that connected on the old token must not
/// stay live past it, and a second rotation retires the oldest token at once. A channel token has no grace.
/// Single replica, in memory, like the ticket service.
/// </summary>
public sealed class OverlayTokenSweeper(
    OverlayPresenceRegistry presence,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider
) : IConnectionSweeper
{
    private sealed record AcceptedTokens(
        Guid Id,
        string OverlayToken,
        string? PreviousOverlayToken,
        DateTime? PreviousOverlayTokenExpiresAt,
        DateTime? DeletedAt,
        bool IsChannelDeleted
    );

    Task<int> IConnectionSweeper.SweepAsync(CancellationToken cancellationToken) =>
        SweepAsync(broadcasterId: null, cancellationToken);

    /// <summary>Aborts every bound connection of one channel (or of all channels when null) whose token is no longer valid; returns how many.</summary>
    public async Task<int> SweepAsync(Guid? broadcasterId, CancellationToken cancellationToken)
    {
        IReadOnlyList<OverlayPresenceRegistry.BoundConnection> bound = presence.BoundConnections(
            broadcasterId
        );
        if (bound.Count == 0)
            return 0;

        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Dictionary<Guid, AcceptedTokens> widgets = await LoadWidgetsAsync(
            db,
            bound.Select(connection => connection.WidgetId).OfType<Guid>().Distinct().ToList(),
            cancellationToken
        );
        Dictionary<Guid, string> channelTokens = await LoadChannelTokensAsync(
            db,
            bound
                .Where(connection => connection.WidgetId is null)
                .Select(connection => connection.BroadcasterId)
                .Distinct()
                .ToList(),
            cancellationToken
        );
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        int closed = 0;
        foreach (OverlayPresenceRegistry.BoundConnection connection in bound)
        {
            bool accepted = connection.WidgetId switch
            {
                { } widgetId => IsAccepted(
                    widgets.GetValueOrDefault(widgetId),
                    connection.Token,
                    now
                ),
                null => channelTokens.GetValueOrDefault(connection.BroadcasterId)
                    == connection.Token,
            };
            if (accepted)
                continue;

            connection.Context.Abort();
            closed++;
        }

        return closed;
    }

    // The sweep runs outside any request, so there is no tenant to filter by; a deleted widget is read too, so its
    // connections are closed rather than skipped.
    private static Task<Dictionary<Guid, AcceptedTokens>> LoadWidgetsAsync(
        IApplicationDbContext db,
        List<Guid> widgetIds,
        CancellationToken cancellationToken
    ) =>
        db
            .Widgets.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(w => widgetIds.Contains(w.Id))
            .Select(w => new AcceptedTokens(
                w.Id,
                w.OverlayToken,
                w.PreviousOverlayToken,
                w.PreviousOverlayTokenExpiresAt,
                w.DeletedAt,
                db.Channels.IgnoreQueryFilters()
                    .Any(channel => channel.Id == w.BroadcasterId && channel.DeletedAt != null)
            ))
            .ToDictionaryAsync(w => w.Id, cancellationToken);

    // Keeps the soft-delete filter, as the token lookup does: a deleted channel accepts no page.
    private static Task<Dictionary<Guid, string>> LoadChannelTokensAsync(
        IApplicationDbContext db,
        List<Guid> broadcasterIds,
        CancellationToken cancellationToken
    ) =>
        db
            .Channels.AsNoTracking()
            .Where(channel => broadcasterIds.Contains(channel.Id))
            .ToDictionaryAsync(
                channel => channel.Id,
                channel => channel.OverlayToken,
                cancellationToken
            );

    private static bool IsAccepted(AcceptedTokens? widget, string token, DateTime now)
    {
        if (widget is null or { DeletedAt: not null } or { IsChannelDeleted: true })
            return false;

        if (string.Equals(widget.OverlayToken, token, StringComparison.Ordinal))
            return true;

        return widget.PreviousOverlayTokenExpiresAt > now
            && string.Equals(widget.PreviousOverlayToken, token, StringComparison.Ordinal);
    }
}
