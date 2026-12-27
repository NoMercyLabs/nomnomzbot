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

using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.People;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Stream;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Broadcast;

/// <summary>The activity of the current stream: its message count, its top chatters and the channel's live counters.</summary>
internal sealed class ActivityStreamHelpers()
    : BroadcastHelperGroup<ActivityData>(
        ActivityRows.OverSource<StreamStatsChatDto>(
            "activity.messages.stream",
            "2,430",
            "streamStats",
            async call => (await call.Data.StatsAsync("chat", call.Ct))?.Chat,
            (chat, call) => PeopleText.Count(chat.Messages, call.Culture)
        ),
        ActivityRows.OverSource<StreamStatsNamedCountDto>(
            "activity.top.stream",
            "ViewerOne (140)",
            "streamStats",
            async call =>
                (await call.Data.StatsAsync("topChatters", call.Ct))?.TopChatters?.FirstOrDefault(),
            (top, call) => StreamText.Named(top, call.Culture)
        ),
        ActivityRows.OverSource<List<StreamStatsNamedCountDto>>(
            "activity.top.list",
            "ViewerOne 140, ViewerTwo 96, ViewerThree 40",
            "streamStats",
            async call => (await call.Data.StatsAsync("topChatters", call.Ct))?.TopChatters,
            (top, call) =>
                BroadcastText.TryCount(call.Args[0], MaxListed, out int count) switch
                {
                    true => string.Join(
                        ", ",
                        top.Take(count)
                            .Select(t => $"{t.Name} {StreamText.Grouped(t.Count, call.Culture)}")
                    ),
                    false => null,
                },
            args: 1
        ),
        ActivityRows.OverChannel(
            "activity.chatters.unique",
            "33",
            (channel, call) =>
                PeopleText.Count(
                    call.Data.PlatformChannels(channel).Sum(c => c.SessionChatters.Count),
                    call.Culture
                )
        ),
        ActivityRows.OverChannel(
            "activity.last.message.ago",
            "4s",
            (channel, call) => StreamText.Short(call.Now - channel.LastActivityAt)
        ),
        ActivityRows.OverChannel(
            "activity.commands.stream",
            "88",
            (channel, call) =>
                PeopleText.Count(
                    call.Data.PlatformChannels(channel).Sum(c => c.CommandsUsed),
                    call.Culture
                )
        )
    )
{
    private const int MaxListed = 25;
}
