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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>Which platform a pipeline step acts on, and who signs it there.</summary>
internal static class PipelineChannelOwner
{
    /// <summary>The channel's own platform. A missing channel reads as Twitch, which then refuses it.</summary>
    public static async Task<string> ProviderAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        string? provider = await db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.Provider)
            .FirstOrDefaultAsync(ct);
        return string.IsNullOrEmpty(provider) ? AuthEnums.Platform.Twitch : provider;
    }

    /// <summary>The user id that signs a Twitch call: only the owner of a signed-up channel.</summary>
    public static async Task<Result<Guid>> TwitchSignerAsync(
        IActingModeratorResolverService actingModerator,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<ActingModerator> owner = await actingModerator.ResolveOwnerAsync(broadcasterId, ct);
        return owner.IsSuccess switch
        {
            true => Result.Success(owner.Value.OperatorUserId),
            false => owner.WithValue<Guid>(default),
        };
    }
}
