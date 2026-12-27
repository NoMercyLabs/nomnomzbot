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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity.Login;

/// <summary>
/// The permissions a streamer gives at the sign-in of a platform: the same set the connect on the integrations
/// page asks, so both make a channel that works. A platform where the bot has no channels has none.
/// </summary>
internal static class StreamerScopes
{
    public static IReadOnlyList<string> For(IOAuthProviderRegistry providers, string provider)
    {
        string? scopeSet = provider switch
        {
            AuthEnums.LoginProvider.Kick => "kick.chat",
            AuthEnums.LoginProvider.YouTube => "youtube.manage",
            _ => null,
        };
        if (scopeSet is null)
            return [];

        Result<OAuthProviderDescriptor> descriptor = providers.Resolve(provider, Guid.Empty);
        return descriptor.IsSuccess ? descriptor.Value.ScopeSets[scopeSet] : [];
    }

    /// <summary>
    /// The grant in a token answer, or null when it misses a streamer permission: a plain sign-in, or a person
    /// who left one out on the permission screen.
    /// </summary>
    public static StreamerGrant? GrantIn(
        LoginTokenResponse token,
        IReadOnlyList<string> streamerScopes,
        string clientId,
        DateTime now
    )
    {
        string[] granted = (token.Scope ?? string.Empty).Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries
        );
        if (streamerScopes.Count == 0 || streamerScopes.Except(granted).Any())
            return null;

        return new(
            new(
                token.AccessToken ?? string.Empty,
                token.RefreshToken,
                AppToken: null,
                AccessExpiresAt: now.AddSeconds(token.ExpiresIn)
            ),
            granted,
            clientId
        );
    }
}
