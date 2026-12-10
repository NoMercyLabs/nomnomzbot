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

using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Raids;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Stream;

/// <summary>
/// The channel's raid history with other channels (<c>IRaidHistoryReader</c>): how many raids went out to or
/// came in from a channel, and who and when the latest ones were. An unknown login has had 0 raids.
/// </summary>
internal sealed class ChannelRaidHelpers()
    : StreamHelperGroup(
        "channel",
        Raids(
            "channel.raids.outCount",
            "3",
            async (history, call) => await CountAsync(history.Outgoing, call),
            args: 1
        ),
        Raids(
            "channel.raids.inCount",
            "5",
            async (history, call) => await CountAsync(history.Incoming, call),
            args: 1
        ),
        Raids(
            "channel.raids.lastOut",
            "OtherStreamer",
            async (history, call) =>
                Latest(history.Outgoing) switch
                {
                    { } id => (await call.Data.UserByIdAsync(id, call.Ct))?.DisplayName,
                    _ => null,
                }
        ),
        Raids(
            "channel.raids.lastIn.at",
            "2026-10-24",
            (history, _) =>
                Task.FromResult(
                    Latest(history.Incoming) switch
                    {
                        { } id => StreamText.Date(history.Incoming[id].LastAt),
                        _ => null,
                    }
                )
        )
    )
{
    private static StreamHelperRow Raids(
        string key,
        string sample,
        Func<RaidHistory, StreamHelperCall, Task<string?>> render,
        int args = 0
    ) =>
        StreamHelperRow.ReadAsync(
            key,
            sample,
            StreamSources.Raids,
            call => call.Data.RaidHistoryAsync(call.Ct),
            render,
            args
        );

    private static async Task<string?> CountAsync(
        IReadOnlyDictionary<string, RaidStats> side,
        StreamHelperCall call
    )
    {
        string login = ParsedArgument.Word(call.Args[0]).TrimStart('@');
        if (login.Length == 0)
            return null;

        TwitchUser? user = await call.Data.UserByLoginAsync(login, call.Ct);
        return StreamText.Plain(
            user is not null && side.TryGetValue(user.Id, out RaidStats? stats) ? stats.Count : 0
        );
    }

    /// <summary>The user id of the most recent raid on one side of the history.</summary>
    private static string? Latest(IReadOnlyDictionary<string, RaidStats> side) =>
        side.Count == 0 ? null : side.MaxBy(pair => pair.Value.LastAt).Key;
}
