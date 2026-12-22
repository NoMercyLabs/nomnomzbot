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
using Microsoft.AspNetCore.Mvc.Routing;
using NomNomzBot.Api.Controllers.V1;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// A Discord server is consented to only through the OAuth install (the connector's own identity). The
/// controller offers no POST that approves a server on a caller-supplied Discord user id; only the DELETE
/// that withdraws consent remains.
/// </summary>
public sealed class DiscordServerConsentRouteTests
{
    [Fact]
    public void ServerConsentRoute_OnlyWithdrawsConsent_NeverApproves()
    {
        List<string> consentVerbs = typeof(DiscordController)
            .GetMethods()
            .SelectMany(method =>
                method
                    .GetCustomAttributes(inherit: false)
                    .OfType<HttpMethodAttribute>()
                    .Where(route => route.Template?.EndsWith("/server-consent") == true)
                    .Select(route => route.HttpMethods.Single())
            )
            .ToList();

        consentVerbs.Should().Equal("DELETE");
    }
}
