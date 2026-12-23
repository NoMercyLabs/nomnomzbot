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

using NomNomzBot.Application.AutomationApi.Services;

namespace NomNomzBot.Infrastructure.AutomationApi.Stream;

/// <summary>The one gate of a live stream: a session whose key is no longer valid is ended.</summary>
internal static class AutomationSessionCheck
{
    public static async Task<bool> EndUnlessValidAsync(
        this IAutomationTokenAuthenticator authenticator,
        AutomationSession session,
        CancellationToken ct
    )
    {
        if (await authenticator.IsStillValidAsync(session.Principal, ct))
            return true;

        await session.EndAsync(ct);
        return false;
    }
}
