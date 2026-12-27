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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// The Helix "Moderators &amp; VIPs" category sub-client: the channel's moderator and VIP rosters plus the
/// channels a user moderates (twitch-helix.md §3.2). One of the grouped sub-clients exposed by
/// <see cref="ITwitchHelixClient"/>. Every method takes the owning tenant as a <see cref="Guid"/> and
/// resolves it to the Twitch id internally (the invariant: a Guid never reaches Twitch); the target user
/// of a mutation is its raw Twitch id. Each returns <see cref="Result"/>/<see cref="Result{T}"/> carrying
/// a closed <see cref="TwitchErrorCodes"/> on failure.
/// </summary>
public interface ITwitchModeratorsApi
{
    /// <summary>Get Moderators — one page of the channel's moderators. Requires <c>moderation:read</c>.</summary>
    Task<Result<TwitchPage<TwitchModerator>>> GetModeratorsAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    );

    /// <summary>
    /// Get Moderators filtered by <c>user_id</c> — which of up to 100 Twitch users hold the moderator role in the
    /// channel. A user absent from the result is not a moderator. Requires <c>moderation:read</c>.
    /// </summary>
    Task<Result<TwitchPage<TwitchModerator>>> GetModeratorsByUserIdAsync(
        Guid broadcasterId,
        IReadOnlyList<string> twitchUserIds,
        CancellationToken ct = default
    );

    /// <summary>Add Channel Moderator — grants the target user moderator privileges. Requires <c>channel:manage:moderators</c>.</summary>
    Task<Result> AddModeratorAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    );

    /// <summary>Remove Channel Moderator — revokes the target user's moderator privileges. Requires <c>channel:manage:moderators</c>.</summary>
    Task<Result> RemoveModeratorAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    );

    /// <summary>Get VIPs — one page of the channel's VIPs. Requires <c>channel:read:vips</c>.</summary>
    Task<Result<TwitchPage<TwitchVip>>> GetVipsAsync(
        Guid broadcasterId,
        TwitchPageRequest page,
        CancellationToken ct = default
    );

    /// <summary>
    /// Get VIPs filtered by <c>user_id</c> — which of up to 100 Twitch users hold VIP status in the channel.
    /// A user absent from the result is not a VIP. Requires <c>channel:read:vips</c>.
    /// </summary>
    Task<Result<TwitchPage<TwitchVip>>> GetVipsByUserIdAsync(
        Guid broadcasterId,
        IReadOnlyList<string> twitchUserIds,
        CancellationToken ct = default
    );

    /// <summary>Add Channel VIP — grants the target user VIP status. Requires <c>channel:manage:vips</c>.</summary>
    Task<Result> AddVipAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    );

    /// <summary>Remove Channel VIP — revokes the target user's VIP status. Requires <c>channel:manage:vips</c>.</summary>
    Task<Result> RemoveVipAsync(
        Guid broadcasterId,
        string targetTwitchUserId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Get Moderated Channels — one page of channels the user has moderator privileges in. The user is
    /// resolved to its Twitch user id internally. Requires <c>user:read:moderated_channels</c>.
    /// </summary>
    Task<Result<TwitchPage<TwitchModeratedChannel>>> GetModeratedChannelsAsync(
        Guid userId,
        TwitchPageRequest page,
        CancellationToken ct = default
    );

    /// <summary>
    /// Get Moderated Channels for a person who may have no channel: <paramref name="personId"/> is their user id
    /// and their own Twitch connection signs the call. Requires <c>user:read:moderated_channels</c> on it.
    /// </summary>
    Task<Result<TwitchPage<TwitchModeratedChannel>>> GetModeratedChannelsAsPersonAsync(
        Guid personId,
        TwitchPageRequest page,
        CancellationToken ct = default
    );
}
