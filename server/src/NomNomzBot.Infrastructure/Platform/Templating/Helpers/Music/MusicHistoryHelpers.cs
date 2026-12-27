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

using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Stream;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Music;

/// <summary>
/// The accepted requests of the channel: the latest ones, this stream's counts and tops, and the viewer's own.
/// "This stream" means since the stream went live; offline, those tokens print as written.
/// </summary>
internal sealed class MusicHistoryHelpers()
    : MusicHelperGroup(
        MusicRow.History(
            "music.history.last",
            "Song Z by Artist Z",
            (history, _) =>
                history.Count > 0 ? MusicText.Track(history[0].TrackName, history[0].Artist) : null
        ),
        MusicRow.History(
            "music.history.list",
            "Song Z, Song Y, Song X",
            (history, call) =>
                history.Count > 0
                && MusicText.TryCount(call.Args[0], MusicText.MaxListLength, out int n)
                    ? string.Join(", ", history.Take(n).Select(item => item.TrackName))
                    : null,
            args: 1
        ),
        MusicRow.History(
            "music.history.count.stream",
            "21",
            (history, call) =>
                SinceLive(history, call) is { } stream ? StreamText.Plain(stream.Count) : null
        ),
        MusicRow.Custom(
            "music.history.topRequester.stream",
            "ViewerTwo (4)",
            MusicSources.History,
            TopShownRequesterAsync
        ),
        MusicRow.History(
            "music.history.topArtist.stream",
            "Artist A",
            (history, call) =>
                SinceLive(history, call) switch
                {
                    { } stream => TopOf(stream, item => item.Artist, withCount: false),
                    null => null,
                }
        ),
        MusicRow
            .Custom(
                "music.user.requests.total",
                "9",
                MusicSources.Profile,
                async call =>
                    await call.Data.TotalRequestsAsync() switch
                    {
                        { } total => StreamText.Plain(total),
                        _ => null,
                    }
            )
            .ForViewer(TemplateHelperScope.Viewer),
        MusicRow
            .History(
                "music.user.requests.stream",
                "2",
                (history, call) =>
                    SinceLive(history, call) switch
                    {
                        { } stream => StreamText.Plain(stream.Count(item => IsUser(item, call))),
                        _ => null,
                    }
            )
            .ForViewer(TemplateHelperScope.Viewer),
        MusicRow
            .History(
                "music.user.lastRequest",
                "Song C",
                (history, call) => history.FirstOrDefault(item => IsUser(item, call))?.TrackName
            )
            .ForViewer(TemplateHelperScope.Viewer)
    )
{
    private static bool IsUser(SongHistoryItemDto item, MusicCall call) =>
        MusicText.SameName(item.RequesterName, call.Data.User);

    /// <summary>The requests made since the stream went live; null when the channel is not live.</summary>
    private static List<SongHistoryItemDto>? SinceLive(
        IReadOnlyList<SongHistoryItemDto> history,
        MusicCall call
    ) =>
        call.Scope.StreamChannel is { IsLive: true, WentLiveAt: { } since }
            ?
            [
                .. history.Where(item =>
                    new DateTimeOffset(DateTime.SpecifyKind(item.RequestedAt, DateTimeKind.Utc))
                    >= since
                ),
            ]
            : null;

    /// <summary>This stream's most frequent requester among the people who may be named, with their count.</summary>
    private static async Task<string?> TopShownRequesterAsync(MusicCall call)
    {
        if (SinceLive(await call.Data.HistoryAsync(), call) is not { Count: > 0 } stream)
            return null;

        HiddenPeople hidden = await call.Data.HiddenAsync();
        return TopOf(
            stream.Where(item => !hidden.HasAccount(item.RequesterPlatform, item.RequesterId)),
            item => item.RequesterName,
            withCount: true
        );
    }

    /// <summary>
    /// The value that appears most among the requests (a tie goes to the more recent one), with its
    /// count when asked.
    /// </summary>
    private static string? TopOf(
        IEnumerable<SongHistoryItemDto> requests,
        Func<SongHistoryItemDto, string> by,
        bool withCount
    )
    {
        IGrouping<string, SongHistoryItemDto>? top = requests
            .Where(item => !string.IsNullOrWhiteSpace(by(item)))
            .GroupBy(by, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault();
        return (top, withCount) switch
        {
            (null, _) => null,
            (_, true) => $"{top.First().RequesterName} ({top.Count()})",
            _ => top.Key,
        };
    }
}
