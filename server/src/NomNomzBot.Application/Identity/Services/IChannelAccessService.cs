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

namespace NomNomzBot.Application.Identity.Services;

/// <summary>
/// Authorizes whether an authenticated user may resolve (act under) a given channel/tenant.
/// A user may act on their own channel (Channel.Id == User.Id), channels they actively
/// moderate, or — for platform admins — any channel. Used to gate tenant resolution so a
/// caller cannot impersonate a channel they do not control.
/// </summary>
public interface IChannelAccessService
{
    Task<bool> CanResolveTenantAsync(
        string userId,
        string channelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Whether the user owns this channel, also when it is deleted. Only the restore route asks this instead of
    /// <see cref="CanResolveTenantAsync"/>, which never sees a deleted channel.
    /// </summary>
    Task<bool> OwnsChannelEvenDeletedAsync(
        string userId,
        string channelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The caller's own tenant: <c>Channels.Id</c> where <c>OwnerUserId == userId</c> and not
    /// soft-deleted. <see cref="Guid.Empty"/> when the user owns no channel (fresh account /
    /// not-yet-onboarded → middleware leaves the tenant unset). This is the IDOR fix: the default
    /// tenant is the caller's CHANNEL, never their user id.
    /// </summary>
    Task<Guid> ResolveOwnChannelAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every user who runs the channel's dashboard: the owner, its moderators and its management members,
    /// whatever the channel status is. A suspension notice reaches them even when they cannot join the channel.
    /// </summary>
    Task<IReadOnlyList<string>> ListDashboardUserIdsAsync(
        Guid channelId,
        CancellationToken cancellationToken = default
    );
}
