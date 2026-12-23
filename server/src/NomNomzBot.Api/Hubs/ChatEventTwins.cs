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

using System.Globalization;
using NomNomzBot.Api.Hubs.Dtos;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// On Twitch a sub, a gift, a raid and a cheer are told twice: by a chat line and by a channel event. The chat
/// line wins. The dashboard keeps the same rule for the live feed (<c>realtime/eventTwins.ts</c>).
/// </summary>
internal static class ChatEventTwins
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(120);

    /// <summary>True when one of these chat lines already tells this event.</summary>
    public static bool IsTold(
        IEnumerable<DashboardChatMessageDto> chatLines,
        DashboardChatMessageDto eventLine
    ) =>
        eventLine.Event is not null
        && chatLines.Any(chatLine =>
            TwinType(chatLine) == eventLine.Event.Type
            && IsSamePerson(eventLine, chatLine)
            && (TimeOf(chatLine) - TimeOf(eventLine)).Duration() <= Window
        );

    /// <summary>The moment of a line. A stored time without a zone is UTC.</summary>
    public static DateTimeOffset TimeOf(DashboardChatMessageDto line) =>
        DateTimeOffset.Parse(
            line.Timestamp,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal
        );

    private static string? TwinType(DashboardChatMessageDto line) =>
        (line.Kind, line.NoticeType) switch
        {
            ("message", _) when line.BitsAmount > 0 => "cheer",
            ("notice", "sub") => "subscription",
            ("notice", "resub") => "resub",
            ("notice", "sub_gift" or "community_sub_gift") => "gift",
            ("notice", "raid") => "raid",
            _ => null,
        };

    // The event of an anonymous gifter or cheerer names nobody; its chat line stands on Twitch's own
    // stand-in accounts (ananonymousgifter, ananonymouscheerer).
    private static bool IsSamePerson(
        DashboardChatMessageDto eventLine,
        DashboardChatMessageDto chatLine
    ) =>
        eventLine.UserId == chatLine.UserId
        || eventLine.UserId.Length == 0
            && chatLine.Username.StartsWith("ananonymous", StringComparison.OrdinalIgnoreCase);
}
