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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Api.Controllers;

/// <summary>
/// Shows this server's own signed descriptor, so another server can add it by address. Everyone may read it:
/// it holds public data only. A server without a federation key answers 404.
/// </summary>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
public class WellKnownFederationController(IFederationDescriptorPublisher publisher)
    : ControllerBase
{
    /// <summary>The descriptor is signed at the moment of the call and is good for 10 minutes, so no cache keeps it.</summary>
    [HttpGet(FederationHandshakeRoutes.Descriptor)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Descriptor()
    {
        Result<PublishedFederationDescriptor> published = publisher.Publish();
        return published.IsSuccess switch
        {
            true => Ok(published.Value),
            false => NotFound(new FederationRefusal("NOT_FOUND")),
        };
    }
}
