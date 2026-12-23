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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Identity.Services;

/// <summary>
/// Application service for user management.
/// </summary>
public interface IUserService
{
    /// <summary>Get the currently authenticated user from the request context.</summary>
    Task<Result<CurrentUserDto>> GetCurrentUserAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Get or create a user by their platform ID. Used when a user is first seen in chat.
    /// <paramref name="provider"/> names the platform the id belongs to (<see cref="AuthEnums.Platform"/>
    /// key) so a YouTube chatter resolves under a <c>youtube</c> identity, never a fake Twitch one.
    /// </summary>
    Task<Result<UserDto>> GetOrCreateAsync(
        string platformUserId,
        string username,
        string displayName,
        string provider = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The user behind a platform id when no name is known for them: a stored name is never changed, and an
    /// unseen id is created under the id until that person is seen.
    /// </summary>
    Task<Result<UserDto>> GetOrCreateByPlatformIdAsync(
        string platformUserId,
        string provider = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Saves a Twitch account read from Helix as a <c>User</c>: creates it when the Twitch id is new, otherwise
    /// refreshes its login, display name and (when Twitch sent one) profile image. Same get-or-create path as
    /// <see cref="GetOrCreateAsync"/>, so the person is "known" afterwards and a profile can open.
    /// </summary>
    Task<Result<UserDto>> UpsertTwitchProfileAsync(
        string twitchUserId,
        string login,
        string displayName,
        string? profileImageUrl,
        CancellationToken cancellationToken = default
    );

    /// <summary>Update a user's profile information.</summary>
    Task<Result<UserProfileDto>> UpdateProfileAsync(
        string userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Search users by name or display name.</summary>
    Task<Result<PagedList<UserSearchResult>>> SearchAsync(
        string query,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get a user by their ID.</summary>
    Task<Result<UserDto>> GetAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Get a user's full profile.</summary>
    Task<Result<UserProfileDto>> GetProfileAsync(
        string userId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get a GDPR data summary for a user.</summary>
    Task<Result<UserStatsDto>> GetStatsAsync(
        string userId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get the list of channels a user appears in (GDPR data view).</summary>
    Task<Result<List<UserChannelAppearanceDto>>> GetUserChannelsAsync(
        string userId,
        CancellationToken cancellationToken = default
    );
}
