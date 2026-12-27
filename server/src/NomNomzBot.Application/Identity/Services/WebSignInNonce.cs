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
/// Marks the state nonce of a web sign-in, so a callback whose stored state is gone still knows to answer with
/// a page. The mark only picks the form of the answer; it proves nothing.
/// </summary>
public static class WebSignInNonce
{
    private const string Prefix = "web.";

    public static string Mark(string nonce, string? client) =>
        string.Equals(client, "web", StringComparison.OrdinalIgnoreCase) switch
        {
            true => Prefix + nonce,
            false => nonce,
        };

    public static bool IsMarked(string? nonce) =>
        nonce is not null && nonce.StartsWith(Prefix, StringComparison.Ordinal);
}
