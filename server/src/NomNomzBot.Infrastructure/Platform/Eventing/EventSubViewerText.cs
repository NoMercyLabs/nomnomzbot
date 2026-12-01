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

using System.Text.Json;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Reads the text a viewer typed out of the EventSub notifications that carry it and are not chat: an
/// automatic reward's message, a custom Power-up's input and the message of a Bits use. The dispatcher hands
/// the result to the spam gate before a translator publishes the event.
/// </summary>
internal static class EventSubViewerText
{
    public static ViewerTextEntry? TryRead(EventSubNotification notification)
    {
        JsonElement payload = notification.Event;
        string? text = notification.SubscriptionType switch
        {
            "channel.channel_points_automatic_reward_redemption.add" => payload
                .GetObject("message")
                ?.GetString("text"),
            "channel.custom_power_up_redemption.add" => payload.GetString("user_input"),
            "channel.bits.use" => payload.GetObject("message")?.GetString("text"),
            _ => null,
        };
        string? userId = payload.GetString("user_id");
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(userId))
            return null;

        return new ViewerTextEntry(
            notification.BroadcasterId,
            AuthEnums.Platform.Twitch,
            payload.GetString("id") ?? notification.MessageId,
            userId,
            payload.GetString("user_login") ?? userId,
            payload.GetString("user_name") ?? userId,
            text
        );
    }
}
