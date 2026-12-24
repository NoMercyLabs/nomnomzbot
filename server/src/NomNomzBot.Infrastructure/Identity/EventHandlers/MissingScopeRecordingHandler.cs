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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Twitch.Events;

namespace NomNomzBot.Infrastructure.Identity.EventHandlers;

/// <summary>
/// The reactive half of missing-scope handling (identity-auth §3.4a): every <see cref="TwitchHelixReauthRequiredEvent"/>
/// raised with <c>Reason = "missing_scope"</c> — from the proactive per-method pre-check OR a real Helix 403 — is
/// recorded as a channel scope gap, one row per <c>(channel, scope)</c>. The dashboard inbox is the only place that
/// asks for the permission; nothing is ever sent to chat. Failures are logged and never reach the read flow that
/// emitted the event.
/// </summary>
public sealed class MissingScopeRecordingHandler(
    IScopeNotificationService scopeNotifications,
    ILogger<MissingScopeRecordingHandler> logger
) : IEventHandler<TwitchHelixReauthRequiredEvent>
{
    public async Task HandleAsync(
        TwitchHelixReauthRequiredEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        // Only the missing-scope reason carries an actionable scope; unauthorized/token_revoked are a different
        // (re-login) concern owned by the connection-status path, not the per-scope grant surface.
        if (
            @event.Reason != "missing_scope"
            || string.IsNullOrWhiteSpace(@event.MissingScope)
            || @event.BroadcasterId == Guid.Empty
        )
            return;

        try
        {
            Result<bool> recorded = await scopeNotifications.RecordMissingScopeAsync(
                @event.BroadcasterId,
                @event.MissingScope,
                feature: null,
                cancellationToken
            );
            if (recorded.IsFailure)
                logger.LogWarning(
                    "Recording missing scope '{Scope}' for {BroadcasterId} failed: {Error}",
                    @event.MissingScope,
                    @event.BroadcasterId,
                    recorded.ErrorMessage
                );
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Failed to handle missing scope '{Scope}' for {BroadcasterId}",
                @event.MissingScope,
                @event.BroadcasterId
            );
        }
    }
}
