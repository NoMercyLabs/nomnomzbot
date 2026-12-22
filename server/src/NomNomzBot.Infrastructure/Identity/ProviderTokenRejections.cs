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

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Tells the token vault when a provider answers an API call with 401 or 403, for the singleton API clients
/// (Kick, YouTube) that only hold a bearer string and no connection id. The token provider that handed out the
/// bearer registers which connection it belongs to; the client reports the refusal with the request it sent.
/// The vault's <see cref="ProviderSignInRejection"/> rule decides whether the sign-in is dead.
/// </summary>
public interface IProviderTokenRejections
{
    /// <summary>Notes that <paramref name="accessToken"/> belongs to <paramref name="connectionId"/>.</summary>
    void Remember(string accessToken, Guid connectionId);

    /// <summary>Reports a 401 or 403 answer to the connection that owns the request's bearer. Never throws.</summary>
    Task ReportAsync(
        HttpRequestMessage request,
        HttpResponseMessage response,
        CancellationToken cancellationToken = default
    );
}

public sealed class ProviderTokenRejections(
    IServiceScopeFactory scopes,
    ILogger<ProviderTokenRejections> logger
) : IProviderTokenRejections
{
    private const int MaxRemembered = 2000;

    private readonly ConcurrentDictionary<string, Guid> _connectionByToken = new();

    public void Remember(string accessToken, Guid connectionId)
    {
        if (_connectionByToken.Count >= MaxRemembered)
            _connectionByToken.Clear();
        _connectionByToken[Fingerprint(accessToken)] = connectionId;
    }

    public async Task ReportAsync(
        HttpRequestMessage request,
        HttpResponseMessage response,
        CancellationToken cancellationToken = default
    )
    {
        if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
            return;
        if (request.Headers.Authorization?.Parameter is not { } accessToken)
            return;
        if (!_connectionByToken.TryGetValue(Fingerprint(accessToken), out Guid connectionId))
            return;

        try
        {
            string reason = await response.Content.ReadAsStringAsync(cancellationToken);
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            await scope
                .ServiceProvider.GetRequiredService<IIntegrationTokenVault>()
                .MarkProviderRejectedAsync(
                    connectionId,
                    (int)response.StatusCode,
                    reason,
                    cancellationToken
                );
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "Could not report a provider rejection for connection {ConnectionId}",
                connectionId
            );
        }
    }

    private static string Fingerprint(string accessToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessToken)));
}
