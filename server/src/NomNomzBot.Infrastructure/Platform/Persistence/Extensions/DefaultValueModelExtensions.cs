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
using Microsoft.EntityFrameworkCore.Metadata;

namespace NomNomzBot.Infrastructure.Platform.Persistence.Extensions;

public static class DefaultValueModelExtensions
{
    /// <summary>
    /// Keeps a zero that a person chose. EF leaves a number or enum out of an insert when it holds the CLR default,
    /// so the database default takes its place: a wait of 0 seconds was stored as 60. Where a new entity already
    /// starts with the database default, only that value may be left out.
    /// </summary>
    public static void KeepChosenZeros(this ModelBuilder modelBuilder)
    {
        foreach (IMutableEntityType entityType in modelBuilder.Model.GetEntityTypes())
        {
            List<IMutableProperty> candidates =
            [
                .. entityType
                    .GetDeclaredProperties()
                    .Where(property =>
                        property.ClrType.IsValueType
                        && property.PropertyInfo is not null
                        && property.GetDefaultValue() is { } stored
                        && Equals(property.Sentinel, Activator.CreateInstance(property.ClrType))
                        && !Equals(stored, property.Sentinel)
                    ),
            ];
            if (candidates.Count == 0 || entityType.ClrType.IsAbstract)
                continue;

            object fresh = Activator.CreateInstance(entityType.ClrType, nonPublic: true)!;
            foreach (IMutableProperty property in candidates)
            {
                object? starts = property.PropertyInfo!.GetValue(fresh);
                if (Equals(starts, property.GetDefaultValue()))
                    property.Sentinel = starts;
            }
        }
    }
}
