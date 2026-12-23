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
using NomNomzBot.Domain.Automation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.AutomationApi.Stream;

/// <summary>
/// Ends this process's sessions the moment a key is revoked or replaced here. A change made in another process
/// does not reach this bus; the coordinator's own check finds that one.
/// </summary>
public sealed class AutomationSessionRevocationHandler(
    IAutomationSessionRegistry sessions,
    IAutomationTokenAuthenticator authenticator
) : IEventHandler<AutomationTokenRevokedEvent>, IEventHandler<AutomationTokenIssuedEvent>
{
    public Task HandleAsync(
        AutomationTokenRevokedEvent @event,
        CancellationToken cancellationToken = default
    ) => RecheckAsync(@event.TokenId, cancellationToken);

    // A rotate or refresh issues a new secret for the same token; the old secret's sessions must end.
    public Task HandleAsync(
        AutomationTokenIssuedEvent @event,
        CancellationToken cancellationToken = default
    ) => RecheckAsync(@event.TokenId, cancellationToken);

    private async Task RecheckAsync(Guid tokenId, CancellationToken ct)
    {
        foreach (AutomationSession session in sessions.HeldBy(tokenId))
            await authenticator.EndUnlessValidAsync(session, ct);
    }
}
