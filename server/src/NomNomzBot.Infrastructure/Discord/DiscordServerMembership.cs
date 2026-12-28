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
using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// Proves that a Discord id belongs to the streamer's own connected server. One bot account sits in the servers
/// of every streamer, so Discord itself accepts a channel or a person from someone else's server: only this
/// check keeps one streamer out of the server of another. When Discord cannot answer, the id is refused.
/// </summary>
internal static class DiscordServerMembership
{
    /// <summary>Success only when the channel is on the server of this streamer's connection.</summary>
    public static async Task<Result> RequireChannelAsync(
        IApplicationDbContext db,
        IDiscordBotGateway gateway,
        Guid broadcasterId,
        Guid connectionId,
        string discordChannelId,
        CancellationToken ct
    )
    {
        string? guildId = await GuildIdAsync(db, broadcasterId, connectionId, ct);
        if (guildId is null)
            return Errors.NotFound<object>("Discord connection", connectionId.ToString());

        Result<IReadOnlyList<DiscordGuildChannelDto>> channels =
            await gateway.GetGuildChannelsAsync(broadcasterId, guildId, ct);
        if (channels.IsFailure)
            return Result.Failure(channels.ErrorMessage, channels.ErrorCode, channels.ErrorDetail);

        string wanted = discordChannelId.Trim();
        return channels.Value.Any(c => c.Id == wanted) switch
        {
            true => Result.Success(),
            false => Errors.ValidationFailed(
                "That Discord channel is not on your connected server. Pick a channel from the list."
            ),
        };
    }

    /// <summary>Success only when the person is a member of the server of this streamer's connection.</summary>
    public static async Task<Result> RequireMemberAsync(
        IApplicationDbContext db,
        IDiscordBotGateway gateway,
        Guid broadcasterId,
        Guid connectionId,
        string discordMemberId,
        CancellationToken ct
    )
    {
        string? guildId = await GuildIdAsync(db, broadcasterId, connectionId, ct);
        if (guildId is null)
            return Errors.NotFound<object>("Discord connection", connectionId.ToString());

        Result<DiscordGuildMemberDto> member = await gateway.GetGuildMemberAsync(
            broadcasterId,
            guildId,
            discordMemberId,
            ct
        );

        return member switch
        {
            { IsSuccess: true } when member.Value.Id == discordMemberId => Result.Success(),
            { IsFailure: true, ErrorCode: not "DISCORD_NOT_FOUND" } => Result.Failure(
                member.ErrorMessage,
                member.ErrorCode,
                member.ErrorDetail
            ),
            _ => Errors.ValidationFailed("That person is not a member of your Discord server."),
        };
    }

    private static Task<string?> GuildIdAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct
    ) =>
        db
            .DiscordGuildConnections.Where(c =>
                c.Id == connectionId && c.BroadcasterId == broadcasterId
            )
            .Select(c => (string?)c.GuildId)
            .FirstOrDefaultAsync(ct);
}
