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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// Tells Kick to stop delivering webhooks for one connection, while its token can still be read. Without it
/// Kick keeps sending events of a streamer who disconnected. A failure is logged and never stops the caller.
/// </summary>
internal static class KickWebhookRemoval
{
    public static async Task RemoveAsync(
        IIntegrationTokenVault vault,
        IKickApiClient kick,
        ILogger logger,
        Guid connectionId,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await UnsubscribeAsync(vault, kick, logger, connectionId, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                ex,
                "Kick disconnect: could not remove webhook subscriptions for connection {ConnectionId}",
                connectionId
            );
        }
    }

    private static async Task UnsubscribeAsync(
        IIntegrationTokenVault vault,
        IKickApiClient kick,
        ILogger logger,
        Guid connectionId,
        CancellationToken cancellationToken
    )
    {
        Result<DecryptedTokenDto> token = await vault.GetAccessTokenAsync(
            connectionId,
            cancellationToken
        );
        if (token.IsFailure)
            return;

        Result<IReadOnlyList<KickEventSubscription>> subscriptions =
            await kick.ListEventSubscriptionsAsync(token.Value.Value, cancellationToken);
        if (subscriptions.IsFailure)
        {
            logger.LogWarning(
                "Kick disconnect: could not list webhook subscriptions for connection {ConnectionId}: {Error}",
                connectionId,
                subscriptions.ErrorMessage
            );
            return;
        }

        if (subscriptions.Value.Count == 0)
            return;

        Result unsubscribed = await kick.UnsubscribeAsync(
            token.Value.Value,
            [.. subscriptions.Value.Select(subscription => subscription.Id)],
            cancellationToken
        );
        if (unsubscribed.IsFailure)
            logger.LogWarning(
                "Kick disconnect: could not remove webhook subscriptions for connection {ConnectionId}: {Error}",
                connectionId,
                unsubscribed.ErrorMessage
            );
    }
}
