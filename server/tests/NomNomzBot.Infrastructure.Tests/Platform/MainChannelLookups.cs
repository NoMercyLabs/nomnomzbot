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
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>The real <see cref="MainChannelLookup"/> over the channels a test has.</summary>
internal static class MainChannelLookups
{
    /// <summary>Nothing is loaded in memory, so every answer comes from the database.</summary>
    public static MainChannelLookup NotLoaded(LinkedChannelsDatabase channels) =>
        Over(Substitute.For<IChannelRegistry>(), () => channels.NewContext());

    /// <summary>Every channel is loaded and is a main channel itself.</summary>
    public static MainChannelLookup OwnChannels()
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(Arg.Any<Guid>())
            .Returns(call => new ChannelContext
            {
                BroadcasterId = call.Arg<Guid>(),
                TwitchChannelId = "123",
                ChannelName = "streamer",
            });
        return Over(registry, () => Substitute.For<IApplicationDbContext>());
    }

    private static MainChannelLookup Over(
        IChannelRegistry registry,
        Func<IApplicationDbContext> newContext
    ) =>
        new(
            new ServiceCollection()
                .AddSingleton(registry)
                .AddScoped(_ => newContext())
                .BuildServiceProvider()
                .GetRequiredService<IServiceScopeFactory>()
        );
}
