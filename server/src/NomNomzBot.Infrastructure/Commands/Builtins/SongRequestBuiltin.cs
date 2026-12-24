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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// !sr &lt;query&gt; — requests a song to be added to the queue. Delegates to IMusicService for search and
/// queue management. Every reply — success, usage and each refusal — is its own slot the streamer can
/// re-word; refusals are phrased from the service's typed error code plus its structured data, never from
/// the service's own sentence.
/// </summary>
public sealed class SongRequestBuiltin : IBuiltinCommand
{
    private readonly IMusicService _music;
    private readonly IBuiltinResponseComposer _composer;
    private readonly IEventBus _events;

    public SongRequestBuiltin(
        IMusicService music,
        IBuiltinResponseComposer composer,
        IEventBus events
    )
    {
        _music = music;
        _composer = composer;
        _events = events;
    }

    public string BuiltinKey => BuiltinResponseSlots.SongRequest.Key;
    public string? FeatureArea => BuiltinFeatureAreas.SongRequests;
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments =>
        [CommandArgument.Text("song", required: true)];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        // A trailing play range ("1:20-3:05") is not part of the link or the search phrase. Playing only that
        // part needs queue storage the track does not carry yet, so the range is stripped and not applied.
        string query = SongRequestRange.Split(context.Args.Trim()).Query;
        if (string.IsNullOrWhiteSpace(query))
            return Result.Success(
                await ComposeAsync(
                    context,
                    BuiltinResponseSlots.SongRequest.Usage,
                    "Usage: !sr <song name or URL>",
                    null,
                    ct
                )
            );

        // One resolve: a pasted track link lands on its exact track, a search phrase falls through to the
        // provider's search — then straight into the fair queue (music-sr.md §3.9).
        Result<MusicTrack> requested = await _music.RequestTrackAsync(
            context.BroadcasterId.ToString(),
            query,
            context.TriggeringUserDisplayName,
            context.RoleLevel,
            ct,
            // The requester's platform id, so this request lands in THEIR history. The display name above is
            // only the fair-queue owner key and cannot own a history that outlives a rename.
            context.TriggeringUserId,
            context.TriggeringPlatform ?? AuthEnums.Platform.Twitch
        );

        if (requested.IsFailure)
        {
            if (requested.ErrorCode == SongRequestSourceAccess.RefusalCode)
                context.AsRefused();
            MusicTrack? refused = (requested.ErrorData as MusicRequestRefusal)?.Found;
            context.SongRequest = new(
                Queued: false,
                requested.ErrorCode,
                refused?.Name,
                refused?.Artist,
                refused?.Provider,
                Position: null,
                refused switch
                {
                    null => null,
                    _ => TrackWebLink(refused),
                },
                refused?.ImageUrl
            );
            return Result.Success(
                await new SongRequestRefusalReplies(_composer).RefusalReplyAsync(
                    new(
                        context.BroadcasterId,
                        context.Personality,
                        context.TriggeringUserDisplayName,
                        context.RoleLevel,
                        IsReward: false
                    ),
                    query,
                    requested,
                    ct
                )
            );
        }

        MusicTrack track = requested.Value;

        // A real, clickable web link (not the provider's internal URI scheme) so chat's own link-preview
        // resolution — the same OG-preview pipeline any pasted link already gets — turns this confirmation
        // into a real preview card (art, title, artist) instead of plain text.
        string trackLink = TrackWebLink(track);

        // Replace the caller's own "!sr <url-or-query>" line in the overlay with the track's card. A QUERY
        // carries no link at all, so the link-preview step can never help it — but the provider just told us
        // the name, artist and artwork, which is better data than scraping OpenGraph would have produced
        // anyway. Fire-and-forget by design: an overlay that misses this still shows the original line, and a
        // failure here must never fail the song request itself.
        if (!string.IsNullOrEmpty(context.MessageId))
        {
            await _events.PublishAsync(
                new ChatMessageEnrichedEvent
                {
                    BroadcasterId = context.BroadcasterId,
                    MessageId = context.MessageId,
                    LinkUrl = trackLink,
                    Title = track.Name,
                    Description = track.Artist,
                    ImageUrl = track.ImageUrl,
                    Provider = track.Provider,
                    UserDisplayName = context.TriggeringUserDisplayName,
                    UserLogin = context.TriggeringUserLogin,
                },
                ct
            );
        }

