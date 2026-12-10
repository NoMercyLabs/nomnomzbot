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

using Microsoft.Extensions.Options;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix;

/// <summary>
/// Injects the two headers every Helix call requires (twitch-helix.md §7): the <c>Client-Id</c> (the app's
/// Twitch client id) and the <c>Authorization: Bearer</c> token the transport resolved for this call and
/// stowed on <see cref="HttpRequestMessage.Options"/>. The Client-Id is the one the transport resolved the
/// DB-vaulted-first way (so a wizard-configured deployment sends the right id); it falls back to the
/// <c>Twitch:ClientId</c> config value only when no per-request id was stowed. The bearer is a Twitch access
/// token resolved from a tenant <see cref="Guid"/> upstream — never a Guid — so this handler attaches it
/// verbatim and never logs it.
/// </summary>
public sealed class TwitchAuthHeaderHandler(IOptions<TwitchOptions> options) : DelegatingHandler
{
    private readonly TwitchOptions _options = options.Value;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        string? clientId = request.Options.TryGetValue(
            HelixRequestOptions.ClientId,
            out string? resolved
        ) switch
        {
            true => resolved,
            false => _options.ClientId,
        };

        if (!string.IsNullOrEmpty(clientId))
        {
            request.Headers.Remove("Client-Id");
            request.Headers.Add("Client-Id", clientId);
        }

        if (request.Options.TryGetValue(HelixRequestOptions.AccessToken, out string? token))
        {
            request.Headers.Authorization = new("Bearer", token);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
