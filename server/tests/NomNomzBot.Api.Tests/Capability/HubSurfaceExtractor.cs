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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Api.Extensions;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// The SignalR hubs, mapped by the production <c>MapApiHubs()</c> on a test host. Each hub gives one entry, one
/// per public hub method, and one per client-interface method. The second method scans the Api assembly for
/// <c>Hub</c> subclasses and counts the same three things without a host.
/// </summary>
public static class HubSurfaceExtractor
{
    public static async Task<RawList> ExtractAsync()
    {
        using IHost host = await new HostBuilder()
            .ConfigureWebHost(web =>
                web.UseTestServer()
                    .ConfigureServices(services =>
                    {
                        services.AddRouting();
                        services.AddLogging();
                        services.AddApiSignalR(enableDetailedErrors: false);
                    })
                    .Configure(app =>
                    {
                        app.UseRouting();
                        app.UseEndpoints(endpoints => endpoints.MapApiHubs());
                    })
            )
            .StartAsync();

        List<(string Path, Type Hub)> mapped =
        [
            .. host
                .Services.GetRequiredService<EndpointDataSource>()
                .Endpoints.OfType<RouteEndpoint>()
                .Select(e =>
                    (
                        Path: e.RoutePattern.RawText ?? string.Empty,
                        Meta: e.Metadata.GetMetadata<HubMetadata>()
                    )
                )
                .Where(x => x.Meta is not null)
                .Select(x => (x.Path, x.Meta!.HubType))
                .DistinctBy(x => x.HubType)
                .OrderBy(x => x.Path, StringComparer.Ordinal),
        ];

        List<object> entries = [];
        foreach ((string path, Type hub) in mapped)
        {
            Type client = ClientOf(hub);
            entries.Add(
                new
                {
                    Name = hub.Name,
                    Kind = "hub",
                    Source = hub.FullName,
                    Route = path,
                    Client = client.Name,
                }
            );
            entries.AddRange(HubMethods(hub).Select(m => Describe(hub, m, "do", "hub method")));
            entries.AddRange(
                client.GetMethods().Select(m => Describe(client, m, "event", "client method"))
            );
        }

        int reflected = ReflectedCount();
        string explanation = (entries.Count == reflected) switch
        {
            true => $"{mapped.Count} hubs mapped, every one found by reflection too.",
            false =>
                $"mapped entries {entries.Count}, reflected {reflected}: a hub type that is not mapped, or an unmapped method.",
        };
        return new(
            "hubs.json",
            "hubs",
            entries,
            "reflection: concrete Hub<T> types of the Api assembly + their public methods + client interface methods",
            reflected,
            explanation
        );
    }

    private static Type ClientOf(Type hub)
    {
        Type? type = hub;
        while (type is not null)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Hub<>))
                return type.GetGenericArguments()[0];
            type = type.BaseType;
        }

        throw new InvalidOperationException($"{hub.Name} is not a Hub<T>.");
    }

    private static IEnumerable<MethodInfo> HubMethods(Type hub) =>
        hub.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && m.GetBaseDefinition().DeclaringType == m.DeclaringType)
            .OrderBy(m => m.Name, StringComparer.Ordinal);

    private static object Describe(Type owner, MethodInfo method, string kind, string role) =>
        new
        {
            Name = $"{owner.Name}.{method.Name}",
            Kind = kind,
            Role = role,
            Source = owner.FullName,
            Parameters = method
                .GetParameters()
                .Select(p => $"{p.Name}:{CapabilityDump.TypeName(p.ParameterType)}")
                .ToList(),
            Returns = CapabilityDump.TypeName(method.ReturnType),
            Authorize = method
                .GetCustomAttributes<AuthorizeAttribute>()
                .Select(a => a.Policy ?? a.Roles ?? "authenticated")
                .ToList(),
        };

    private static int ReflectedCount()
    {
        List<Type> hubs =
        [
            .. typeof(BaseController)
                .Assembly.GetTypes()
                .Where(t =>
                    t is { IsAbstract: false, IsClass: true } && typeof(Hub).IsAssignableFrom(t)
                ),
        ];
        return hubs.Count
            + hubs.Sum(h => HubMethods(h).Count())
            + hubs.Sum(h => ClientOf(h).GetMethods().Length);
    }
}