        Dictionary<string, string> variables = new()
        {
            ["user"] = context.TriggeringUserChatName,
            ["track.name"] = track.Name,
            ["track.artist"] = track.Artist,
            ["track.link"] = trackLink,
        };

        // The place and wait come from the real queue as it stands right now. When the request cannot be
        // found in it (a provider that queues outside our list), the plain "Added" reply is the honest one.
        MusicQueue queue = await _music.GetQueueAsync(context.BroadcasterId.ToString(), ct);
        int place = PlaceOf(queue, track, context);
        context.SongRequest = new(
            Queued: true,
            RefusalCode: null,
            track.Name,
            track.Artist,
            track.Provider,
            place switch
            {
                < 0 => null,
                _ => QueueNumbering.NumberOf(place),
            },
            trackLink,
            track.ImageUrl
        );
        if (place < 0)
            return Result.Success(
                await ComposeAsync(
                    context,
                    BuiltinResponseSlots.SongRequest.Added,
                    "Added {track.name} by {track.artist} to the queue. {track.link}",
                    variables,
                    ct
                )
            );

        variables["position"] = QueueNumbering.NumberOf(place).ToString();
        variables["wait"] = QueueWait.Format(QueueWait.Before(queue, place));
        return Result.Success(
            await ComposeAsync(
                context,
                BuiltinResponseSlots.SongRequest.AddedWithPlace,
                "Added {track.name} by {track.artist}. Queue position {position}, plays in about {wait}. {track.link}",
                variables,
                ct
            )
        );
    }

    // The zero-based place of the entry this caller just queued: their LAST entry for this track (a track
    // may sit in the queue twice from one person only after a duplicate was allowed). -1 when it is not there.
    private static int PlaceOf(MusicQueue queue, MusicTrack track, BuiltinCommandContext context)
    {
        for (int i = queue.Queue.Count - 1; i >= 0; i--)
        {
            MusicQueueItem item = queue.Queue[i];
            bool sameTrack = (item.TrackUri.Length > 0) switch
            {
                true => string.Equals(item.TrackUri, track.Uri, StringComparison.Ordinal),
                false => string.Equals(
                    item.TrackName,
                    track.Name,
                    StringComparison.OrdinalIgnoreCase
                ),
            };
            bool sameRequester =
                string.Equals(
                    item.RequestedBy,
                    context.TriggeringUserDisplayName,
                    StringComparison.OrdinalIgnoreCase
                )
                || string.Equals(
                    item.RequestedBy,
                    context.TriggeringUserLogin,
                    StringComparison.OrdinalIgnoreCase
                );
            if (sameTrack && sameRequester)
                return i;
        }
        return -1;
    }

    private Task<string> ComposeAsync(
        BuiltinCommandContext context,
        string slot,
        string neutralFallback,
        IReadOnlyDictionary<string, string>? variables,
        CancellationToken ct
    ) =>
        _composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinKey,
                Slot = slot,
                NeutralFallback = neutralFallback,
                Variables = variables,
            },
            ct
        );

    /// <summary>
    /// A provider-agnostic, directly-clickable web URL for the track — YouTube's <see cref="MusicTrack.Uri"/>
    /// is already a real <c>https://</c> watch URL, but Spotify's is the internal <c>spotify:track:&lt;id&gt;</c>
    /// URI scheme, which chat clients and this bot's own OG-preview resolver can't fetch metadata for. Falls
    /// back to the raw URI for any other/future provider that already hands back a real link.
    /// </summary>
    private static string TrackWebLink(MusicTrack track) => TrackLinks.ToWebLink(track.Uri);
}
