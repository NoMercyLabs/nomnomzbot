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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Moves one queued song to another place, like dragging it on the Music page.
///
/// Usage example:
///   { "type": "song_move", "song": "{args.1}", "position": 3 }
/// </summary>
public sealed class SongMoveAction(IMusicService music, ISongRequestQueueEditor editor)
    : ICommandAction
{
    public string ActionType => "song_move";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_move.description");

    public IReadOnlyList<string> OutputVariables => QueuedSongLookup.OutputVariables;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "song",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.song_move.song.help")
            ),
            new(
                "position",
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.song_move.position.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (action.GetDouble("position") is not { } wanted)
            return ActionResult.Failure("song_move: fill in the new place of the song, from 1.");

        string broadcasterId = ctx.BroadcasterId.ToString();
        string? text = action.GetString("song");
        MusicQueue queue = await music.GetQueueAsync(broadcasterId, ctx.CancellationToken);
        if (QueuedSongLookup.Find(queue, text) is not { } song)
            return ActionResult.Failure(QueuedSongLookup.NotFoundMessage(text));

        int number = (int)Math.Clamp(wanted, 1, queue.Queue.Count);
        Result moved = await editor.MoveAsync(
            broadcasterId,
            song.Ref,
            number - 1,
            ctx.CancellationToken
        );
        if (moved.IsFailure)
            return ActionResult.Failure(
                moved.ErrorMessage ?? "The song could not be moved.",
                moved.ErrorCode
            );

        QueuedSongLookup.Publish(ctx.Variables, song.Item);
        return ActionResult.Success($"moved {song.Item.TrackName} to number {number}");
    }
}
