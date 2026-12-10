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

namespace NomNomzBot.Domain.Platform;

/// <summary>
/// Resolves the real, MAPPED tenant column of an <see cref="ITenantScoped"/> entity.
/// <para>
/// Most entities implement <see cref="ITenantScoped.BroadcasterId"/> as a public auto-property, but a few
/// implement it EXPLICITLY over a differently-named public key (<c>ChannelModerator</c> → <c>ChannelId</c>).
/// An expression built against the interface member is not a mapped property, so EF cannot translate it —
/// every tenant predicate must bind to the concrete public property instead. Both the global query filter and
/// the delete-preview counters resolve it here, so the two can never disagree about which column is the
/// tenant.
/// </para>
/// <para>
/// The lookup is STRUCTURAL, not interface-gated: a handful of entities carry a real <c>BroadcasterId</c>
/// column without declaring <see cref="ITenantScoped"/> (auth sessions, crypto keys, the event journal).
/// They still belong to exactly one channel and still die with it, so the delete preview must be able to
/// count them. Callers that need the interface's guarantee (the global query filter does) check it
/// themselves.
/// </para>
/// </summary>
public static class TenantKey
{
    /// <summary>
    /// The entity's mapped tenant <see cref="Guid"/> property, or <c>null</c> when the type has no mappable
    /// tenant column (the caller then omits the tenant predicate rather than guessing one).
    /// </summary>
    public static PropertyInfo? ResolveProperty(Type entityType)
    {
        PropertyInfo? property =
            entityType.GetProperty(nameof(ITenantScoped.BroadcasterId))
            ?? entityType.GetProperty("OwnerBroadcasterId")
            ?? entityType.GetProperty("MemberBroadcasterId")
            ?? entityType.GetProperty("ChannelId");

        if (property is null)
            return null;

        // Guid? is a real tenant column too: rows that MAY be platform-global (auth sessions, integration
        // connections, the event journal) still belong to exactly one channel whenever the value is set.
        return (
            property.PropertyType == typeof(Guid) || property.PropertyType == typeof(Guid?)
        ) switch
        {
            true => property,
            false => null,
        };
    }
}
