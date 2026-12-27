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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary><see cref="IIdentityJoinService"/> over EF Core. The move is one database transaction.</summary>
public sealed class IdentityJoinService(
    IApplicationDbContext db,
    IUnitOfWork unitOfWork,
    IUserIdentityService identities,
    ISessionService sessions,
    ISessionRevocationService revocation,
    IRoleResolver roles,
    IEventBus events,
    TimeProvider clock
) : IIdentityJoinService
{
    public async Task<Result<IdentityJoin>> JoinAsync(
        Guid signedInUserId,
        ExternalIdentityProof proof,
        AuthContextDto context,
        CancellationToken cancellationToken = default
    )
    {
        ExternalIdentityProof account = proof with { Provider = proof.Provider.ToLowerInvariant() };
        Result<Guid> owner = await identities.ResolveUserAsync(
            account.Provider,
            account.ProviderUserId,
            getOrCreate: false,
            cancellationToken
        );
        if (owner.IsSuccess && owner.Value != signedInUserId)
            return await BecomeOwnerAsync(
                owner.Value,
                signedInUserId,
                account,
                context,
                cancellationToken
            );

        Result<UserIdentityDto> link = await identities.LinkAsync(
            signedInUserId,
            account,
            cancellationToken
        );
        if (link.IsSuccess)
            return Result.Success(new IdentityJoin(link.Value));

        return link.ErrorCode switch
        {
            "PROVIDER_ALREADY_LINKED" or "IDENTITY_ALREADY_LINKED" => TwoAccounts<IdentityJoin>(),
            _ => link.WithValue<IdentityJoin>(null!),
        };
    }

    private async Task<Result<IdentityJoin>> BecomeOwnerAsync(
        Guid ownerId,
        Guid personId,
        ExternalIdentityProof account,
        AuthContextDto context,
        CancellationToken cancellationToken
    )
    {
        Result<MovedPerson> moved = await unitOfWork.ExecuteInTransactionAsync(
            token => MoveEmptyPersonAsync(ownerId, personId, account, token),
            cancellationToken,
            result => result.IsSuccess
        );
        if (moved.IsFailure)
            return moved.WithValue<IdentityJoin>(null!);

        // An access token of the removed person must stop at once.
        foreach (Guid sessionId in moved.Value.SessionIds)
            await revocation.RevokeAsync(sessionId, cancellationToken);
        UserIdentityDto identity = moved.Value.Identity;
        await events.PublishAsync(
            new UserIdentityLinkedEvent
            {
                UserId = ownerId,
                Provider = identity.Provider,
                ProviderUserId = identity.ProviderUserId,
                ProviderUsername = identity.ProviderUsername,
            },
            cancellationToken
        );

        // The same channel a plain sign-in with this account opens.
        Guid? channelId = account.Provider switch
        {
            AuthEnums.Platform.Twitch => await db.Channels.TwitchSignInChannelAsync(
                ownerId,
                cancellationToken
            ),
            _ => null,
        };
        Result<SessionTokensDto> session = await sessions.CreateSessionAsync(
            ownerId,
            channelId,
            context,
            cancellationToken
        );
        if (session.IsFailure)
            return session.WithValue<IdentityJoin>(null!);

        User owner = await db.Users.FirstAsync(user => user.Id == ownerId, cancellationToken);
        return Result.Success(new IdentityJoin(identity, AuthResults.Of(session.Value, owner)));
    }

    // Can run again after a lost connection, so it starts from the database and sends nothing out.
    private async Task<Result<MovedPerson>> MoveEmptyPersonAsync(
        Guid ownerId,
        Guid personId,
        ExternalIdentityProof account,
        CancellationToken cancellationToken
    )
    {
        (db as DbContext)?.ChangeTracker.Clear();
        User? owner = await db.Users.FirstOrDefaultAsync(u => u.Id == ownerId, cancellationToken);
        User? person = await db.Users.FirstOrDefaultAsync(u => u.Id == personId, cancellationToken);
        if (owner is null || person is null || owner.CreatedAt >= person.CreatedAt)
            return TwoAccounts<MovedPerson>();

        Result<bool> blocked = await roles.IsNetworkBlockedAsync(ownerId, cancellationToken);
        if (blocked.IsFailure || blocked.Value)
            return Result.Failure<MovedPerson>(
                "This account is blocked on this NomNomzBot network and cannot sign in.",
                "NETWORK_BLOCKED"
            );

        DateTime now = clock.GetUtcNow().UtcDateTime;
        if (!await EmptyPerson.IsEmptyAsync(db, person, now, cancellationToken))
            return TwoAccounts<MovedPerson>();

        UserIdentity signIn = await db.UserIdentities.FirstAsync(
            identity => identity.UserId == personId,
            cancellationToken
        );
        if (await HoldsAsync(owner, signIn.Provider, cancellationToken))
            return TwoAccounts<MovedPerson>();

        await RefreshOwnerAsync(owner, account, now, cancellationToken);
        Result merged = await identities.MergeIdentitiesAsync(ownerId, personId, cancellationToken);
        if (merged.IsFailure)
            return merged.WithValue<MovedPerson>(null!);

        // The column is unique, so the person lets go before the owner takes it.
        if (person.TwitchUserId is { } twitchUserId)
        {
            person.TwitchUserId = null;
            await db.SaveChangesAsync(cancellationToken);
            owner.TwitchUserId = twitchUserId;
            await db.SaveChangesAsync(cancellationToken);
        }

        List<Guid> sessionIds = await db
            .AuthSessions.Where(session => session.UserId == personId)
            .Select(session => session.Id)
            .ToListAsync(cancellationToken);
        await db.Users.Where(user => user.Id == personId).ExecuteDeleteAsync(cancellationToken);
        UserIdentityDto identity = UserIdentityService.ToDto(signIn);
        (db as DbContext)?.ChangeTracker.Clear();
        return Result.Success(new MovedPerson(identity, sessionIds));
    }

    private async Task<bool> HoldsAsync(
        User owner,
        string provider,
        CancellationToken cancellationToken
    ) =>
        (provider == AuthEnums.Platform.Twitch && owner.TwitchUserId is not null)
        || await db.UserIdentities.AnyAsync(
            identity => identity.UserId == owner.Id && identity.Provider == provider,
            cancellationToken
        );

    private async Task RefreshOwnerAsync(
        User owner,
        ExternalIdentityProof account,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        UserIdentity identity = await PrimaryIdentityWriter.EnsureAsync(
            db,
            clock,
            owner.Id,
            account.Provider,
            account.ProviderUserId,
            account.Username,
            account.DisplayName,
            account.AvatarUrl,
            account.ConnectionId,
            cancellationToken
        );
        // The writer makes a new row primary; the owner keeps the primary they have.
        bool hasOtherPrimary = await db.UserIdentities.AnyAsync(
            other => other.UserId == owner.Id && other.IsPrimary && other.Id != identity.Id,
            cancellationToken
        );
        if (hasOtherPrimary)
            identity.IsPrimary = false;
        identity.LastLoginAt = now;
        owner.LastSeenAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Result<T> TwoAccounts<T>() =>
        Result.Failure<T>(
            "This account already belongs to another NomNomz account.",
            "TWO_ACCOUNTS"
        );

    private sealed record MovedPerson(UserIdentityDto Identity, IReadOnlyList<Guid> SessionIds);
}
