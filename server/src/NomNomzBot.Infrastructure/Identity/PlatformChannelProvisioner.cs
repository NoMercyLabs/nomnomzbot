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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Deployment;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// <see cref="IPlatformChannelProvisioner"/> over EF Core. Get-or-create keyed by the unique
/// <c>(Provider, ExternalChannelId)</c> index; a concurrent insert that loses the race is caught and the
/// winning row adopted, so the poller never double-creates a tenant. Queries bypass the global tenant filter
/// (provisioning runs outside any resolved-tenant scope), and the new tenant inherits the owner's primary
/// channel profile so it does not silently default to a different deployment mode / tier.
/// </summary>
public sealed class PlatformChannelProvisioner(
    IApplicationDbContext db,
    DeploymentContext deployment,
    TimeProvider clock
) : IPlatformChannelProvisioner
{
    // Channel.Name is a login-style slug capped at 25 (schema A.2); a longer platform title is truncated to fit.
    private const int MaxNameLength = 25;

    public async Task<Guid?> GetOrCreateAsync(
        Guid ownerUserId,
        string provider,
        string externalChannelId,
        string displayName,
        CancellationToken cancellationToken = default
    )
    {
        Channel? existing = await FindAsync(provider, externalChannelId, cancellationToken);
        if (existing is not null)
            return LiveId(existing);
        if (await WasPurgedAsync(ownerUserId, provider, externalChannelId, cancellationToken))
            return null;

        // Inherit the profile of the owner's main channel, so the new platform tenant runs the same deployment
        // mode.
        ChannelProfile? profile = await db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.DeletedAt == null)
            .OwnedBy(ownerUserId)
            .Select(c => new ChannelProfile(c.DeploymentMode, c.Enabled))
            .FirstOrDefaultAsync(cancellationToken);

        string name = Truncate(displayName, MaxNameLength);
        Channel channel = new()
        {
            OwnerUserId = ownerUserId,
            Provider = provider,
            ExternalChannelId = externalChannelId,
            TwitchChannelId = null,
            Name = name,
            NameNormalized = name.ToLowerInvariant(),
            IsOnboarded = true,
            DeploymentMode =
                profile?.DeploymentMode
                ?? await db.ModeForNewChannelAsync(deployment.Mode, cancellationToken),
            // The bot is out of all the streamer's platforms or of none.
            Enabled = profile?.Enabled ?? true,
        };
        DateTime now = clock.GetUtcNow().UtcDateTime;
        await db.FollowOwnerAsync(channel, now, cancellationToken);
        db.Channels.Add(channel);
        await ChannelConnectionWriter.SetDisplayNameAsync(
            db,
            channel,
            displayName,
            now,
            cancellationToken
        );

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return channel.Id;
        }
        catch (DbUpdateException)
        {
            // A concurrent create won the unique (Provider, ExternalChannelId) race. Detach our unsaved loser
            // and adopt the winner rather than surface a spurious failure to the poller.
            db.ForgetNewChannel(channel);
            Channel? winner = await FindAsync(provider, externalChannelId, cancellationToken);
            if (winner is null)
                throw; // not a unique-race after all (no row exists) — re-surface the real failure.
            return LiveId(winner);
        }
    }

    // The workers call this by themselves, so a purged channel comes back only after its owner connects the
    // account again.
    private async Task<bool> WasPurgedAsync(
        Guid ownerUserId,
        string provider,
        string externalChannelId,
        CancellationToken cancellationToken
    )
    {
        string channelHash = ChannelPurgeAudit.HashOf(provider, externalChannelId);
        DateTime? purgedAt = await db.CompletedPurges()
            .Where(purge => purge.SubjectIdHash == channelHash)
            .MaxAsync(purge => (DateTime?)purge.CompletedAt, cancellationToken);
        return purgedAt is not null
            && !await db
                .IntegrationConnections.IgnoreQueryFilters()
                .AnyAsync(
                    connection =>
                        connection.Provider == provider
                        && connection.DeletedAt == null
                        && connection.ConnectedAt > purgedAt
                        && (
                            // The owner's own streamer sign-in, before there is a channel to hold it.
                            (
                                connection.BroadcasterId == null
                                && connection.ConnectedByUserId == ownerUserId
                            )
                            || db.Channels.Any(channel =>
                                channel.Id == connection.BroadcasterId
                                && channel.OwnerUserId == ownerUserId
                            )
                        ),
                    cancellationToken
                );
    }

    private static Guid? LiveId(Channel channel) => channel.DeletedAt is null ? channel.Id : null;

    private async Task<Channel?> FindAsync(
        string provider,
        string externalChannelId,
        CancellationToken cancellationToken
    ) =>
        await db
            .Channels.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c => c.Provider == provider && c.ExternalChannelId == externalChannelId,
                cancellationToken
            );

    private static string Truncate(string value, int max) =>
        string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];

    private sealed record ChannelProfile(string DeploymentMode, bool Enabled);
}
