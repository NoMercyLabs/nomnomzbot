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

using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// A moderator changed a chatter's suspicious-user flag on Twitch (<c>channel.suspicious_user.update</c>):
/// store the new flag so chat, the viewer card and the trust ladder see it, and push it to the dashboard. A
/// lifted restriction also ends the silence the raid defence put on that chatter.
/// </summary>
public sealed class SuspiciousUserUpdatedHandler(
    ILowTrustStatusService statuses,
    IRaidDefenceService raidDefence
) : IEventHandler<SuspiciousUserUpdatedEvent>
{
    public async Task HandleAsync(SuspiciousUserUpdatedEvent @event, CancellationToken ct = default)
    {
        await statuses.ApplyAsync(
            @event.BroadcasterId,
            @event.UserId,
            @event.LowTrustStatus,
            banEvasionEvaluation: null,
            ct
        );
        await raidDefence.ReleaseLiftedAsync(
            @event.BroadcasterId,
            @event.UserId,
            @event.LowTrustStatus,
            @event.ModeratorId,
            ct
        );
    }
}

/// <summary>
/// A flagged chatter spoke (<c>channel.suspicious_user.message</c>). The message carries the current flag, so it
/// is stored too. A restricted chatter's line never arrives as a chat message, so it runs through the same spam
/// defence as chat (<see cref="SpamDefenseRunner"/>). When that banned or timed out the account, the queue skips
/// the line: a moderator has nothing left to review. Otherwise the message goes to the moderation queue for a
/// human. A delete may be a no-op here: Twitch already hides a restricted chatter's messages from chat.
/// </summary>
public sealed class SuspiciousUserMessageHandler(
    ILowTrustStatusService statuses,
    IModerationQueueService queue,
    SpamDefenseRunner spamDefense
)
    : IEventHandler<SuspiciousUserMessageEvent>,
        // Same reason as SpamDefenseHandler: a channel that never onboarded is still watched for spam.
        IOnboardingExemptHandler
{
    public async Task HandleAsync(SuspiciousUserMessageEvent @event, CancellationToken ct = default)
    {
        string status = LowTrustStatuses.Normalize(@event.LowTrustStatus);
        await statuses.ApplyAsync(
            @event.BroadcasterId,
            @event.UserId,
            status,
            @event.BanEvasionEvaluation,
            ct
        );

        if (status == LowTrustStatuses.None)
            return;

        // The flagged chatter is never staff, and the event carries no badges, so no standing is claimed.
        SpamEnforcementOutcome? enforcement = await spamDefense.RunAsync(
            new SpamSubject(
                @event.BroadcasterId,
                AuthEnums.Platform.Twitch,
                @event.MessageId,
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.Text,
                IsBroadcaster: false,
                IsModerator: false,
                IsVip: false,
                IsSubscriber: false
            ),
            ct
        );
        if (enforcement is { TimedOutAccount: true })
            return;

        await queue.EnqueueHeldMessageAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.UserId,
            @event.UserDisplayName,
            @event.Text,
            status,
            ct,
            ModerationQueueSource.SuspiciousUser
        );
    }
}
