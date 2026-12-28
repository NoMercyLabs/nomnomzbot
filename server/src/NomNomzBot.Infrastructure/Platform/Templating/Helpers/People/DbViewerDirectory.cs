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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.People;

/// <summary>
/// The user table behind <see cref="IViewerDirectory"/>. The trigger user comes from the seeds
/// (<c>user</c>, <c>user.name</c>, <c>user.id</c>, <c>user.provider</c>); the target is the typed first argument,
/// mapped to a login by the shared mention resolver. A person without a row still gets a reference, with no key.
/// </summary>
internal sealed class DbViewerDirectory : IViewerDirectory
{
    private const string DefaultProvider = "twitch";

    public Task<ViewerRef?> ResolveAsync(
        IServiceProvider services,
        ViewerSide side,
        IReadOnlyDictionary<string, string> seeds,
        CancellationToken cancellationToken
    ) =>
        (side == ViewerSide.User) switch
        {
            true => ResolveUserAsync(services, seeds, cancellationToken),
            false => ResolveTargetAsync(services, seeds, cancellationToken),
        };

    private static async Task<ViewerRef?> ResolveUserAsync(
        IServiceProvider services,
        IReadOnlyDictionary<string, string> seeds,
        CancellationToken ct
    )
    {
        string id = Seed(seeds, "user.id");
        string login = Seed(seeds, "user.name");
        if (id.Length == 0 && login.Length == 0)
            return null;

        string provider = Seed(seeds, "user.provider");
        string display = Seed(seeds, "user");
        IApplicationDbContext db = services.GetRequiredService<IApplicationDbContext>();
        User? row = await FindUserRowAsync(db, id, provider, ct);
        // A Kick or YouTube number can be somebody else on Twitch, so it never stands in for a Twitch id.
        string? platformId = id.Length > 0 && !Guid.TryParse(id, out _) ? id : null;
        bool isOnTwitch = provider.Length == 0 || provider == DefaultProvider;
        string? twitchId = row?.TwitchUserId ?? (isOnTwitch ? platformId : null);
        return new ViewerRef(
            row?.Id,
            isOnTwitch ? twitchId : platformId,
            login.Length > 0 ? login : row?.Username ?? string.Empty,
            display.Length > 0 ? display : row?.DisplayName ?? login,
            provider.Length > 0 ? provider : DefaultProvider
        )
        {
            TwitchUserId = twitchId,
        };
    }

    private static async Task<ViewerRef?> ResolveTargetAsync(
        IServiceProvider services,
        IReadOnlyDictionary<string, string> seeds,
        CancellationToken ct
    )
    {
        string typed = Seed(seeds, "target").TrimStart('@');
        if (typed.Length == 0)
            return null;

        IMentionTargetResolver resolver = services.GetRequiredService<IMentionTargetResolver>();
        string login = (await resolver.ResolveLoginAsync(typed, ct)).ToLowerInvariant();
        IApplicationDbContext db = services.GetRequiredService<IApplicationDbContext>();
        string provider = Seed(seeds, "user.provider");
        User? row = await FindNamedRowAsync(db, login, provider, ct);
        return new ViewerRef(
            row?.Id,
            row?.TwitchUserId,
            login,
            row?.DisplayName ?? typed,
            provider.Length > 0 ? provider : DefaultProvider
        )
        {
            TwitchUserId = row?.TwitchUserId,
        };
    }

    /// <summary>In Kick or YouTube chat a name first means the person who has it there.</summary>
    private static async Task<User?> FindNamedRowAsync(
        IApplicationDbContext db,
        string login,
        string provider,
        CancellationToken ct
    )
    {
        if (provider.Length > 0 && provider != DefaultProvider)
        {
            User? local = await db
                .Users.AsNoTracking()
                .FirstOrDefaultAsync(
                    user =>
                        db.UserIdentities.Any(identity =>
                            identity.UserId == user.Id
                            && identity.Provider == provider
                            && identity.ProviderUsername.ToLower() == login
                        ),
                    ct
                );
            if (local is not null)
                return local;
        }

        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == login, ct);
    }

    /// <summary>Redemption paths seed the user key itself; chat paths seed the provider's id.</summary>
    private static async Task<User?> FindUserRowAsync(
        IApplicationDbContext db,
        string externalId,
        string provider,
        CancellationToken ct
    )
    {
        if (externalId.Length == 0)
            return null;

        if (Guid.TryParse(externalId, out Guid direct))
            return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == direct, ct);

        if (provider.Length > 0)
        {
            Guid viaIdentity = await db
                .UserIdentities.AsNoTracking()
                .Where(i => i.Provider == provider && i.ProviderUserId == externalId)
                .Select(i => i.UserId)
                .FirstOrDefaultAsync(ct);
            if (viaIdentity != Guid.Empty)
                return await db
                    .Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == viaIdentity, ct);
            if (provider != DefaultProvider)
                return null;
        }

        return await db
            .Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.TwitchUserId == externalId, ct);
    }

    private static string Seed(IReadOnlyDictionary<string, string> seeds, string key) =>
        seeds.TryGetValue(key, out string? value) ? value.Trim() : string.Empty;
}
