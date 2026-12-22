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

using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Puts the spam-defence stack on the live chat path.
///
/// <para>Without this the whole engine is unreached code — the exact shape of a defect found earlier in
/// this campaign, where a dashboard control set a heat threshold that nothing read. A layer nobody
/// calls protects nobody.</para>
///
/// <para>The handler stays thin on purpose: it translates the wire event and hands off to
/// <see cref="SpamDefenseRunner"/>, which the suspicious-user message handler shares. Every decision lives
/// in <c>ISpamDefenseService</c>, so there is one place to look when asking why somebody was actioned.</para>
/// </summary>
public sealed class SpamDefenseHandler(SpamDefenseRunner runner)
    : IEventHandler<ChatMessageReceivedEvent>,
        // Exempt from the onboarding gate on purpose: a moderator watching a channel that never onboarded
        // still moderates it, and the enforcement executor carries the verdict out as that moderator.
        IOnboardingExemptHandler,
        IOrderedEventHandler
{
    /// <summary>Writes its hold row before every handler that reads the hold, which have order -50 or more.</summary>
    public int Order => -100;

    public async Task HandleAsync(ChatMessageReceivedEvent @event, CancellationToken ct) =>
        await runner.RunAsync(
            new SpamSubject(
                @event.BroadcasterId,
                @event.Provider,
                @event.MessageId,
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.Message,
                @event.IsBroadcaster,
                @event.IsModerator,
                @event.IsVip,
                @event.IsSubscriber
            ),
            ct
        );
}
