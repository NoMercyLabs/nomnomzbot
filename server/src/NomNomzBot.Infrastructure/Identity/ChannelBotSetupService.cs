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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <inheritdoc cref="IChannelBotSetupService"/>
public sealed class ChannelBotSetupService(
    IApplicationDbContext db,
    IBillingTierService billingTiers,
    IBotModeratorStatusReader standings,
    IBotModeratorStatusService moderatorStatus,
    IChatSenderPolicy senderPolicy,
    IChatProvider chat
) : IChannelBotSetupService
{
    private const string HelloLine = "Hi chat! I am the bot of this channel.";

    public async Task<Result<ChannelBotSetupDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Result<EntitlementDto> entitlement = await billingTiers.GetEntitlementAsync(
            broadcasterId,
            cancellationToken
        );
        if (entitlement.IsFailure)
            return entitlement.WithValue<ChannelBotSetupDto>(null!);

        string? choice = await ReadChoiceAsync(broadcasterId, cancellationToken);
        BotModeratorReading reading = await standings.ReadAsync(broadcasterId, cancellationToken);
        if (choice is not null && reading.Standing == BotModeratorStanding.NotObserved)
        {
            // A failed check leaves the role unknown, and the guide says so.
            await moderatorStatus.ReconcileAsync(broadcasterId, cancellationToken);
            reading = await standings.ReadAsync(broadcasterId, cancellationToken);
        }

        BotAccount? shared = await db
            .BotAccounts.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                bot =>
                    bot.IdentityType == AuthEnums.BotIdentityType.Shared
                    && bot.Platform == AuthEnums.Platform.Twitch
                    && bot.IsActive
                    && bot.DeletedAt == null
                    && bot.ConnectionId != null,
                cancellationToken
            );

        return Result.Success(
            new ChannelBotSetupDto(
                choice,
                entitlement.Value.AllowsCustomBotName,
                await NameAsync(shared?.BotUserId, shared?.BotUsername, cancellationToken),
                await NameAsync(
                    reading.Bot?.TwitchUserId,
                    reading.Bot?.Username,
                    cancellationToken
                ),
                reading.Standing switch
                {
                    BotModeratorStanding.Moderator => true,
                    BotModeratorStanding.NotModerator => false,
                    _ => null,
                }
            )
        );
    }

    public async Task<Result> SayHelloAsync(
        Guid callerId,
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Result allowed = await senderPolicy.CanSendAsBotAsync(
            callerId,
            broadcasterId,
            cancellationToken
        );
        if (allowed.IsFailure)
            return Result.Failure(allowed.ErrorMessage, "FORBIDDEN");

        bool sent = await chat.SendMessageAsync(broadcasterId, HelloLine, cancellationToken);
        return sent switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "Twitch did not accept the line. Sign the bot in again.",
                "SERVICE_UNAVAILABLE"
            ),
        };
    }

    private async Task<string?> ReadChoiceAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        if (await ChannelOwnBots.Of(db, broadcasterId).AnyAsync(cancellationToken))
            return AuthEnums.BotChoice.Own;

        return await db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.BotChoice)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<BotAccountNameDto?> NameAsync(
        string? twitchUserId,
        string? login,
        CancellationToken cancellationToken
    )
    {
        if (twitchUserId is null || login is null)
            return null;

        string? picture = await db
            .Users.Where(user => user.TwitchUserId == twitchUserId)
            .Select(user => user.ProfileImageUrl)
            .FirstOrDefaultAsync(cancellationToken);
        return new(twitchUserId, login, picture);
    }
}
