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

    /// <summary>The signer of a call that only Twitch has; a failure on a channel of another platform.</summary>
    /// <param name="feature">What the call does, as the start of a sentence: "Clearing all chat".</param>
    public static async Task<Result<Guid>> TwitchOnlyAsync(
        IApplicationDbContext db,
        IActingModeratorResolverService actingModerator,
        Guid broadcasterId,
        string feature,
        CancellationToken ct
    )
    {
        string provider = await ProviderAsync(db, broadcasterId, ct);
        if (provider != AuthEnums.Platform.Twitch)
            return Result.Failure<Guid>(
                $"{feature} works on Twitch only. This channel is on {ChannelPlatformModerator.DisplayName(provider)}",
                "NOT_SUPPORTED"
            );

        return await TwitchSignerAsync(actingModerator, broadcasterId, ct);
    }

    /// <summary>
    /// The owner's user id for something the bot keeps itself, on any platform. A Twitch channel that is not
    /// signed up has no signer.
    /// </summary>
    public static async Task<Result<Guid>> SignerAsync(
        IApplicationDbContext db,
        IActingModeratorResolverService actingModerator,
        Guid broadcasterId,
        string provider,
        CancellationToken ct
    )
    {
        if (provider == AuthEnums.Platform.Twitch)
            return await TwitchSignerAsync(actingModerator, broadcasterId, ct);

        Guid? owner = await db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => (Guid?)channel.OwnerUserId)
            .FirstOrDefaultAsync(ct);
        return owner switch
        {
            { } id => Result.Success(id),
            null => Errors.ChannelNotFound<Guid>(broadcasterId.ToString()),
        };
    }
}
