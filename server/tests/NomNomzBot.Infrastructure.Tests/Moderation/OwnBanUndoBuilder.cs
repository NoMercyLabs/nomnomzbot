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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>The real <see cref="OwnBanUndo"/> over a test's database, for a moderator who moderates no other channel.</summary>
internal static class OwnBanUndoBuilder
{
    public static OwnBanUndo Over(IApplicationDbContext db) =>
        new(
            db,
            new StandingRestriction(
                db,
                Substitute.For<ITwitchModerationApi>(),
                NetworkNukeServiceTests.NoModeratedChannelsPlanner(db),
                new LowTrustStatusService(db, new RecordingEventBus(), TimeProvider.System)
            )
        );

    /// <summary>One per scope, over the scope's own database context, as in the bot.</summary>
    public static IServiceCollection AddOwnBanUndo(this IServiceCollection services) =>
        services.AddScoped(provider => Over(provider.GetRequiredService<IApplicationDbContext>()));
}
