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

using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// The production registrations (<c>AddApplication</c> + <c>AddInfrastructure</c>, the same scan the app boots
/// with), built once. Extractors read the registrations and resolve the stateless strategies from it.
/// </summary>
public static class CapabilityContainer
{
    private static readonly Lazy<ServiceCollection> BuiltServices = new(BuildServices);
    private static readonly Lazy<ServiceProvider> BuiltProvider = new(() =>
        BuiltServices.Value.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = false }
        )
    );

    public static ServiceCollection Services => BuiltServices.Value;

    public static ServiceProvider Provider => BuiltProvider.Value;

    /// <summary>The four product assemblies, for the reflection scans that are the second method of a count.</summary>
    public static IReadOnlyList<Assembly> ProductAssemblies { get; } =
    [
        typeof(IDomainEvent).Assembly,
        typeof(global::NomNomzBot.Application.DependencyInjection).Assembly,
        typeof(global::NomNomzBot.Infrastructure.DependencyInjection).Assembly,
        typeof(Api.Controllers.BaseController).Assembly,
    ];

    /// <summary>Every concrete class of the product assemblies that is assignable to <paramref name="contract"/>.</summary>
    public static List<Type> ConcreteTypesOf(Type contract) =>
        [
            .. ProductAssemblies
                .SelectMany(a => a.GetTypes())
                .Where(t =>
                    t is { IsAbstract: false, IsInterface: false } && contract.IsAssignableFrom(t)
                )
                .OrderBy(t => t.FullName, StringComparer.Ordinal),
        ];

    /// <summary>
    /// The registered implementation types of one contract, from the service descriptors, so no instance is built.
    /// </summary>
    public static List<Type> RegisteredImplementationsOf(Type contract) =>
        [
            .. Services
                .Where(d => d.ServiceType == contract && d.ImplementationType is not null)
                .Select(d => d.ImplementationType!)
                .Distinct()
                .OrderBy(t => t.FullName, StringComparer.Ordinal),
        ];

    /// <summary>The <c>ActionType</c> of every registered pipeline step, each once, in order.</summary>
    public static List<string> RegisteredActionTypes() =>
        [
            .. RegisteredImplementationsOf(typeof(ICommandAction))
                .Select(t => Create<ICommandAction>(t).ActionType)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>An instance with no constructor run. Safe only to read members that use no injected state.</summary>
    public static T Bare<T>(Type type)
        where T : class =>
        (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);

    /// <summary>
    /// The registered type built through the container; when a dependency cannot be built here, a bare
    /// instance instead. Safe only for members that read no injected state.
    /// </summary>
    public static T Create<T>(Type type)
        where T : class
    {
        try
        {
            using IServiceScope scope = Provider.CreateScope();
            return (T)ActivatorUtilities.CreateInstance(scope.ServiceProvider, type);
        }
        catch (Exception ex)
            when (ex is InvalidOperationException or ArgumentException or TypeLoadException)
        {
            return Bare<T>(type);
        }
    }

    private static ServiceCollection BuildServices()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = Convert.ToBase64String(new byte[32]),
                    ["Jwt:Secret"] = "capability-extract-secret-key-at-least-32-characters-long!!",
                    ["ConnectionStrings:DefaultConnection"] =
                        "Host=localhost;Database=capability_extract;Username=test;Password=test",
                }
            )
            .Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);
        return services;
    }
}
