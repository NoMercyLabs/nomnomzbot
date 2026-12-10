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
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Api.Tests.Hosting;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Every REST endpoint the API serves, read from the real endpoint data source (<see cref="ApiEndpointSurface"/>).
/// The second method counts the controller action methods by reflection, one per verb attribute.
/// </summary>
public static class RestSurfaceExtractor
{
    private static readonly Lazy<RawList> Built = new(Build);

    public static RawList Extract() => Built.Value;

    private static RawList Build()
    {
        List<object> entries =
        [
            .. ApiEndpointSurface
                .All.OrderBy(e => e.RoutePattern.RawText, StringComparer.Ordinal)
                .ThenBy(e => e.DisplayName, StringComparer.Ordinal)
                .Select(Describe),
        ];

        int reflected = CountControllerActions();
        string explanation = (entries.Count == reflected) switch
        {
            true => string.Empty,
            false =>
                $"The endpoint data source holds {entries.Count} routes and the controller reflection counts {reflected} "
                    + "verb attributes. API versioning can map one action under several versions, and an action "
                    + "with several route templates gives several endpoints; the reflection counts each verb "
                    + "attribute once and multiplies by the controller's class-level route attributes only.",
        };
        return new(
            "rest.json",
            "rest",
            entries,
            "reflection: public action methods of every ControllerBase type x HTTP verb attributes x class routes",
            reflected,
            explanation
        );
    }

    private static object Describe(RouteEndpoint endpoint)
    {
        ControllerActionDescriptor? action =
            endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
        string[] verbs =
        [
            .. endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [],
        ];
        string route = endpoint.RoutePattern.RawText ?? string.Empty;
        List<IAuthorizeData> authorize =
        [
            .. endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
        ];
        List<string> actionKeys =
        [
            .. authorize
                .Select(a => a.Policy)
                .Where(p => p is not null)
                .Select(p =>
                    ActionAuthorizationPolicy.TryGetActionKey(p!, out string key) ? key : null
                )
                .Where(k => k is not null)
                .Select(k => k!),
        ];
        string verb = verbs.Length == 0 ? "ANY" : string.Join("|", verbs);
        return new
        {
            Name = $"{verb} {route}",
            Kind = verbs.All(v => v is "GET" or "HEAD") && verbs.Length > 0 ? "get" : "do",
            KindBasis = "verb only: a POST that reads is still marked do",
            Verb = verb,
            Route = route,
            Source = (action is null) switch
            {
                true => endpoint.DisplayName,
                false => $"{action.ControllerTypeInfo.FullName}.{action.MethodInfo.Name}",
            },
            Request = (action is null) switch
            {
                true => null,
                false => action
                    .Parameters.Where(p => p.BindingInfo?.BindingSource == BindingSource.Body)
                    .Select(p => CapabilityDump.TypeName(p.ParameterType))
                    .FirstOrDefault(),
            },
            Parameters = action
                ?.Parameters.Where(p => p.BindingInfo?.BindingSource != BindingSource.Body)
                .Select(p =>
                    $"{p.Name}:{CapabilityDump.TypeName(p.ParameterType)}:{p.BindingInfo?.BindingSource?.Id ?? "inferred"}"
                )
                .ToList(),
            Responses = endpoint
                .Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
                .Select(m =>
                    $"{m.StatusCode}:{(m.Type is null ? "none" : CapabilityDump.TypeName(m.Type))}"
                )
                .ToList(),
            Anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null,
            Policies = authorize.Select(a => a.Policy).Where(p => p is not null).ToList(),
            ActionKeys = actionKeys,
            Roles = authorize.Select(a => a.Roles).Where(r => r is not null).ToList(),
            Destructive = endpoint.Metadata.GetMetadata<DestructiveActionAttribute>() is not null,
        };
    }

    private static int CountControllerActions()
    {
        int total = 0;
        IEnumerable<Type> controllers = typeof(BaseController)
            .Assembly.GetTypes()
            .Where(t =>
                t is { IsAbstract: false, IsPublic: true }
                && typeof(ControllerBase).IsAssignableFrom(t)
            )
            .Where(t => t.GetCustomAttribute<NonControllerAttribute>() is null);
        foreach (Type controller in controllers)
        {
            int classRoutes = Math.Max(
                1,
                controller.GetCustomAttributes<RouteAttribute>(inherit: true).Count()
            );
            foreach (
                MethodInfo method in controller.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            {
                if (method.GetCustomAttribute<NonActionAttribute>() is not null)
                    continue;
                int verbCount = method
                    .GetCustomAttributes()
                    .OfType<IActionHttpMethodProvider>()
                    .Sum(p => p.HttpMethods.Count());
                total += verbCount * classRoutes;
            }
        }

        return total;
    }
}
