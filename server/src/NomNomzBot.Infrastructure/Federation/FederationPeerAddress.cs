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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Egress;

namespace NomNomzBot.Infrastructure.Federation;

/// <summary>
/// Which address another server may have: <c>https</c>, a public-looking host name, no sign-in data. The dial
/// checks the resolved address again (<see cref="FederationWire.PeerHttpClientName"/>).
/// </summary>
internal static class FederationPeerAddress
{
    /// <summary>The base address with a closing slash, so a route can be added to it.</summary>
    public static Result<Uri> Parse(string? address)
    {
        if (
            !Uri.TryCreate(address?.Trim(), UriKind.Absolute, out Uri? parsed)
            || parsed.Scheme != Uri.UriSchemeHttps
        )
            return Refuse("The address must be a full https address.");
        if (parsed.UserInfo.Length > 0 || parsed.Query.Length > 0 || parsed.Fragment.Length > 0)
            return Refuse("The address may not hold a sign-in, a query or a fragment.");
        if (!EgressHostValidator.TryNormalize(parsed.IdnHost, out string _, out string error))
            return Refuse(error);
        return Result.Success(new Uri(parsed.AbsoluteUri.TrimEnd('/') + "/"));
    }

    private static Result<Uri> Refuse(string reason) =>
        Result.Failure<Uri>(reason, "VALIDATION_FAILED");
}
