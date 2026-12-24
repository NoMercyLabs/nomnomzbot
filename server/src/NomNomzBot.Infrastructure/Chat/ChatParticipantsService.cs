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
using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Reads who is in chat from Twitch and gives each person the one highest role the stored data shows, in
/// batch queries: no request per person, and nothing new is stored about anyone.
/// </summary>
public sealed class ChatParticipantsService(
    IApplicationDbContext db,
    ITwitchChatAssetsApi chatAssets,
    ChatParticipantsCache cache
) : IChatParticipantsService
{
    // Keeps the IN (...) lookups under the smallest SQL parameter limit of the supported providers.
    private const int LookupChunkSize = 400;

    public Task<Result<ChatParticipantsDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    ) => cache.GetAsync(broadcasterId, () => ReadAsync(broadcasterId, ct), ct);

    private async Task<Result<ChatParticipantsDto>> ReadAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var channel = await db
            .Channels.Where(row => row.Id == broadcasterId)
            .Select(row => new { row.TwitchChannelId, row.OwnerUserId })
            .FirstOrDefaultAsync(ct);
        if (channel is null)
            return Result.Failure<ChatParticipantsDto>("Channel not found.", "NOT_FOUND");

        List<string> platformsWithoutList = await db
            .Channels.Where(row =>
                row.OwnerUserId == channel.OwnerUserId && row.Provider != AuthEnums.Platform.Twitch
            )
            .Select(row => row.Provider)
            .Distinct()
            .ToListAsync(ct);

        TwitchChatterList read = await chatAssets.ReadAllChattersAsync(broadcasterId, ct);
        if (read.Failure is not null)
        {
            ChatParticipantsProblem? problem = ProblemOf(read.Failure.ErrorCode);
            if (problem is null)
                return Result.Failure<ChatParticipantsDto>(
                    read.Failure.ErrorMessage!,
                    read.Failure.ErrorCode!
                );

            return Result.Success(new ChatParticipantsDto([], 0, problem, platformsWithoutList));
        }

        List<ChatParticipantDto> people = await DescribeAsync(
            broadcasterId,
            channel.TwitchChannelId,
            read.Chatters,
            ct
        );
        return Result.Success(
            new ChatParticipantsDto(people, read.Total, Problem: null, platformsWithoutList)
        );
    }

    private static ChatParticipantsProblem? ProblemOf(string? errorCode) =>
        errorCode switch
        {
            TwitchErrorCodes.MissingScope => ChatParticipantsProblem.MissingScope,
            TwitchErrorCodes.NoToken or TwitchErrorCodes.Unauthorized =>
                ChatParticipantsProblem.SignIn,
            _ => null,
        };

    private async Task<List<ChatParticipantDto>> DescribeAsync(
        Guid broadcasterId,
        string? streamerTwitchId,
        IReadOnlyList<TwitchChatter> chatters,
        CancellationToken ct
    )
    {
        // Twitch pages shift while people join and leave, so one person can be on two pages.
        List<TwitchChatter> present = [.. chatters.DistinctBy(chatter => chatter.UserId)];
        Dictionary<string, User> users = [];
        HashSet<string> botAccountIds = [];
        foreach (string[] ids in present.Select(chatter => chatter.UserId).Chunk(LookupChunkSize))
        {
            Dictionary<string, User> found = await db.HoldersOnPlatformAsync(
                db.Users,
                AuthEnums.Platform.Twitch,
                ids,
                ct
            );
            foreach ((string id, User user) in found)
                users[id] = user;

            botAccountIds.UnionWith(
                await db
                    .BotAccounts.IgnoreQueryFilters()
                    .Where(bot =>
                        bot.DeletedAt == null
                        && bot.Platform == AuthEnums.Platform.Twitch
                        && ids.Contains(bot.BotUserId)
                    )
                    .Select(bot => bot.BotUserId)
                    .ToListAsync(ct)
            );
        }

        List<Guid> userIds = [.. users.Values.Select(user => user.Id)];
        HashSet<Guid> moderatorIds = [];
        Dictionary<Guid, ChatParticipantRole> standingRoles = [];
        foreach (Guid[] ids in userIds.Chunk(LookupChunkSize))
        {
            moderatorIds.UnionWith(
                await db
                    .ChannelMemberships.Where(membership =>
                        membership.BroadcasterId == broadcasterId
                        && ids.Contains(membership.UserId)
                        && membership.Source == MembershipSource.TwitchBadge
                        && (
                            membership.ManagementRole == ManagementRole.Moderator
                            || membership.ManagementRole == ManagementRole.LeadModerator
                        )
                    )
                    .Select(membership => membership.UserId)
                    .ToListAsync(ct)
            );

            List<ChannelCommunityStanding> standings = await db
                .ChannelCommunityStandings.Where(standing =>
                    standing.BroadcasterId == broadcasterId && ids.Contains(standing.UserId)
                )
                .ToListAsync(ct);
            foreach (ChannelCommunityStanding standing in standings)
                standingRoles[standing.UserId] = RoleOf(standing);
        }

        Dictionary<int, Pronoun> pronouns = await PronounsOfAsync(users.Values, ct);

        ChatParticipantRole RoleFor(TwitchChatter chatter, User? user)
        {
            if (chatter.UserId == streamerTwitchId)
                return ChatParticipantRole.Streamer;

            if (
                botAccountIds.Contains(chatter.UserId)
                || ServiceBots.Logins.Contains(chatter.UserLogin)
                || user is { IsBot: true }
            )
                return ChatParticipantRole.Bot;

            if (user is null)
                return ChatParticipantRole.Viewer;

            if (moderatorIds.Contains(user.Id))
                return ChatParticipantRole.Moderator;

            return standingRoles.GetValueOrDefault(user.Id, ChatParticipantRole.Viewer);
        }

        return
        [
            .. present.Select(chatter =>
            {
                User? user = users.GetValueOrDefault(chatter.UserId);
                return new ChatParticipantDto(
                    chatter.UserId,
                    chatter.UserLogin,
                    chatter.UserName,
                    user?.ProfileImageUrl,
                    user?.Color,
                    UserPronounDisplay.Format(
                        PronounOf(pronouns, user?.PronounId),
                        PronounOf(pronouns, user?.AltPronounId)
                    ),
                    RoleFor(chatter, user)
                );
            }),
        ];
    }

    private static ChatParticipantRole RoleOf(ChannelCommunityStanding standing) =>
        standing.Standing switch
        {
            CommunityStanding.Moderator => ChatParticipantRole.Moderator,
            CommunityStanding.Vip => ChatParticipantRole.Vip,
            CommunityStanding.Artist => ChatParticipantRole.Artist,
            CommunityStanding.Subscriber => ChatParticipantRole.Subscriber,
            _ when !string.IsNullOrEmpty(standing.SubTier) => ChatParticipantRole.Subscriber,
            _ => ChatParticipantRole.Viewer,
        };

    private async Task<Dictionary<int, Pronoun>> PronounsOfAsync(
        IEnumerable<User> users,
        CancellationToken ct
    )
    {
        List<int> ids =
        [
            .. users
                .SelectMany(user => new[] { user.PronounId, user.AltPronounId })
                .OfType<int>()
                .Distinct(),
        ];
        return await db
            .Pronouns.Where(pronoun => ids.Contains(pronoun.Id))
            .ToDictionaryAsync(pronoun => pronoun.Id, ct);
    }

    private static Pronoun? PronounOf(Dictionary<int, Pronoun> pronouns, int? id) =>
        id is int known ? pronouns.GetValueOrDefault(known) : null;
}
