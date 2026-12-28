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

using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// A guarded service that needs itself must stop the build of the container with the names of the circle. Behind a
/// factory the container did not see it, and the bot hung at its start without a word.
/// </summary>
public sealed class GuardedServiceRegistrationTests
{
    [Fact]
    public void A_guarded_service_that_needs_itself_is_refused_when_the_container_is_built()
    {
        ServiceCollection services = new();
        services.AddGuarded<IStore, StoreThatNeedsTheTill, GuardedStore>();
        services.AddScoped<Till>();

        Action build = () =>
            services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        build
            .Should()
            .Throw<AggregateException>()
            .WithInnerException<InvalidOperationException>()
            .WithMessage("*circular dependency*");
    }

    [Fact]
    public void A_guarded_service_is_the_guard_around_the_real_one()
    {
        ServiceCollection services = new();
        services.AddGuarded<IStore, Store, GuardedStore>();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        IStore store = scope.ServiceProvider.GetRequiredService<IStore>();

        store.Should().BeOfType<GuardedStore>().Which.Inner.Should().BeOfType<Store>();
    }

    private interface IStore;

    private sealed class Store : IStore;

    private sealed class StoreThatNeedsTheTill(Till till) : IStore
    {
        public Till Till { get; } = till;
    }

    private sealed class Till(IStore store)
    {
        public IStore Store { get; } = store;
    }

    private sealed class GuardedStore(
        [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IStore inner
    ) : IStore
    {
        public IStore Inner { get; } = inner;
    }
}
