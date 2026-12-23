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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Platform.Templating;

/// <summary>
/// The people a ranking or random variable passes over, read when a variable first asks and kept for the render.
/// </summary>
internal static class HiddenViewers
{
    private const string ItemKey = "privacy.hidden";

    public static Task<HiddenPeople> ForAsync(
        TemplateRenderScope scope,
        IServiceScopeFactory scopes,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        if (scope.Items.TryGetValue(ItemKey, out object? kept) && kept is Task<HiddenPeople> read)
            return read;
        Task<HiddenPeople> loading = LoadAsync(scopes, broadcasterId, cancellationToken);
        scope.Items[ItemKey] = loading;
        return loading;
    }

    private static async Task<HiddenPeople> LoadAsync(
        IServiceScopeFactory scopes,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        using IServiceScope services = scopes.CreateScope();
        IApplicationDbContext db =
            services.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await db.HiddenFromBoardsAsync(broadcasterId, cancellationToken);
    }
}
