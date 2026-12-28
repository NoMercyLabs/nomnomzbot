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

using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace NomNomzBot.Infrastructure.Platform.Auth;

/// <summary>
/// The one place that checks an access JWT outside the bearer pipeline. <see cref="JsonWebTokenHandler"/> keeps
/// short claim names (<c>sub</c>, <c>role</c>) as they are unless told otherwise; the mapping to the
/// <see cref="ClaimTypes"/> names is on, the same as the JwtBearer scheme does by default.
/// </summary>
internal static class AccessTokenValidator
{
    private static readonly JsonWebTokenHandler Handler = new() { MapInboundClaims = true };

    /// <summary>The token's principal, or null when any check in <paramref name="parameters"/> refuses it.</summary>
    public static async Task<ClaimsPrincipal?> ValidateAsync(
        string token,
        TokenValidationParameters parameters
    )
    {
        TokenValidationResult result = await Handler.ValidateTokenAsync(token, parameters);
        return result.IsValid switch
        {
            true => new(result.ClaimsIdentity),
            false => null,
        };
    }
}
