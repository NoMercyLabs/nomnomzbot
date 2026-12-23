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

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// Gives a background check the same caller the connection's own hub calls have, so the access rules that read
/// the request (act-as, view-as) answer the same. It lasts until the calling async method returns.
/// </summary>
public static class ConnectionScope
{
    public static void ActAs(IServiceProvider services, SignedInConnection connection)
    {
        DefaultHttpContext request = new()
        {
            RequestServices = services,
            User = connection.Principal,
        };
        foreach ((string name, string value) in connection.Headers)
            request.Request.Headers[name] = value;

        services.GetRequiredService<IHttpContextAccessor>().HttpContext = request;
    }
}
