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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The Kick half of <see cref="ChannelBotSetupService"/>. Kick has no moderator role to ask for and does not
/// tell the name of the shared bot, so both stay unknown. Every voice but the own bot writes with the
/// streamer's Kick sign-in.
/// </summary>
public sealed class KickBotSetup(
    IApplicationDbContext db,
    IIntegrationOAuthService connections,
    IBotIdentityCacheInvalidation botIdentities
)
{
    private const string WriteInChat = "chat:write";

    public Task<bool> IsKickAsync(Guid broadcasterId, CancellationToken cancellationToken) =>
        db.Channels.AnyAsync(
            channel => channel.Id == broadcasterId && channel.Provider == AuthEnums.Platform.Kick,
            cancellationToken
        );

    public async Task<ChannelBotSetupDto> GetAsync(
        Guid broadcasterId,
        bool ownBotAllowed,
        CancellationToken cancellationToken
    )
    {
        IntegrationConnection? ownBot = await KickConnections.OwnBotAsync(
            db,
            broadcasterId,
            cancellationToken
        );
        IntegrationConnection? streamer = await StreamerAsync(broadcasterId, cancellationToken);

        return new(
            await ChannelVoices.ReadOnKickAsync(db, broadcasterId, cancellationToken),
            ownBotAllowed,
            SharedBot: null,
            SpeakingBot: await NameAsync(ownBot, cancellationToken),
            IsModerator: null,
            OwnAccount: await NameAsync(streamer, cancellationToken),
            OwnAccountCanChat: MayWrite(streamer)
        );
    }

    public async Task<Result> ChooseAsync(
        Guid broadcasterId,
        string? choice,
        CancellationToken cancellationToken
    )
    {
        Result allowed = await MayChooseAsync(broadcasterId, choice, cancellationToken);
        if (allowed.IsFailure)
            return allowed;

        Channel? channel = await db.Channels.FirstOrDefaultAsync(
            row => row.Id == broadcasterId,
            cancellationToken
        );
        if (channel is null)
            return Result.Failure("Channel not found.", "NOT_FOUND");

        Result left = await SignOwnBotOutAsync(channel, cancellationToken);
        if (left.IsFailure)
            return left;

        channel.BotChoice = choice;
        await db.SaveChangesAsync(cancellationToken);
        botIdentities.InvalidateTenant(broadcasterId);
        return Result.Success();
    }

    private async Task<Result> MayChooseAsync(
        Guid broadcasterId,
        string? choice,
        CancellationToken cancellationToken
    ) =>
        choice switch
        {
            null => Result.Success(),
            AuthEnums.BotChoice.Shared or AuthEnums.BotChoice.Streamer => MayWrite(
                await StreamerAsync(broadcasterId, cancellationToken)
            ) switch
            {
                true => Result.Success(),
                false => Result.Failure(
                    "Your Kick sign-in may not write in chat yet. Connect Kick again first.",
                    "VALIDATION_FAILED"
                ),
            },
            _ => Result.Failure(ChannelBotSetupService.UnknownChoice, "VALIDATION_FAILED"),
        };

    /// <summary>A connected own bot always speaks, so another choice only works after it is gone.</summary>
    private async Task<Result> SignOwnBotOutAsync(
        Channel channel,
        CancellationToken cancellationToken
    )
    {
        if (await KickConnections.OwnBotAsync(db, channel.Id, cancellationToken) is null)
            return Result.Success();

        // The bot can be connected on this channel, on the main channel, or on both.
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, channel.Id, cancellationToken);
        foreach (Guid channelId in new[] { channel.Id, mainChannelId }.Distinct())
        {
            Result left = await connections.DisconnectAsync(
                channelId,
                AuthEnums.IntegrationProvider.KickBot,
                channel.OwnerUserId,
                cancellationToken
            );
            if (left.IsFailure)
                return left;
        }
        return Result.Success();
    }

    private async Task<IntegrationConnection?> StreamerAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        string? accountId = await db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.ExternalChannelId)
            .FirstOrDefaultAsync(cancellationToken);
        return accountId switch
        {
            null => null,
            _ => await KickConnections.StreamerAsync(
                db,
                broadcasterId,
                accountId,
                cancellationToken
            ),
        };
    }

    private static bool MayWrite(IntegrationConnection? connection) =>
        connection is not null
        && connection.Scopes.Contains(WriteInChat, StringComparer.OrdinalIgnoreCase);

    private async Task<BotAccountNameDto?> NameAsync(
        IntegrationConnection? connection,
        CancellationToken cancellationToken
    )
    {
        if (connection is not { ProviderAccountId: { } accountId })
            return null;

        string? picture = await db
            .UserIdentities.Where(identity =>
                identity.Provider == AuthEnums.Platform.Kick && identity.ProviderUserId == accountId
            )
            .Select(identity => identity.ProviderAvatarUrl)
            .FirstOrDefaultAsync(cancellationToken);
        return new(accountId, connection.ProviderAccountName ?? accountId, picture);
    }
}
