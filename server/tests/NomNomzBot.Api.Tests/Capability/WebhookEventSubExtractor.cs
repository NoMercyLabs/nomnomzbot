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
using Microsoft.AspNetCore.Routing;
using NomNomzBot.Api.Tests.Hosting;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Webhooks;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Inbound webhook adapters, outbound webhook events, EventSub subscription types and the provider webhook
/// routes. EventSub types come from the startup arrays of <see cref="BotLifecycleService"/> and from every
/// <see cref="IEventSubEventTranslator"/>; a type in one and not the other is named in the explanation.
/// </summary>
public static class WebhookEventSubExtractor
{
    private const BindingFlags Static =
        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;

    public static RawList Extract()
    {
        List<object> entries = [];

        List<WebhookAdapterKind> adapterKinds =
        [
            .. CapabilityContainer
                .RegisteredImplementationsOf(typeof(IInboundWebhookAdapter))
                .Select(t => CapabilityContainer.Create<IInboundWebhookAdapter>(t).Kind),
        ];
        entries.AddRange(
            adapterKinds.Select<WebhookAdapterKind, object>(k => new
            {
                Name = k.ToString(),
                Kind = "inbound-adapter",
                Source = "IInboundWebhookAdapter.Kind",
            })
        );
        entries.AddRange(
            OutboundWebhookEventCatalogue.Entries.Select<
                OutboundWebhookEventCatalogueEntry,
                object
            >(e => new
            {
                Name = e.EventType,
                Kind = "outbound-event",
                Category = e.CategoryKey,
                Source = "OutboundWebhookEventCatalogue.Entries",
            })
        );

        Dictionary<string, string> lifecycle = LifecycleTypes();
        List<string> translatorTypes =
        [
            .. CapabilityContainer
                .ConcreteTypesOf(typeof(IEventSubEventTranslator))
                .Select(t =>
                    CapabilityContainer.Create<IEventSubEventTranslator>(t).SubscriptionType
                )
                .Distinct(StringComparer.Ordinal),
        ];
        EventSubConditionBuilder conditions = new();
        List<string> allTypes =
        [
            .. lifecycle.Keys.Union(translatorTypes).Order(StringComparer.Ordinal),
        ];
        entries.AddRange(
            allTypes.Select<string, object>(type => new
            {
                Name = type,
                Kind = "eventsub-subscription",
                StartupArray = lifecycle.GetValueOrDefault(type, "none"),
                HasTranslator = translatorTypes.Contains(type),
                WireType = conditions.GetWireType(type),
                Version = conditions.GetVersion(type),
                BroadcasterToken = conditions.RequiresBroadcasterToken(type),
                ModeratorPlane = conditions.IsModeratorPlaneTopic(type),
            })
        );

        List<RouteEndpoint> routes =
        [
            .. ApiEndpointSurface.All.Where(e =>
                (e.RoutePattern.RawText ?? string.Empty).Contains(
                    "webhooks",
                    StringComparison.Ordinal
                )
            ),
        ];
        entries.AddRange(
            routes.Select<RouteEndpoint, object>(e => new
            {
                Name = e.RoutePattern.RawText,
                Kind = "webhook-route",
                Source = e.DisplayName,
                Verbs = e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods,
            })
        );

        List<string> registryNamed = SearchTypes("SubscriptionRegistry");
        List<string> translatorRegistry = SearchTypes("TranslatorRegistry");
        int secondCount =
            Enum.GetValues<WebhookAdapterKind>().Length
            + OutboundWebhookEventCatalogue.Entries.Count
            + translatorTypes.Count
            + routes.Count;
        List<string> noTranslator =
        [
            .. lifecycle.Keys.Except(translatorTypes).Order(StringComparer.Ordinal),
        ];
        List<string> noStartup =
        [
            .. translatorTypes.Except(lifecycle.Keys).Order(StringComparer.Ordinal),
        ];
        string explanation =
            $"adapters {adapterKinds.Count} of {Enum.GetValues<WebhookAdapterKind>().Length} enum kinds; "
            + $"outbound events {OutboundWebhookEventCatalogue.Entries.Count} (lifecycle deny list {OutboundWebhookEventCatalogue.LifecycleDenyList.Count}); "
            + $"EventSub types {allTypes.Count} (startup arrays {lifecycle.Count}, translators {translatorTypes.Count}); "
            + $"startup types without a translator: {Join(noTranslator)}; translators without a startup entry: {Join(noStartup)}. "
            + $"Search 'SubscriptionRegistry' in type names of 4 product assemblies: {Join(registryNamed)}; "
            + $"positive control 'TranslatorRegistry': {Join(translatorRegistry)}.";
        return new(
            "webhooks-eventsub.json",
            "webhooks-eventsub",
            entries,
            "enum kinds + catalogue entry count + distinct translator types + webhook routes",
            secondCount,
            explanation
        );
    }

    private static Dictionary<string, string> LifecycleTypes()
    {
        Dictionary<string, string> found = new(StringComparer.Ordinal);
        foreach (
            string name in new[]
            {
                "ChannelEventTypes",
                "PublicEventTypes",
                "ModeratedChannelEventTypes",
                "PlatformEventTypes",
            }
        )
        {
            FieldInfo field =
                typeof(BotLifecycleService).GetField(name, Static)
                ?? throw new InvalidOperationException(
                    $"BotLifecycleService.{name} was not found."
                );
            foreach (string type in (string[])field.GetValue(null)!)
                found.TryAdd(type, name);
        }

        return found;
    }

    private static List<string> SearchTypes(string fragment) =>
        [
            .. CapabilityContainer
                .ProductAssemblies.SelectMany(a => a.GetTypes())
                .Where(t => t.Name.Contains(fragment, StringComparison.Ordinal))
                .Select(t => t.FullName ?? t.Name)
                .Order(StringComparer.Ordinal),
        ];

    private static string Join(List<string> values) =>
        values.Count == 0 ? "none" : string.Join(", ", values);
}
