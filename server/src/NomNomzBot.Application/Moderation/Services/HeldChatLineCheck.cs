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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>The one hold question every chat line handler asks before it stores, shows or runs the line.</summary>
public static class HeldChatLineCheck
{
    /// <summary>True when a moderation row still holds this Twitch chat line. Other platforms have no hold rows.</summary>
    public static async Task<bool> IsLineHeldAsync(
        this IHeldTextService heldText,
        ChatMessageReceivedEvent line,
        CancellationToken ct
    ) =>
        line.Provider == AuthEnums.Platform.Twitch
        && !string.IsNullOrWhiteSpace(line.Message)
        && await heldText.IsChatLineHeldAsync(
            line.BroadcasterId,
            line.UserId,
            line.Message,
            line.OccurredAt,
            ct
        );
}
