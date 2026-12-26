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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// One platform account of a person, linked or not. A row on it is theirs when it was written after <c>After</c>,
/// the moment someone else let go of the account, and up to <c>Until</c>, the moment they unlinked it themselves.
/// </summary>
internal sealed record PersonAccount(string Provider, string Id, DateTime? After, DateTime? Until)
{
    /// <summary>
    /// The same limit as <c>After</c> for a table that an erasure leaves alone. An erasure removes who held which
    /// account, so a row from before it can be an erased person's, unless this person held the account by then.
    /// </summary>
    public DateTime? KeptRowsAfter { get; init; } = After;

    public bool HeldAt(DateTime moment) =>
        (After is null || moment > After) && (Until is null || moment <= Until);

    /// <summary>Every account of <paramref name="user"/>. The export and the erasure both ask here.</summary>
    public static async Task<IReadOnlyList<PersonAccount>> AllOfAsync(
        IApplicationDbContext db,
        User user,
        CancellationToken cancellationToken
    )
    {
        List<UserIdentity> own = await db
            .UserIdentities.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(identity => identity.UserId == user.Id)
            .ToListAsync(cancellationToken);
        List<HeldAccount> held =
        [
            .. own.Select(identity => new HeldAccount(
                identity.Provider,
                identity.ProviderUserId,
                IsSignUpAccount(user, own, identity) ? user.CreatedAt : identity.LinkedAt,
                identity.DeletedAt
            )),
        ];
        if (!string.IsNullOrEmpty(user.TwitchUserId))
        {
            bool hasRow = own.Any(identity =>
                IsSameAccount(identity, AuthEnums.Platform.Twitch, user.TwitchUserId)
            );
            held.Add(
                new(
                    AuthEnums.Platform.Twitch,
                    user.TwitchUserId,
                    Since: hasRow ? null : user.CreatedAt,
                    Until: null
                )
            );
        }

        List<string> ids = [.. held.Select(account => account.Id).Distinct()];
        List<UserIdentity> others = await db
            .UserIdentities.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(identity => identity.UserId != user.Id && ids.Contains(identity.ProviderUserId))
            .ToListAsync(cancellationToken);
        DateTime? lastErasure = await db
            .ErasureRequests.Where(request =>
                request.SubjectUserId != user.Id
                && request.RequestType == "erasure"
                && request.Status == ErasureRequestStatus.Completed
            )
            .MaxAsync(request => request.CompletedAt, cancellationToken);

        // User.TwitchUserId keeps the old id after an unlink, so it proves nothing once someone else holds it.
        return
        [
            .. held.Where(account => account.Until is not null || !IsHeldByAnother(others, account))
                .Select(account => Bounded(account, others, lastErasure))
                .Distinct(),
        ];
    }

    private static PersonAccount Bounded(
        HeldAccount account,
        List<UserIdentity> others,
        DateTime? lastErasure
    )
    {
        DateTime? letGo = LastLetGo(others, account);
        DateTime? unproven = account.Since < lastErasure ? account.Since : lastErasure;
        return new(account.Provider, account.Id, letGo, account.Until)
        {
            KeptRowsAfter = new[] { letGo, unproven }.Max(),
        };
    }

    // The person came in with this account, so it is theirs from the start; the identity row can be younger.
    private static bool IsSignUpAccount(User user, List<UserIdentity> own, UserIdentity identity) =>
        identity.Provider == AuthEnums.Platform.Twitch
        && identity.ProviderUserId == user.TwitchUserId
        && own.Count(other => IsSameAccount(other, identity.Provider, identity.ProviderUserId))
            == 1;

    private static bool IsHeldByAnother(List<UserIdentity> others, HeldAccount account) =>
        others.Any(other =>
            IsSameAccount(other, account.Provider, account.Id) && other.DeletedAt is null
        );

    private static DateTime? LastLetGo(List<UserIdentity> others, HeldAccount account) =>
        others
            .Where(other =>
                IsSameAccount(other, account.Provider, account.Id)
                && (account.Until is null || other.DeletedAt < account.Until)
            )
            .Max(other => other.DeletedAt);

    private static bool IsSameAccount(UserIdentity identity, string provider, string id) =>
        identity.Provider == provider && identity.ProviderUserId == id;

    /// <summary>An account as this person's own rows tell it; <c>Since</c> is null when no row says.</summary>
    private sealed record HeldAccount(string Provider, string Id, DateTime? Since, DateTime? Until);
}
