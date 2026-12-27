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

using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Stream;

/// <summary>
/// The running stream, read from the channel's live in-memory state: uptime, start time, status, title,
/// category and viewer count. Uptime, start time, id and viewers exist only while the channel is live.
/// </summary>
internal sealed class StreamLiveHelpers()
    : StreamHelperGroup(
        "stream",
        StreamHelperRow.Memory(
            "stream.uptime.long",
            "2 hours, 15 minutes",
            (_, call) => call.Uptime is { } up ? StreamText.Words(up, call.Culture) : null
        ),
        StreamHelperRow.Memory(
            "stream.uptime.clock",
            "2:15:00",
            (_, call) => call.Uptime is { } up ? StreamText.Clock(up) : null
        ),
        StreamHelperRow.Memory(
            "stream.uptime.minutes",
            "135",
            (_, call) => call.Uptime is { } up ? StreamText.Plain((long)up.TotalMinutes) : null
        ),
        StreamHelperRow.Memory(
            "stream.uptime.hours",
            "2.25",
            (_, call) => call.Uptime is { } up ? StreamText.Hours(up) : null
        ),
        StreamHelperRow.Memory(
            "stream.uptime.since",
            "live since 13:15",
            (channel, call) =>
                StartedAt(channel, call) switch
                {
                    { } start => "live since " + StreamText.LocalTime(start, channel.Timezone),
                    _ => null,
                }
        ),
        StreamHelperRow.Memory(
            "stream.startedAt.local",
            "13:15",
            (channel, call) =>
                StartedAt(channel, call) switch
                {
                    { } start => StreamText.LocalTime(start, channel.Timezone),
                    _ => null,
                }
        ),
        StreamHelperRow.Memory(
            "stream.startedAt.relative",
            "2 hours ago",
            (channel, call) =>
                StartedAt(channel, call) switch
                {
                    { } start => StreamText.Ago(start, call.Scope.Now, call.Culture),
                    _ => null,
                }
        ),
        StreamHelperRow.Memory(
            "stream.status",
            "live",
            (channel, _) => channel.IsLive ? "live" : "offline"
        ),
        StreamHelperRow.Memory(
            "stream.id",
            "01K7Z3V9Q2M4X8R6T1B5N0C7DE",
            (channel, _) =>
                (channel.IsLive && !string.IsNullOrEmpty(channel.CurrentStreamId)) switch
                {
                    true => channel.CurrentStreamId,
                    false => null,
                }
        ),
        StreamHelperRow.Memory(
            "stream.title.short",
            "Building…",
            (channel, call) =>
                !string.IsNullOrWhiteSpace(channel.CurrentTitle)
                && StreamText.TryPositive(call.Args[0], TitleMax, out int max)
                    ? StreamText.Cut(channel.CurrentTitle, max)
                    : null,
            args: 1
        ),
        StreamHelperRow.Memory(
            "stream.game.short",
            "Software and Game Development",
            (channel, _) =>
                !string.IsNullOrWhiteSpace(channel.CurrentGame) switch
                {
                    true => StreamText.Cut(channel.CurrentGame, GameMax),
                    false => null,
                }
        ),
        StreamHelperRow.Memory(
            "stream.game.link",
            "https://twitch.tv/directory/category/software-and-game-development",
            (channel, _) =>
                StreamText.Slug(channel.CurrentGame ?? string.Empty) switch
                {
                    { Length: > 0 } slug => "https://twitch.tv/directory/category/" + slug,
                    _ => null,
                }
        ),
        StreamHelperRow.Memory(
            "stream.viewers.compact",
            "42",
            (channel, _) => channel.IsLive ? StreamText.Compact(channel.ViewerCount) : null
        )
    )
{
    private const int TitleMax = 140;
    private const int GameMax = 40;

    private static DateTimeOffset? StartedAt(ChannelContext channel, StreamHelperCall call) =>
        call.Uptime is null ? null : channel.WentLiveAt;
}
