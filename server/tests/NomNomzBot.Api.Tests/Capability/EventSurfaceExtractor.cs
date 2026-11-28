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
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.DevPlatform;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Every domain event with its fields. The list comes from the production <see cref="EventCatalog"/>; the
/// second method scans all four product assemblies for concrete <see cref="IDomainEvent"/> types, direct or not.
/// </summary>
public static class EventSurfaceExtractor
{
    public static RawList Extract()
    {
        EventCatalog catalog = new();
        List<object> entries =
        [
            .. catalog.Descriptors.Select<EventDescriptor, object>(d => new
            {
                Name = d.WireName,
                Kind = "event",
                Source = d.ClrType.FullName,
                Visibility = d.Visibility.ToString(),
                Fields = SdkReflection
                    .ExposedProperties(d.ClrType, SdkContext.Script)
                    .Select(p => new
                    {
                        Name = SdkReflection.JsonName(p),
                        Type = CapabilityDump.TypeName(p.PropertyType),
                        Nullable = SdkReflection.IsNullable(p),
                        Pii = p.GetCustomAttribute<PiiAttribute>() is not null,
                    })
                    .ToList(),
            }),
        ];

        List<Type> scanned = CapabilityContainer.ConcreteTypesOf(typeof(IDomainEvent));
        int indirect = scanned.Count(t => t.BaseType != typeof(DomainEventBase));
        int outsideDomain = scanned.Count(t => t.Assembly != typeof(IDomainEvent).Assembly);
        string explanation =
            $"catalog {catalog.Descriptors.Count}; scan of 4 assemblies {scanned.Count}; "
            + $"positive control: {indirect} types do not inherit DomainEventBase directly, {outsideDomain} sit outside the Domain assembly "
            + "(the catalog scans the Domain assembly only).";
        return new(
            "events.json",
            "events",
            entries,
            "reflection: concrete IDomainEvent types of the 4 product assemblies",
            scanned.Count,
            explanation
        );
    }
}
