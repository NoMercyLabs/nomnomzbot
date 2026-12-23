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

using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// Takes a dashboard connection out of the channel groups its person may no longer read, and tells it. The
/// other channels on the same connection stay. One query per sweep reads the access rows of every watch.
/// </summary>
public sealed class DashboardAccessSweeper(
    DashboardConnections connections,
    IHubContext<DashboardHub, IDashboardClient> hub,
    IChannelRegistry registry,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider
) : IConnectionSweeper
{
    private sealed record Watched(
        SignedInConnection Connection,
        Guid UserId,
        string Channel,
        Guid ChannelId,
        ChannelWatch Watch
    );

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        List<Watched> watched = [.. connections.Snapshot().SelectMany(WatchesOf)];
        if (watched.Count == 0)
            return 0;

        List<AccessMark> marks = await LoadMarksAsync(watched, cancellationToken);
        int ended = 0;
        foreach (Watched entry in watched)
        {
            string fingerprint = AccessMark.Fingerprint(
                marks.Where(mark =>
                    (mark.ChannelId == entry.ChannelId || mark.ChannelId == Guid.Empty)
                    && (mark.UserId == entry.UserId || mark.UserId == Guid.Empty)
                )
            );
            if (
                fingerprint != entry.Watch.CheckedMarks
                && await RecheckAsync(entry, fingerprint, cancellationToken)
            )
                ended++;
        }
        return ended;
    }

    private static IEnumerable<Watched> WatchesOf(SignedInConnection connection)
    {
        string? caller =
            connection.Context.UserIdentifier ?? connection.Principal.FindFirstValue("sub");
        if (!Guid.TryParse(caller, out Guid userId))
            yield break;

        foreach ((string channel, ChannelWatch watch) in connection.Channels)
            if (Guid.TryParse(channel, out Guid channelId) && channelId != Guid.Empty)
                yield return new Watched(connection, userId, channel, channelId, watch);
    }

    private async Task<List<AccessMark>> LoadMarksAsync(
        List<Watched> watched,
        CancellationToken cancellationToken
    )
    {
        List<Guid> channels = [.. watched.Select(entry => entry.ChannelId).Distinct()];
        List<Guid> users = [.. watched.Select(entry => entry.UserId).Distinct()];
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        IQueryable<AccessMark> memberships = db
            .ChannelMemberships.IgnoreQueryFilters()
            .Where(row =>
                row.DeletedAt == null
                && channels.Contains(row.BroadcasterId)
                && users.Contains(row.UserId)
            )
            .Select(row => new AccessMark
            {
                Source = 1,
                ChannelId = row.BroadcasterId,
                UserId = row.UserId,
                RowId = row.Id,
                Level = row.LevelValue,
            });
        IQueryable<AccessMark> standings = db
            .ChannelCommunityStandings.Where(row =>
                channels.Contains(row.BroadcasterId) && users.Contains(row.UserId)
            )
            .Select(row => new AccessMark
            {
                Source = 2,
                ChannelId = row.BroadcasterId,
                UserId = row.UserId,
                RowId = row.Id,
                Level = row.LevelValue,
            });
        IQueryable<AccessMark> permits = db
            .PermitGrants.Where(row =>
                row.DeletedAt == null
                && row.RevokedAt == null
                && (row.ExpiresAt == null || row.ExpiresAt > now)
                && channels.Contains(row.BroadcasterId)
                && users.Contains(row.UserId)
            )
            .Select(row => new AccessMark
            {
                Source = 3,
                ChannelId = row.BroadcasterId,
                UserId = row.UserId,
                RowId = row.Id,
                Level = 0,
            });
        IQueryable<AccessMark> overrides = db
            .ChannelActionOverrides.Where(row =>
                row.DeletedAt == null && channels.Contains(row.BroadcasterId)
            )
            .Select(row => new AccessMark
            {
                Source = 4,
                ChannelId = row.BroadcasterId,
                UserId = Guid.Empty,
                RowId = row.Id,
                Level = row.OverrideLevel,
            });
        IQueryable<AccessMark> blocks = db
            .NetworkBlocks.Where(row =>
                row.DeletedAt == null
                && row.Status != NetworkBlockStatus.Lifted
                && users.Contains(row.TargetUserId)
            )
            .Select(row => new AccessMark
            {
                Source = 5,
                ChannelId = Guid.Empty,
                UserId = row.TargetUserId,
                RowId = row.Id,
                Level = 0,
            });
        // The row id carries the owner, so a change of owner changes the mark.
        IQueryable<AccessMark> open = db
            .Channels.Where(row =>
                row.DeletedAt == null
                && row.Status == AuthEnums.ChannelStatus.Active
                && channels.Contains(row.Id)
            )
            .Select(row => new AccessMark
            {
                Source = 6,
                ChannelId = row.Id,
                UserId = Guid.Empty,
                RowId = row.OwnerUserId,
                Level = row.IsOnboarded ? 1 : 0,
            });

        return await memberships
            .Concat(standings)
            .Concat(permits)
            .Concat(overrides)
            .Concat(blocks)
            .Concat(open)
            .IgnoreQueryFilters()
            .ToListAsync(cancellationToken);
    }

    /// <summary>Asks the join's own checks again for what is held; true when something was taken away.</summary>
    private async Task<bool> RecheckAsync(
        Watched entry,
        string fingerprint,
        CancellationToken cancellationToken
    )
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        ConnectionScope.ActAs(scope.ServiceProvider, entry.Connection);
        IChannelAccessService access =
            scope.ServiceProvider.GetRequiredService<IChannelAccessService>();
        IActionAuthorizationService authorization =
            scope.ServiceProvider.GetRequiredService<IActionAuthorizationService>();
        IDashboardReadAccess dashboard =
            scope.ServiceProvider.GetRequiredService<IDashboardReadAccess>();

        ChannelWatch held = entry.Watch;
        IReadOnlyList<string>? classes = held.Dashboard switch
        {
            true => await dashboard.AdmitAsync(
                entry.UserId,
                entry.ChannelId,
                held.Classes,
                cancellationToken
            ),
            false => null,
        };
        bool viewerChat =
            held.ViewerChat
            && await access.CanResolveTenantAsync(
                entry.UserId.ToString(),
                entry.Channel,
                cancellationToken
            )
            && await authorization.AuthorizeActionAsync(
                entry.UserId,
                entry.ChannelId,
                "chat:viewer:read",
                cancellationToken
            )
                is { IsSuccess: true, Value: true };

        if (classes is null && !viewerChat)
        {
            await EndAsync(entry, cancellationToken);
            return true;
        }

        ChannelWatch now = held with
        {
            Classes = classes ?? [],
            ViewerChat = viewerChat,
            Dashboard = classes is not null,
            CheckedMarks = fingerprint,
        };
        // A join that ran meanwhile replaced the watch; the next sweep checks that one.
        if (!entry.Connection.Channels.TryUpdate(entry.Channel, now, held))
            return false;
        if (
            now.Classes.Count == held.Classes.Count
            && now.ViewerChat == held.ViewerChat
            && now.Dashboard == held.Dashboard
        )
            return false;

        await NarrowAsync(entry, now, cancellationToken);
        return true;
    }

    private async Task NarrowAsync(
        Watched entry,
        ChannelWatch now,
        CancellationToken cancellationToken
    )
    {
        string connectionId = entry.Connection.Context.ConnectionId;
        foreach (string lost in entry.Watch.Classes.Except(now.Classes, StringComparer.Ordinal))
            await hub.Groups.RemoveFromGroupAsync(
                connectionId,
                DashboardEventClasses.ClassGroup(entry.Channel, lost),
                cancellationToken
            );
        if (entry.Watch.Dashboard && !now.Dashboard)
            await hub.Groups.RemoveFromGroupAsync(
                connectionId,
                DashboardEventClasses.BaseGroup(entry.Channel),
                cancellationToken
            );
        if (entry.Watch.ViewerChat && !now.ViewerChat)
            await hub.Groups.RemoveFromGroupAsync(
                connectionId,
                ViewerChatEvents.Group(entry.Channel),
                cancellationToken
            );
        if (!now.Classes.Contains(DashboardEventClasses.Music, StringComparer.Ordinal))
            registry.ReleaseMusicDemand(entry.ChannelId, connectionId);

        await hub
            .Clients.Client(connectionId)
            .ChannelAccessChanged(new(entry.Channel, now.Classes, HasAccess: now.Dashboard));
    }

    private async Task EndAsync(Watched entry, CancellationToken cancellationToken)
    {
        string connectionId = entry.Connection.Context.ConnectionId;
        entry.Connection.Channels.TryRemove(entry.Channel, out _);
        List<string> groups =
        [
            DashboardEventClasses.BaseGroup(entry.Channel),
            ViewerChatEvents.Group(entry.Channel),
            .. entry.Watch.Classes.Select(eventClass =>
                DashboardEventClasses.ClassGroup(entry.Channel, eventClass)
            ),
        ];
        foreach (string group in groups)
            await hub.Groups.RemoveFromGroupAsync(connectionId, group, cancellationToken);
        registry.ReleaseMusicDemand(entry.ChannelId, connectionId);

        await hub
            .Clients.Client(connectionId)
            .ChannelAccessChanged(new(entry.Channel, [], HasAccess: false));
    }
}
