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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Identity;

/// <inheritdoc cref="IChannelBotSetupService"/>
public sealed class ChannelBotSetupService(
    IApplicationDbContext db,
    IBillingTierService billingTiers,
    IBotModeratorStatusReader standings,
    IBotModeratorStatusService moderatorStatus,
    IChatSenderPolicy senderPolicy,
    IChatProvider chat,
    IAuthService auth,
    IBotIdentityCacheInvalidation botIdentities,
    ChannelChatReader chatReader,
    KickBotSetup kick
) : IChannelBotSetupService
{
    internal const string UnknownChoice =
        "Choose \"shared\" or \"streamer\". An own bot is chosen by signing it in.";

    private const string HelloLine = "Hi chat! I am the bot of this channel.";

    public async Task<Result<ChannelBotSetupDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // The plan is on the streamer's main channel, also when this is their Kick channel.
        Result<EntitlementDto> entitlement = await billingTiers.GetEntitlementAsync(
            await ConfigOwner.ResolveAsync(db, broadcasterId, cancellationToken),
            cancellationToken
        );
        if (entitlement.IsFailure)
            return entitlement.WithValue<ChannelBotSetupDto>(null!);

        if (await kick.IsKickAsync(broadcasterId, cancellationToken))
            return Result.Success(
                await kick.GetAsync(
                    broadcasterId,
                    entitlement.Value.AllowsCustomBotName,
                    cancellationToken
                )
            );

        string? choice = await ChannelVoices.ReadAsync(db, broadcasterId, cancellationToken);
        BotModeratorReading reading = await standings.ReadAsync(broadcasterId, cancellationToken);
        if (choice is not null && reading.Standing == BotModeratorStanding.NotObserved)
        {
            // A failed check leaves the role unknown, and the guide says so.
            await moderatorStatus.ReconcileAsync(broadcasterId, cancellationToken);
            reading = await standings.ReadAsync(broadcasterId, cancellationToken);
        }

        BotAccount? shared = await SharedBots()
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);
        User? streamer = await db
            .Channels.Where(channel =>
                channel.Id == broadcasterId && channel.Provider == AuthEnums.Platform.Twitch
            )
            .Join(db.Users, channel => channel.OwnerUserId, user => user.Id, (_, user) => user)
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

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
                },
                await NameAsync(streamer?.TwitchUserId, streamer?.DisplayName, cancellationToken),
                await StreamerMayChatAsync(broadcasterId, cancellationToken)
            )
        );
    }

    public async Task<Result> ChooseAsync(
        Guid broadcasterId,
        string? choice,
        CancellationToken cancellationToken = default
    )
    {
        if (await kick.IsKickAsync(broadcasterId, cancellationToken))
            return await kick.ChooseAsync(broadcasterId, choice, cancellationToken);

        Result allowed = await MayChooseAsync(broadcasterId, choice, cancellationToken);
        if (allowed.IsFailure)
            return allowed;

        if (await ChannelOwnBots.Of(db, broadcasterId).AnyAsync(cancellationToken))
        {
            Result left = await auth.DisconnectChannelBotAsync(broadcasterId, cancellationToken);
            if (left.IsFailure)
                return left;
        }

        Channel? channel = await db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterId,
            cancellationToken
        );
        if (channel is null)
            return Result.Failure("Channel not found.", "NOT_FOUND");

        channel.BotChoice = choice;
        // Asking for the bot again undoes an earlier /unmod, so it gets the role back.
        if (choice == AuthEnums.BotChoice.Shared)
            channel.BotModeratorRemovedAt = null;
        await db.SaveChangesAsync(cancellationToken);

        botIdentities.InvalidateTenant(broadcasterId);
        await chatReader.FollowVoiceAsync(broadcasterId, cancellationToken);
        // A role that Twitch refuses now is told by the setup page and the inbox; the choice itself stands.
        if (choice == AuthEnums.BotChoice.Shared)
            await moderatorStatus.ReconcileAsync(broadcasterId, cancellationToken);
        return Result.Success();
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

        if (await chat.SendMessageAsync(broadcasterId, HelloLine, cancellationToken))
            return Result.Success();

        string platform = await kick.IsKickAsync(broadcasterId, cancellationToken) switch
        {
            true => "Kick",
            false => "Twitch",
        };
        return Result.Failure(
            $"{platform} did not accept the line. Sign the bot in again.",
            "SERVICE_UNAVAILABLE"
        );
    }

    /// <summary>A choice that could not say a single line is refused, with the step that fixes it.</summary>
    private async Task<Result> MayChooseAsync(
        Guid broadcasterId,
        string? choice,
        CancellationToken cancellationToken
    ) =>
        choice switch
        {
            null => Result.Success(),
            AuthEnums.BotChoice.Shared => await SharedBots().AnyAsync(cancellationToken) switch
            {
                true => Result.Success(),
                false => Result.Failure(
                    "No shared bot is connected to this server.",
                    "SERVICE_UNAVAILABLE"
                ),
            },
            AuthEnums.BotChoice.Streamer => await StreamerMayChatAsync(
                broadcasterId,
                cancellationToken
            ) switch
            {
                true => Result.Success(),
                false => Result.Failure(
                    "Your Twitch sign-in may not write in chat yet. Sign in to Twitch again first.",
                    "VALIDATION_FAILED"
                ),
            },
            _ => Result.Failure(UnknownChoice, "VALIDATION_FAILED"),
        };

    private IQueryable<BotAccount> SharedBots() =>
        db
            .BotAccounts.IgnoreQueryFilters()
            .Where(bot =>
                bot.IdentityType == AuthEnums.BotIdentityType.Shared
                && bot.Platform == AuthEnums.Platform.Twitch
                && bot.IsActive
                && bot.DeletedAt == null
                && bot.ConnectionId != null
            );

    /// <summary>Read from the stored grant, because asking the token resolver would report a gap nobody chose.</summary>
    private async Task<bool> StreamerMayChatAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        IntegrationConnection? signIn = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                connection =>
                    connection.BroadcasterId == broadcasterId
                    && connection.Provider == AuthEnums.IntegrationProvider.Twitch
                    && connection.DeletedAt == null,
                cancellationToken
            );
        return signIn is not null
            && signIn.Scopes.Contains(TwitchScopes.UserWriteChat, StringComparer.OrdinalIgnoreCase);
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
