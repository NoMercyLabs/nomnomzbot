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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// A moderator's manual timeout counts as one offense on the viewer's escalation ladder, so the next
/// automatic offense lands on the right rung. Record only: the moderator already punished the viewer, so
/// the ladder applies nothing here. A timeout the bot made itself (the ladder's own step, an AutoMod rule,
/// the heat threshold) was already counted by its own path and is skipped. The channel's ladder switch and
/// its "count violations" setting decide whether anything is recorded at all.
/// </summary>
public sealed class ManualTimeoutOffenseHandler(
    IServiceScopeFactory scopeFactory,
    IBotModerationMarks marks
) : IEventHandler<UserTimedOutEvent>
{
    public async Task HandleAsync(UserTimedOutEvent @event, CancellationToken ct = default)
    {
        // The ladder is keyed to Twitch accounts: a Kick or YouTube id would name somebody else there.
        if (@event.Provider != AuthEnums.Platform.Twitch)
            return;

        if (marks.WasIssuedByBot(@event.TargetUserId, BotModerationActions.Timeout))
            return;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope
            .ServiceProvider.GetRequiredService<IViolationEscalationService>()
            .RecordManualOffenseAsync(
                @event.BroadcasterId,
                @event.TargetUserId,
                @event.TargetLogin ?? @event.TargetUserId,
                @event.TargetDisplayName,
                ct
            );
    }
}
