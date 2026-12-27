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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// <see cref="IArrivalService"/> over EF Core. The person's channels are other tenants than the one of the
/// request, so every channel read looks past the tenant filter and leaves deleted rows out itself.
/// </summary>
public sealed class ArrivalService(IApplicationDbContext db) : IArrivalService
{
    private const string BroadcasterRole = "broadcaster";

    public async Task<Result<ArrivalDto>> GetAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        User? person = await db.Users.FirstOrDefaultAsync(
            user => user.Id == userId,
            cancellationToken
        );
        return person switch
        {
            null => Result.Failure<ArrivalDto>("User not found.", "NOT_FOUND"),
            _ => Result.Success(await DescribeAsync(person, cancellationToken)),
        };
    }

    public async Task<Result<ArrivalDto>> SetIntentAsync(
        Guid userId,
        string intent,
        CancellationToken cancellationToken = default
    )
    {
        if (!AuthEnums.ArrivalIntent.IsKnown(intent))
            return Result.Failure<ArrivalDto>(
                "The answer must be stream, moderate or watch.",
                "VALIDATION_FAILED"
            );

        User? person = await db.Users.FirstOrDefaultAsync(
            user => user.Id == userId,
            cancellationToken
        );
        if (person is null)
            return Result.Failure<ArrivalDto>("User not found.", "NOT_FOUND");

        person.ArrivalIntent = intent;
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(await DescribeAsync(person, cancellationToken));
    }

    private async Task<ArrivalDto> DescribeAsync(User person, CancellationToken cancellationToken)
    {
        List<ArrivalChannelDto> own = await OwnChannelsAsync(person.Id, cancellationToken);
        List<ArrivalChannelDto> helped = await HelpedChannelsAsync(person.Id, cancellationToken);
        List<ArrivalChannelDto> channels = [.. own, .. helped];

        return new(
            Known: channels.Count > 0 || person.ArrivalIntent is not null,
            person.ArrivalIntent,
            await PlatformAsync(person, cancellationToken),
            person.Username,
            person.DisplayName,
            own.FirstOrDefault()?.Id,
            channels
        );
    }

    private async Task<string> PlatformAsync(User person, CancellationToken cancellationToken) =>
        await db
            .UserIdentities.Where(identity =>
                identity.UserId == person.Id && identity.LastLoginAt != null
            )
            .OrderByDescending(identity => identity.LastLoginAt)
            .Select(identity => identity.Provider)
            .FirstOrDefaultAsync(cancellationToken)
        ?? person.Platform;

    // A channel that was never onboarded was opened by one of its moderators, so its owner is still new here.
    private Task<List<ArrivalChannelDto>> OwnChannelsAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.DeletedAt == null && channel.IsOnboarded)
            .OwnedBy(userId)
            .Select(channel => new ArrivalChannelDto(
                channel.Id,
                channel.Name,
                channel.User.DisplayName,
                channel.Provider,
                BroadcasterRole
            ))
            .ToListAsync(cancellationToken);

    private async Task<List<ArrivalChannelDto>> HelpedChannelsAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        Dictionary<Guid, string> roles = await RolesAsync(userId, cancellationToken);
        if (roles.Count == 0)
            return [];

        // Only an active channel lets a helper in.
        List<Guid> channelIds = [.. roles.Keys];
        List<Channel> channels = await db
            .Channels.IgnoreQueryFilters()
            .AsNoTracking()
            .Include(channel => channel.User)
            .Where(channel =>
                channelIds.Contains(channel.Id)
                && channel.OwnerUserId != userId
                && channel.DeletedAt == null
                && channel.Status == AuthEnums.ChannelStatus.Active
            )
            .OrderBy(channel => channel.NameNormalized)
            .ThenBy(channel => channel.Id)
            .ToListAsync(cancellationToken);

        return
        [
            .. channels.Select(channel => new ArrivalChannelDto(
                channel.Id,
                channel.Name,
                channel.User.DisplayName,
                channel.Provider,
                roles[channel.Id]
            )),
        ];
    }

    // The management role wins over the moderator list: it can be higher.
    private async Task<Dictionary<Guid, string>> RolesAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        Dictionary<Guid, string> roles = await db
            .ChannelModerators.IgnoreQueryFilters()
            .Where(moderator => moderator.UserId == userId && moderator.DeletedAt == null)
            .Select(moderator => new { moderator.ChannelId, moderator.Role })
            .ToDictionaryAsync(
                moderator => moderator.ChannelId,
                moderator => moderator.Role,
                cancellationToken
            );

        List<ChannelMembership> memberships = await db
            .ChannelMemberships.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(membership => membership.UserId == userId && membership.DeletedAt == null)
            .ToListAsync(cancellationToken);
        foreach (ChannelMembership membership in memberships)
            roles[membership.BroadcasterId] = membership
                .ManagementRole.ToString()
                .ToLowerInvariant();

        return roles;
    }
}
