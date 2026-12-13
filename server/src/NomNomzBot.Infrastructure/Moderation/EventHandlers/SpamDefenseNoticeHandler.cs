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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Runs the chatter's own text on a chat notice (a resub message, for example) through the spam defence, before
/// the native feed stores or shows it. Announcements are skipped: only a moderator or the broadcaster can post
/// one, and staff are never judged.
/// </summary>
public sealed class SpamDefenseNoticeHandler(SpamDefenseRunner runner)
    : IEventHandler<ChatNotificationEvent>,
        IOrderedEventHandler,
        IOnboardingExemptHandler
{
    private const string AnnouncementNotice = "announcement";

    /// <summary>Runs before the feed handlers, which have order 0.</summary>
    public int Order => -100;

    public async Task HandleAsync(ChatNotificationEvent @event, CancellationToken ct = default)
    {
        if (
            @event.IsAnonymous
            || string.IsNullOrWhiteSpace(@event.ChatterUserId)
            || string.Equals(
                @event.NoticeType,
                AnnouncementNotice,
                StringComparison.OrdinalIgnoreCase
            )
        )
            return;

        await runner.RunAsync(
            new SpamSubject(
                @event.BroadcasterId,
                AuthEnums.Platform.Twitch,
                @event.MessageId,
                @event.ChatterUserId,
                @event.ChatterLogin,
                @event.ChatterDisplayName,
                @event.MessageText,
                IsBroadcaster: false,
                IsModerator: false,
                IsVip: false,
                IsSubscriber: false
            ),
            ct
        );
    }
}
