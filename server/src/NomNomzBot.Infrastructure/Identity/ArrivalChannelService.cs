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
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// <see cref="IArrivalChannelService"/>. The Twitch streamer sign-in makes its channel itself, so for Twitch
/// this only tells whether that happened. The new channel has no speaker yet, so the bot stays silent there.
/// </summary>
public sealed class ArrivalChannelService(
    IApplicationDbContext db,
    IConnectionRefreshGate gate,
    IStreamerGrantService grants,
    IIntegrationTokenVault vault,
    IPlatformChannelProvisioner provisioner,
    IYouTubeLiveChatClient youTube,
    IArrivalService arrivals,
    IEventBus eventBus,
    TimeProvider clock
) : IArrivalChannelService
{
    public async Task<Result<ArrivalDto>> CreateAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        // Two requests at once run one after the other; between two processes the unique index on the
        // platform's channel id decides.
        using IDisposable turn = await gate.AcquireAsync(
            $"arrival-channel:{userId}",
            cancellationToken
        );

        UserIdentity? identity = await NewestSignInAsync(userId, cancellationToken);
        if (identity is null)
            return Result.Failure<ArrivalDto>("User not found.", "NOT_FOUND");

        Channel? own = await OwnChannelAsync(userId, identity.Provider, cancellationToken);
        if (identity.Provider == AuthEnums.LoginProvider.Twitch)
            return own switch
            {
                null => Errors.StreamerPermissionsNeeded<ArrivalDto>(),
                _ => await arrivals.GetAsync(userId, cancellationToken),
            };

        Result<Guid> connection = await grants.FindConnectionAsync(
            userId,
            identity.Provider,
            identity.ProviderUserId,
            cancellationToken
        );
        if (connection.IsFailure)
            return connection.WithValue<ArrivalDto>(null!);

        Result<Guid> channel = own switch
        {
            null => await OpenAsync(identity, connection.Value, cancellationToken),
            _ => Result.Success(own.Id),
        };
        if (channel.IsFailure)
            return channel.WithValue<ArrivalDto>(null!);

        Result handedOver = await grants.HandOverAsync(
            channel.Value,
            identity.Provider,
            identity.ProviderUserId,
            cancellationToken
        );
        if (handedOver.IsFailure)
            return handedOver.WithValue<ArrivalDto>(null!);

        return await arrivals.GetAsync(userId, cancellationToken);
    }

    private Task<UserIdentity?> NewestSignInAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        db
            .UserIdentities.Where(identity =>
                identity.UserId == userId && identity.LastLoginAt != null
            )
            .OrderByDescending(identity => identity.LastLoginAt)
            .FirstOrDefaultAsync(cancellationToken);

    // A channel that was never onboarded was opened by one of its moderators, so its owner still has to.
    private Task<Channel?> OwnChannelAsync(
        Guid userId,
        string provider,
        CancellationToken cancellationToken
    ) =>
        db
            .Channels.IgnoreQueryFilters()
            .Where(channel =>
                channel.OwnerUserId == userId
                && channel.Provider == provider
                && channel.IsOnboarded
                && channel.DeletedAt == null
            )
            .OrderBy(channel => channel.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<Result<Guid>> OpenAsync(
        UserIdentity identity,
        Guid connectionId,
        CancellationToken cancellationToken
    )
    {
        Result<PlatformChannel> found = await FindOnPlatformAsync(
            identity,
            connectionId,
            cancellationToken
        );
        if (found.IsFailure)
            return found.WithValue(Guid.Empty);

        Guid? channelId = await provisioner.GetOrCreateAsync(
            identity.UserId,
            identity.Provider,
            found.Value.ExternalId,
            found.Value.DisplayName,
            cancellationToken
        );
        if (channelId is null)
            return Errors.ChannelDeleted<Guid>();

        Channel channel = await db
            .Channels.IgnoreQueryFilters()
            .FirstAsync(candidate => candidate.Id == channelId, cancellationToken);
        if (channel.OwnerUserId != identity.UserId)
            return Result.Failure<Guid>(
                "This channel already belongs to another NomNomz account.",
                "TWO_ACCOUNTS"
            );

        await ChannelOnboardingWriter.OnboardAsync(
            db,
            channel,
            found.Value.DisplayName,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken
        );
        await db.SaveChangesAsync(cancellationToken);
        await eventBus.PublishAsync(
            new ChannelOnboardedEvent
            {
                BroadcasterId = channel.Id,
                OwnerUserId = channel.OwnerUserId,
                TwitchChannelId = string.Empty,
                Name = channel.Name,
            },
            cancellationToken
        );
        return Result.Success(channel.Id);
    }

    // Kick has one id for the account and its channel. A Google account is not a YouTube channel, so YouTube
    // has to tell which one belongs to it.
    private async Task<Result<PlatformChannel>> FindOnPlatformAsync(
        UserIdentity identity,
        Guid connectionId,
        CancellationToken cancellationToken
    )
    {
        if (identity.Provider == AuthEnums.LoginProvider.Kick)
            return Result.Success(
                new PlatformChannel(
                    identity.ProviderUserId,
                    identity.ProviderDisplayName ?? identity.ProviderUsername
                )
            );

        Result<DecryptedTokenDto> token = await vault.GetAccessTokenAsync(
            connectionId,
            cancellationToken
        );
        if (token.IsFailure || token.Value.IsExpired)
            return Errors.StreamerPermissionsNeeded<PlatformChannel>();

        Result<YouTubeOwnChannel> channel = await youTube.GetOwnChannelAsync(
            token.Value.Value,
            cancellationToken
        );
        if (channel.ErrorCode == "MISSING_SCOPE")
            return Errors.StreamerPermissionsNeeded<PlatformChannel>();
        if (channel.IsFailure)
            return channel.WithValue<PlatformChannel>(null!);

        return Result.Success(new PlatformChannel(channel.Value.ChannelId, channel.Value.Title));
    }

    private sealed record PlatformChannel(string ExternalId, string DisplayName);
}
