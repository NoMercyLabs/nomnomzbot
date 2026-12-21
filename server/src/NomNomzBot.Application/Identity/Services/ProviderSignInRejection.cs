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

namespace NomNomzBot.Application.Identity.Services;

/// <summary>
/// Says whether a provider's 401 or 403 on an ordinary API call proves the saved sign-in is dead. A 401
/// always does. A 403 does only when the provider's own reason names a bad token or a missing scope: a
/// quota, a rate limit, a Premium-only call or a forbidden resource leaves the sign-in alone.
/// </summary>
public static class ProviderSignInRejection
{
    private static readonly string[] NotASignInProblem =
    [
        "quota",
        "ratelimit",
        "rate limit",
        "premium",
        "dailylimit",
    ];

    private static readonly string[] BadSignIn =
    [
        "invalid_token",
        "invalid token",
        "invalid access token",
        "invalid_grant",
        "autherror",
        "revoked",
        "expired",
        "insufficient",
        "scope",
        "unauthenticated",
    ];

    public static bool Rejects(int httpStatus, string? providerReason) =>
        httpStatus switch
        {
            401 => true,
            403 => NamesBadSignIn(providerReason),
            _ => false,
        };

    private static bool NamesBadSignIn(string? providerReason) =>
        providerReason is { Length: > 0 }
        && !ContainsAny(providerReason, NotASignInProblem)
        && ContainsAny(providerReason, BadSignIn);

    private static bool ContainsAny(string text, string[] markers) =>
        markers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase));
}
