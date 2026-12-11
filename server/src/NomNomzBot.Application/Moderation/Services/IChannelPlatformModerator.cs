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
using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// Dashboard moderation on a channel whose platform is not Twitch (YouTube, Kick). The Twitch path stays in
/// <see cref="IModerationService"/> (Helix, signed as the operator). Every other platform is reached through
/// its own chat platform. A refused or unsupported action is a failure with a plain message, never a
/// silent success. <c>userId</c> is the platform's own user id (a YouTube channel id, a Kick user id).
/// </summary>
public interface IChannelPlatformModerator
{
    Task<Result> TimeoutAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        int durationSeconds,
        string? reason,
        CancellationToken cancellationToken = default
    );

    Task<Result> BanAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        string? reason,
        CancellationToken cancellationToken = default
    );

    Task<Result> UnbanAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        CancellationToken cancellationToken = default
    );

    Task<Result> DeleteMessageAsync(
        Guid broadcasterId,
        string provider,
        string messageId,
        CancellationToken cancellationToken = default
    );

    Task<Result<List<ModeratorDto>>> GetModeratorsAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    );

    Task<Result> AddModeratorAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        CancellationToken cancellationToken = default
    );

    Task<Result> RemoveModeratorAsync(
        Guid broadcasterId,
        string provider,
        string userId,
        CancellationToken cancellationToken = default
    );
}
