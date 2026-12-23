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

using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.SignalR;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>One open hub connection of a signed-in person, with what a later access check needs.</summary>
public sealed class SignedInConnection(HubCallerContext context)
{
    public HubCallerContext Context { get; } = context;

    public ClaimsPrincipal Principal => Context.User ?? new ClaimsPrincipal();

    /// <summary>The connect request's headers; access rules read them (view-as).</summary>
    public IReadOnlyDictionary<string, string> Headers { get; } =
        context
            .Features.Get<IHttpContextFeature>()
            ?.HttpContext?.Request.Headers.ToDictionary(
                header => header.Key,
                header => header.Value.ToString(),
                StringComparer.OrdinalIgnoreCase
            )
        ?? new Dictionary<string, string>();

    /// <summary>The channels a dashboard connection watches, keyed by the dashed channel id.</summary>
    public ConcurrentDictionary<string, ChannelWatch> Channels { get; } = new();

    /// <summary>The access rows seen at the last admin check; null until the first one.</summary>
    public string? CheckedMarks { get; set; }
}
