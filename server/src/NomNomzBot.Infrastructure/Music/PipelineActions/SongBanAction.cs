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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Ban-song action (the legacy <c>!bansong</c>): blocks the CURRENTLY PLAYING track from future
/// song requests, then skips it. The block lands on the channel's blocklist, which the admission
/// path enforces on every request flow.
///
/// With a song it bans that one instead: a code or a queue number takes it out of the queue, with the refund
/// and the undo of the dashboard's ban; a link also reaches a song that is not in the queue.
///
/// Parameters:
///   song — optional code, queue number or link; blank is the playing track.
///   reason — optional human reason recorded with the block.
///
/// Usage example:
///   { "type": "song_ban", "reason": "not stream-safe" }
/// </summary>
public sealed class SongBanAction : ICommandAction
{
    private readonly IMusicService _music;
    private readonly IBlockedTrackService _blockedTracks;
    private readonly ISongRequestQueueEditor _editor;
    private readonly MusicChat _chat;
    private readonly ILogger<SongBanAction> _logger;

    public string ActionType => "song_ban";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_ban.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "song",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.song_ban.song.help")
            ),
            new(
                "reason",
                PipelineActionFieldKind.Text,
                Description: new("pipeline.song_ban.reason.help")
            ),
        ];

    public SongBanAction(
        IMusicService music,
        IBlockedTrackService blockedTracks,
        ISongRequestQueueEditor editor,
        MusicChat chat,
        ILogger<SongBanAction> logger
    )
    {
        _editor = editor;
        _music = music;
        _blockedTracks = blockedTracks;
        _chat = chat;
        _logger = logger;
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string broadcasterId = ctx.BroadcasterId.ToString();
        string song = action.GetText("song");
        if (song.Length > 0)
        {
            Result<BlockedTrackDto> named = await BanNamedAsync(
                ctx,
                song,
                action.GetString("reason")
            );
            if (named.IsFailure)
                return ActionResult.Failure(named.ErrorMessage!, named.ErrorCode);

            ctx.RepliedToChat |= await _chat.SendAsync(
                ctx,
                $"Blocked from requests: {named.Value.Title}"
            );
            return ActionResult.Success($"banned: {named.Value.TrackUri}");
        }

        NowPlaying? now = await _music.GetNowPlayingAsync(broadcasterId, ctx.CancellationToken);
        if (now?.TrackUri is null)
            return ActionResult.Failure("nothing is currently playing");

        Result<BlockedTrackDto> blocked = await _blockedTracks.BlockAsync(
            ctx.BroadcasterId,
            new(
                now.Provider,
                now.TrackUri,
                now.TrackName ?? now.TrackUri,
                action.GetString("reason"),
                BlockerKeyOf(ctx)
            ),
            ctx.CancellationToken
        );
        if (blocked.IsFailure)
            return ActionResult.Failure(blocked.ErrorMessage ?? "failed to block the track");

        // The banned track should stop playing too — skip is best-effort on top of the block.
        Result skipped = await _music.SkipAsync(
            broadcasterId,
            ctx.TriggeredByUserId,
            ctx.TriggeredByPlatform,
            ctx.CancellationToken
        );
        if (skipped.IsFailure)
            _logger.LogWarning(
                "song_ban blocked '{Track}' for {BroadcasterId} but the skip failed: {Error}",
                now.TrackName,
                broadcasterId,
                skipped.ErrorMessage
            );

        ctx.RepliedToChat |= await _chat.SendAsync(
            ctx,
            $"Blocked from requests: {now.TrackName ?? now.TrackUri}"
        );
        return ActionResult.Success($"banned: {now.TrackUri}");
    }

    private async Task<Result<BlockedTrackDto>> BanNamedAsync(
        PipelineExecutionContext ctx,
        string song,
        string? reason
    )
    {
        string broadcasterId = ctx.BroadcasterId.ToString();
        MusicQueue queue = await _music.GetQueueAsync(broadcasterId, ctx.CancellationToken);
        QueuedSongRef? queued = QueuedSongLookup.Find(queue, song)?.Ref;
        if (queued is null)
        {
            Result<MusicTrack> linked = await _music.FindTrackByLinkAsync(
                broadcasterId,
                song,
                ctx.CancellationToken
            );
            if (linked.IsFailure)
                return Result.Failure<BlockedTrackDto>(
                    (linked.ErrorCode == "NOT_FOUND") switch
                    {
                        true =>
                            $"{QueuedSongLookup.NotFoundMessage(song)} A link to a song works too.",
                        false => linked.ErrorMessage,
                    },
                    linked.ErrorCode
                );

            MusicTrack track = linked.Value;
            int position = queue
                .Queue.ToList()
                .FindIndex(item =>
                    string.Equals(item.TrackUri, track.Uri, StringComparison.OrdinalIgnoreCase)
                );
            if (position < 0)
                return await _blockedTracks.BlockAsync(
                    ctx.BroadcasterId,
                    new(track.Provider, track.Uri, track.Name, reason, BlockerKeyOf(ctx)),
                    ctx.CancellationToken
                );

            // The linked song waits in the queue: it leaves it too, so a paid one is refunded.
            queued = new(position, queue.Queue[position].Code);
        }

        return await _editor.BanAsync(
            broadcasterId,
            queued,
            BlockerKeyOf(ctx),
            reason,
            ctx.CancellationToken
        );
    }

    private static string BlockerKeyOf(PipelineExecutionContext ctx) =>
        SongBanStrikes.BlockerKey(ctx.TriggeredByPlatform, ctx.TriggeredByUserId);
}
